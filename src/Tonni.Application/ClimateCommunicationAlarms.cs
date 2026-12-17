using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ClimateMonitoring
{
    private sealed record CommunicationStatus(DateTimeOffset? Since, string Message);

    private async Task ValidateCommunicationRuleAsync(ClimateSensor sensor, string scenario, ClimateAlarmRuleInput input, CancellationToken ct)
    {
        if (!access.Unit.Administrator || !access.Unit.Can(Permission.Operations)) throw new AccessDenied();
        if (!input.Active) return;
        if (input.DelayMinutes < sensor.SampleMinutes)
            throw new InvalidData("Use um prazo igual ou maior que o intervalo de leitura do sensor.");
        var board = await Scope(db.ClimateBoards).AsNoTracking().AnyAsync(row => row.SensorId == sensor.Id && row.Active, ct);
        if (scenario == ClimateAlarmScenarios.BoardLost)
        {
            if (!board) throw new InvalidData("Vincule uma placa ativa ao sensor para monitorar o contato dela.");
            return;
        }

        if (board || sensor.Connection == Controller && sensor.LastEvaluated.HasValue) return;
        if (sensor.Connection == Sitrad && await ActiveSitradPoint(sensor.Id).AnyAsync(ct)) return;
        throw new InvalidData("Vincule o sensor a uma placa, a um ponto Sitrad ativo ou a um controlador que já tenha enviado uma leitura.");
    }

    public async Task<bool> CheckCommunicationAsync(Guid company, Guid branch, Guid sensorId, Guid ruleId, Guid owner,
        DateTimeOffset now, CancellationToken ct)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, company, branch, ct, shared: true)) throw new MissingRecord();
        await audit.ResolveBranchAutomationAsync(owner, company, branch, ct);
        Require(ClimatePermissions.AlarmsManage);
        var sensor = await LockSensorAsync(sensorId, ct);
        var rule = await Scope(db.ClimateAlarmRules).SingleOrDefaultAsync(row => row.Id == ruleId && row.SensorId == sensorId
            && row.Active && row.MonitorOwnerId == owner, ct);
        if (!sensor.Active || rule?.MonitorFrom is not DateTimeOffset monitorFrom || !ClimateAlarmScenarios.IsCommunication(rule.Scenario))
            return false;

        var status = await CommunicationStatusAsync(sensor, rule.Scenario, monitorFrom, now, ct);
        var alarm = await Scope(db.ClimateAlarms).SingleOrDefaultAsync(row => row.RuleId == ruleId && row.Ended == null, ct);
        var overdue = status.Since is DateTimeOffset started && (now - started).TotalMinutes >= rule.DelayMinutes;
        var changed = false;
        if (alarm is not null && (!overdue || status.Since > alarm.Triggered))
        {
            var recovery = rule.Scenario == ClimateAlarmScenarios.BoardLost ? "O contato da placa voltou." : "O controlador voltou a enviar medições.";
            var endedAt = status.Since is DateTimeOffset resumed && resumed > alarm.Triggered ? resumed : now;
            End(alarm, endedAt, status.Since.HasValue ? recovery : status.Message);
            audit.Log(alarm.Id, "clima.alarme_encerrar", detail: "Verificação de comunicação.");
            changed = true;
            alarm = null;
        }
        if (alarm is null && overdue)
        {
            var since = status.Since!.Value;
            var minutes = (long)(now - since).TotalMinutes;
            alarm = new ClimateAlarm
            {
                CompanyId = company, BranchId = branch, RuleId = rule.Id, RuleName = rule.Name, RuleVersion = rule.Version,
                Direction = "Sem sinal", Minimum = rule.Minimum, Maximum = rule.Maximum, Unit = sensor.Unit,
                OutsideSince = since, Triggered = now, Scenario = rule.Scenario,
                ScenarioEvidence = $"{status.Message} Tempo sem sinal: {minutes} min. Prazo da regra: {rule.DelayMinutes} min."
            };
            var settings = await ClimateCompanyIdentity.ReadAlarmOrderSettingsAsync(db, company, ct);
            await ApplyAlarmOrderPolicyAsync(sensor, rule, alarm, await AlarmTargetAsync(sensor, ct), settings, ct);
            db.ClimateAlarms.Add(alarm);
            audit.Log(alarm.Id, "clima.alarme_disparar", detail: "Verificação de comunicação.");
            changed = true;
        }
        if (!changed) return false;

        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
        return true;
    }

    private async Task<CommunicationStatus> CommunicationStatusAsync(ClimateSensor sensor, string scenario,
        DateTimeOffset monitorFrom, DateTimeOffset now, CancellationToken ct)
    {
        var board = await Scope(db.ClimateBoards).AsNoTracking().Where(row => row.SensorId == sensor.Id)
            .Select(row => new { row.Active, row.OwnerId, row.ProvisionedAt, row.LastContactAt }).SingleOrDefaultAsync(ct);
        if (scenario == ClimateAlarmScenarios.BoardLost)
        {
            if (board is not { Active: true, OwnerId: not null, ProvisionedAt: DateTimeOffset provisioned })
                return new(null, "Placa desativada ou sem credencial.");
            var contact = Latest(provisioned, board.LastContactAt);
            return new(Latest(monitorFrom, contact), "O servidor Tonni não recebeu contato da placa.");
        }

        if (board is not null)
        {
            if (!board.Active || board.OwnerId is null || board.ProvisionedAt is not DateTimeOffset provisioned
                || board.LastContactAt is not DateTimeOffset contact || contact < provisioned)
                return new(null, "A placa ainda não está comunicando.");
            var fallback = 3 * sensor.SampleMinutes;
            var plateTimeout = await Scope(db.ClimateAlarmRules).Where(row => row.SensorId == sensor.Id && row.Active
                    && row.Scenario == ClimateAlarmScenarios.BoardLost)
                .Select(row => (int?)row.DelayMinutes).MinAsync(ct) ?? fallback;
            if (now - contact >= TimeSpan.FromMinutes(plateTimeout))
                return new(null, "O contato com a placa está interrompido.");
            monitorFrom = Latest(monitorFrom, provisioned);
        }
        else if (sensor.Connection == Sitrad)
        {
            var contact = await ActiveSitradPoint(sensor.Id).Select(row => row.LastContactAt).SingleOrDefaultAsync(ct);
            if (!contact.HasValue || now - contact.Value >= TimeSpan.FromMinutes(3 * sensor.SampleMinutes))
                return new(null, "O coletor não confirmou contato recente com o Sitrad.");
        }
        else if (sensor.Connection != Controller)
        {
            return new(null, "O sensor deixou de usar uma fonte de comunicação.");
        }

        return new(Latest(monitorFrom, sensor.LastEvaluated), "O controlador não enviou uma medição atual.");
    }

    private IQueryable<ClimateSitradConnection> ActiveSitradPoint(Guid sensor) =>
        from point in Scope(db.ClimateSitradPoints).AsNoTracking()
        join connection in Scope(db.ClimateSitradConnections).AsNoTracking() on point.ConnectionId equals connection.Id
        where point.SensorId == sensor && connection.Active && connection.CollectorOwnerId != null
        select connection;

    private static DateTimeOffset Latest(DateTimeOffset start, DateTimeOffset? next) => next is DateTimeOffset value && value > start ? value : start;
}
