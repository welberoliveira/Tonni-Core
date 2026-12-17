using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ClimateMonitoring
{
    public async Task<IReadOnlyList<ClimateAlarmRule>> RulesAsync(Guid sensor, CancellationToken ct)
    {
        await ReadAlarmSensorAsync(sensor, ct);
        return await Scope(db.ClimateAlarmRules).AsNoTracking().Where(row => row.SensorId == sensor)
            .OrderByDescending(row => row.Active).ThenBy(row => row.Name).ToListAsync(ct);
    }

    public async Task<ClimateAlarmRule> RuleAsync(Guid id, CancellationToken ct)
    {
        Require(ClimatePermissions.AlarmsRead);
        return await Scope(db.ClimateAlarmRules).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    public Task<IReadOnlyList<ClimateChoice>> AssigneesAsync(CancellationToken ct)
    {
        Require(ClimatePermissions.AlarmsManage);
        return ClimateAlarmOrderPolicy.AssigneesAsync(db, access.CompanyId, access.BranchId, ct);
    }

    public async Task<ClimateRulePreview> PreviewRuleAsync(Guid? id, ClimateAlarmRuleInput input, CancellationToken ct)
    {
        Require(ClimatePermissions.AlarmsManage);
        var sensor = (await ReadAlarmSensorAsync(input.Sensor, ct)).Sensor;
        var existing = id is Guid key ? await RuleAsync(key, ct) : null;
        if (existing is not null && existing.Version != input.Version) throw new ConcurrentEdit();
        if (existing is not null && existing.SensorId != input.Sensor) throw new InvalidData("A regra permanece vinculada ao sensor original.");
        if (!sensor.Active && input.Active) throw new InvalidData("Ative o sensor antes de ativar a regra.");
        if (input.DelayMinutes is < 0 or > 1440) throw new InvalidData("Informe uma duração de 0 a 1440 minutos.");
        var scenario = input.Scenario ?? existing?.Scenario ?? ClimateAlarmScenarios.Outside;
        if (!ClimateAlarmScenarios.Available.Contains(scenario)) throw new InvalidData("Escolha um cenário de alarme válido.");
        var (min, max) = scenario == ClimateAlarmScenarios.Outside ? Range(input.Minimum, input.Maximum, sensor.Unit) : (sensor.Minimum, sensor.Maximum);
        decimal? variation = null;
        if (ClimateAlarmScenarios.IsCommunication(scenario))
            await ValidateCommunicationRuleAsync(sensor, scenario, input, ct);
        else if (scenario != ClimateAlarmScenarios.Outside)
        {
            var step = input.Variation ?? (existing?.Scenario == scenario ? existing.Variation : null);
            if (step is null or < 0.001m or > 100m) throw new InvalidData("Informe uma variação entre 0,001 e 100 na unidade do sensor.");
            if (ClimateAlarmScenarios.UsesTarget(scenario) && !sensor.Setpoint.HasValue)
                throw new InvalidData("Informe a temperatura de ajuste do sensor antes de usar este cenário.");
            if (scenario == ClimateAlarmScenarios.Warming && input.DelayMinutes < 2 * sensor.SampleMinutes)
                throw new InvalidData("Informe uma janela que comporte pelo menos três leituras no intervalo deste sensor.");
            variation = decimal.Round(step.Value, 3);
        }
        string? assignee = null;
        if (input.AutomaticOrder)
        {
            if ((existing?.AutomaticOrder != true || existing.AssigneeId != input.Assignee) && !MayOpenAlarmOrder) throw new AccessDenied();
            if (input.Assignee is not Guid who) throw new InvalidData("Informe o responsável pela ordem automática.");
            assignee = (await AssigneesAsync(ct)).SingleOrDefault(row => row.Id == who)?.Label
                ?? throw new InvalidData("Escolha um responsável ativo com permissão de Operações nesta filial.");
        }
        return new(sensor.Name, sensor.Unit, min, max, input.DelayMinutes, input.AutomaticOrder, assignee, scenario, variation);
    }

    public async Task<Guid> SaveRuleAsync(Guid? id, ClimateAlarmRuleInput input, CancellationToken ct)
    {
        Require(ClimatePermissions.AlarmsManage);
        var sensor = await LockSensorAsync(input.Sensor, ct);
        var preview = await PreviewRuleAsync(id, input, ct);
        var name = CompanyService.Text(input.Name, "Nome da regra", 120);
        var rule = id is Guid key
            ? await Scope(db.ClimateAlarmRules).SingleOrDefaultAsync(row => row.Id == key && row.SensorId == sensor.Id, ct) ?? throw new MissingRecord()
            : new ClimateAlarmRule { CompanyId = access.CompanyId, BranchId = access.BranchId, SensorId = sensor.Id };
        var communication = ClimateAlarmScenarios.IsCommunication(preview.Scenario);
        var revised = rule.Active != input.Active || rule.Minimum != preview.Minimum || rule.Maximum != preview.Maximum
            || rule.DelayMinutes != preview.DelayMinutes || rule.AutomaticOrder != preview.AutomaticOrder || rule.AssigneeId != input.Assignee
            || rule.Scenario != preview.Scenario || rule.Variation != preview.Variation
            || communication && rule.MonitorOwnerId != access.User.Id;
        if (id is null) db.ClimateAlarmRules.Add(rule);
        else
        {
            if (revised) await ResetAsync(rule, DateTimeOffset.UtcNow, input.Active ? "Regra revisada" : "Regra desativada", ct);
            rule.Version++;
        }
        rule.MonitorOwnerId = communication ? access.User.Id : null;
        rule.MonitorFrom = communication ? revised ? DateTimeOffset.UtcNow : rule.MonitorFrom : null;
        rule.Name = name;
        rule.Minimum = preview.Minimum;
        rule.Maximum = preview.Maximum;
        rule.DelayMinutes = preview.DelayMinutes;
        rule.Scenario = preview.Scenario;
        rule.Variation = preview.Variation;
        rule.AutomaticOrder = preview.AutomaticOrder;
        rule.AssigneeId = input.AutomaticOrder ? input.Assignee : null;
        rule.Active = input.Active;
        audit.Log(rule.Id, id is null ? "clima.alarme_regra_cadastrar" : "clima.alarme_regra_editar");
        await db.SaveChangesAsync(ct);
        return rule.Id;
    }

    private IQueryable<ClimateAlarmRow> Alarms(Guid? sensor, Guid? orderId, DateTimeOffset? from, DateTimeOffset? until, string? status)
    {
        var alarms = Scope(db.ClimateAlarms).AsNoTracking();
        if (orderId.HasValue) alarms = alarms.Where(row => row.OrderId == orderId);
        if (from.HasValue) alarms = alarms.Where(row => row.Triggered >= from);
        if (until.HasValue) alarms = alarms.Where(row => row.Triggered < until);
        if (status == "aberto") alarms = alarms.Where(row => row.Ended == null);
        if (status == "encerrado") alarms = alarms.Where(row => row.Ended != null);
        var rules = Scope(db.ClimateAlarmRules).AsNoTracking();
        if (sensor.HasValue) rules = rules.Where(row => row.SensorId == sensor);
        var admin = access.Unit.Administrator;
        var canReadOrders = ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersRead);
        var actor = access.User.Id;
        return from alarm in alarms
               join rule in rules on alarm.RuleId equals rule.Id
               join device in Scope(db.ClimateSensors).AsNoTracking() on rule.SensorId equals device.Id
               join room in Scope(db.ClimateRooms).AsNoTracking() on device.RoomId equals room.Id
               join order in Scope(db.Orders).AsNoTracking().Where(row => canReadOrders && (admin || row.AssignedId == actor))
                   on alarm.OrderId equals order.Id into linked
               from order in linked.DefaultIfEmpty()
               select new ClimateAlarmRow
               {
                   Alarm = alarm, SensorId = device.Id, Sensor = device.Name, Room = room.Name,
                   OrderSequence = order == null ? null : (ushort?)order.SequenceNumber
               };
    }

    internal IQueryable<ClimateAlarmRow> ActiveOperationalAlarms()
    {
        var visible = May(ClimatePermissions.AlarmsRead);
        return Alarms(null, null, null, null, "aberto").Where(row => visible && !row.Alarm.Simulated);
    }

    public async Task<ClimateMonitoringPage<ClimateAlarmRow>> ListAlarmsAsync(Guid? sensor, DateTimeOffset? from, DateTimeOffset? until,
        string? status, int page, CancellationToken ct, string? scenario = null)
    {
        Require(ClimatePermissions.AlarmsRead);
        if (sensor.HasValue) await ReadAlarmSensorAsync(sensor.Value, ct);
        var alarms = Alarms(sensor, null, from, until, status);
        if (!string.IsNullOrEmpty(scenario))
        {
            if (!ClimateAlarmScenarios.Available.Contains(scenario)) throw new InvalidData("Escolha um cenário de alarme válido.");
            alarms = alarms.Where(row => row.Alarm.Scenario == scenario);
        }
        var rows = await alarms.OrderByDescending(row => row.Alarm.Triggered)
            .ThenByDescending(row => row.Alarm.Id).Skip(Offset(page)).Take(PageSize + 1).ToListAsync(ct);
        return new(rows.Take(PageSize).ToArray(), rows.Count > PageSize);
    }

    public async Task<ClimateAlarmRow> ReadAlarmAsync(Guid id, CancellationToken ct)
    {
        Require(ClimatePermissions.AlarmsRead);
        return await Alarms(null, null, null, null, null).SingleOrDefaultAsync(row => row.Alarm.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task AcknowledgeAsync(Guid id, int version, string? note, CancellationToken ct)
    {
        Require(ClimatePermissions.AlarmsManage);
        var view = await ReadAlarmAsync(id, ct);
        await LockSensorAsync(view.SensorId, ct);
        var row = await Scope(db.ClimateAlarms).SingleAsync(row => row.Id == id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Acknowledged.HasValue) return;
        row.Note = CompanyService.Text(note, "Observação", 400, required: false);
        row.Acknowledged = DateTimeOffset.UtcNow;
        row.AcknowledgedBy = access.User.Id;
        row.Version++;
        audit.Log(row.Id, "clima.alarme_reconhecer");
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> OpenOrderAsync(Guid id, int version, Guid assignee, CancellationToken ct)
    {
        Require(ClimatePermissions.AlarmsManage);
        if (!MayOpenAlarmOrder) throw new AccessDenied();
        var view = await ReadAlarmAsync(id, ct);
        var sensor = await LockSensorAsync(view.SensorId, ct);
        var row = await Scope(db.ClimateAlarms).SingleAsync(row => row.Id == id, ct);
        if (row.OrderId is Guid order) return order;
        if (row.Version != version) throw new ConcurrentEdit();
        await work.ValidateAssignmentAsync(assignee == Guid.Empty ? throw new InvalidData("Informe o responsável pela ordem.") : assignee, ct);
        await CreateOrderAsync(sensor, row, await AlarmTargetAsync(sensor, ct), assignee, ct);
        if (row.OrderId is not Guid created) throw new InvalidData(row.OrderIssue ?? "Confira o local e o responsável pela ordem.");
        await db.SaveChangesAsync(ct);
        return created;
    }

    private sealed record AlarmTarget(Guid ClientUnit, bool? AutomaticOrder, Guid? Assignee, ClimateOrderLocation Location);

    private Task<AlarmTarget?> AlarmTargetAsync(ClimateSensor sensor, CancellationToken ct) =>
        (from room in Scope(db.ClimateRooms).AsNoTracking()
         join place in Scope(db.ClimatePlaces).AsNoTracking() on room.PlaceId equals place.Id
         join unit in Scope(db.ClientUnits).AsNoTracking() on place.ClientUnitId equals unit.Id
         where room.Id == sensor.RoomId && unit.Active && place.Active && room.Active
         select new AlarmTarget(unit.Id, unit.ClimateAlarmAutomaticOrder, unit.ClimateAlarmOrderAssigneeId,
             new ClimateOrderLocation(place.Id, place.Name, room.Id, room.Name))).SingleOrDefaultAsync(ct);

    private const string UnavailableAlarmTarget = "Cliente, local ou ambiente indisponível para abertura da ordem.";

    private async Task CreateOrderAsync(ClimateSensor sensor, ClimateAlarm alarm, AlarmTarget? target, Guid assignee, CancellationToken ct)
    {
        if (target is null)
        {
            alarm.OrderIssue = UnavailableAlarmTarget;
            return;
        }
        try
        {
            await work.ValidateAssignmentAsync(assignee, ct);
            if (sensor.EquipmentId is Guid equipment)
                await ClimateAssets.FindSnapshotAsync(db, sensor.CompanyId, sensor.BranchId, equipment, ct);
        }
        catch (InvalidData error)
        {
            alarm.OrderIssue = error.Message;
            return;
        }
        catch (MissingRecord)
        {
            alarm.OrderIssue = "Equipamento indisponível para abertura da ordem.";
            return;
        }
        var subject = alarm.Scenario == ClimateAlarmScenarios.Outside ? "Alarme de temperatura" : ClimateAlarmScenarios.Label(alarm.Scenario);
        var title = (alarm.Simulated ? "Teste de alarme · " : subject + " · ") + sensor.Name;
        var order = await work.CreateAsync(new(title, target.ClientUnit, assignee, DateOnly.FromDateTime(BrazilTime(DateTimeOffset.UtcNow).Date), sensor.EquipmentId),
            ct, automaticClimate: true);
        var opening = new ClimateOrderOpening
        {
            OrderId = order, CompanyId = sensor.CompanyId, BranchId = sensor.BranchId, OperationId = Guid.NewGuid(),
            OpenedBy = access.User.Id, Submission = Convert.ToHexString(SHA256.HashData(alarm.Id.ToByteArray())),
            PlaceId = target.Location.PlaceId, Place = target.Location.Place, RoomId = target.Location.RoomId, Room = target.Location.Room
        };
        ClimateOrderIntake.SetFields(opening, new("Corretiva", ClimateServiceDeadlines.DefaultPriority,
            alarm.ScenarioEvidence ?? title, null));
        db.ClimateOrderOpenings.Add(opening);
        alarm.OrderId = order;
        alarm.OrderIssue = null;
        alarm.Version++;
        audit.Log(alarm.Id, "clima.alarme_ordem");
    }

    private async Task ResetAsync(ClimateAlarmRule rule, DateTimeOffset at, string reason, CancellationToken ct)
    {
        var active = await Scope(db.ClimateAlarms).SingleOrDefaultAsync(row => row.RuleId == rule.Id && row.Ended == null, ct);
        if (active is not null) End(active, at, reason);
        rule.Direction = null;
        rule.OutsideSince = null;
    }

    private static void End(ClimateAlarm alarm, DateTimeOffset at, string reason)
    {
        alarm.Ended = at < alarm.Triggered ? alarm.Triggered : at;
        alarm.EndReason = reason;
        alarm.Version++;
    }

    private async Task EvaluateAsync(ClimateSensor sensor, ClimateReading reading, DateTimeOffset? last, CancellationToken ct)
    {
        var rules = await Scope(db.ClimateAlarmRules).Where(row => row.SensorId == sensor.Id && row.Active
            && row.Scenario != ClimateAlarmScenarios.ControllerLost && row.Scenario != ClimateAlarmScenarios.BoardLost).OrderBy(row => row.Id).ToListAsync(ct);
        var open = (await (from alarm in Scope(db.ClimateAlarms)
                           join rule in Scope(db.ClimateAlarmRules) on alarm.RuleId equals rule.Id
                           where rule.SensorId == sensor.Id && alarm.Ended == null
                               && rule.Scenario != ClimateAlarmScenarios.ControllerLost && rule.Scenario != ClimateAlarmScenarios.BoardLost
                           select alarm).ToListAsync(ct)).ToDictionary(row => row.RuleId);
        AlarmTarget? target = null;
        var targetRead = false;
        ClimateAlarmOrderSettings? settings = null;
        var samples = await ScenarioSamplesAsync(sensor, reading, rules, ct);
        foreach (var rule in rules)
        {
            var condition = Observe(sensor, rule, reading, last, samples);
            if (open.TryGetValue(rule.Id, out var active))
            {
                var continuous = rule.Scenario != ClimateAlarmScenarios.Target || condition?.Since == rule.OutsideSince;
                if (condition?.Direction == active.Direction && continuous) continue;
                End(active, reading.Measured, AlarmEndReason(rule.Scenario, condition));
                audit.Log(active.Id, "clima.alarme_encerrar");
            }
            rule.Direction = condition?.Direction;
            rule.OutsideSince = condition?.Since;
            if (condition is null || rule.Scenario != ClimateAlarmScenarios.Warming
                && reading.Measured - condition.Since < TimeSpan.FromMinutes(rule.DelayMinutes)) continue;
            var alarm = new ClimateAlarm { CompanyId = sensor.CompanyId, BranchId = sensor.BranchId, RuleId = rule.Id, ReadingId = reading.Id,
                RuleName = rule.Name, RuleVersion = rule.Version, Direction = condition.Direction, Minimum = rule.Minimum, Maximum = rule.Maximum,
                Temperature = reading.Temperature, Unit = sensor.Unit, Simulated = reading.Source == Test,
                OutsideSince = condition.Since, Triggered = reading.Measured, Scenario = rule.Scenario, ScenarioEvidence = condition.Evidence };
            if (!targetRead)
            {
                target = await AlarmTargetAsync(sensor, ct);
                targetRead = true;
            }
            settings ??= await ClimateCompanyIdentity.ReadAlarmOrderSettingsAsync(db, sensor.CompanyId, ct);
            await ApplyAlarmOrderPolicyAsync(sensor, rule, alarm, target, settings, ct);
            db.ClimateAlarms.Add(alarm);
            audit.Log(alarm.Id, "clima.alarme_disparar");
        }
    }

    private async Task ApplyAlarmOrderPolicyAsync(ClimateSensor sensor, ClimateAlarmRule rule, ClimateAlarm alarm, AlarmTarget? target,
        ClimateAlarmOrderSettings settings, CancellationToken ct)
    {
        Guid? responsible;
        switch (target?.AutomaticOrder)
        {
            case false:
                alarm.AutomaticOrderDecision = "Abertura automática desativada para o cliente.";
                return;
            case true:
                alarm.AutomaticOrderDecision = "Abertura automática definida na ficha do cliente.";
                responsible = target?.Assignee;
                break;
            default:
                if (!rule.AutomaticOrder)
                {
                    alarm.AutomaticOrderDecision = "A regra do sensor registra somente o alarme.";
                    return;
                }
                if (!settings.Enabled)
                {
                    alarm.AutomaticOrderDecision = "Abertura automática pelas regras do sensor desativada na empresa.";
                    return;
                }
                if (!settings.Options.Allows(rule.Scenario))
                {
                    alarm.AutomaticOrderDecision = "Cenário desativado para abertura automática na empresa.";
                    return;
                }
                alarm.AutomaticOrderDecision = "Abertura automática definida na regra do sensor.";
                responsible = rule.AssigneeId;
                break;
        }
        if (responsible is not Guid actor)
        {
            alarm.OrderIssue = "Responsável pela abertura automática não configurado.";
            return;
        }
        await CreateOrderAsync(sensor, alarm, target, actor, ct);
        if (alarm.OrderId.HasValue && settings.Options.Diagnosis)
            alarm.OrderDiagnosis = $"{alarm.ScenarioEvidence} {ClimateAlarmScenarios.Guidance(alarm.Scenario)}";
    }
}
