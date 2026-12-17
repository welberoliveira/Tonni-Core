using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public static class ClimateAlarmScenarios
{
    public const string Outside = "fora-da-faixa";
    public const string Target = "meta-nao-atingida";
    public const string Restart = "religou-sem-atingir";
    public const string Warming = "tendencia-de-aquecimento";

    public const string ControllerLost = "controlador-sem-sinal";
    public const string BoardLost = "placa-sem-comunicacao";

    public static readonly string[] Available = [Outside, Target, Restart, Warming, ControllerLost, BoardLost];

    public static bool IsCommunication(string scenario) => scenario is ControllerLost or BoardLost;

    public static bool UsesTarget(string scenario) => scenario is Target or Restart;

    public static string Label(string scenario) => scenario switch
    {
        Target => "Não atingiu a temperatura",
        Restart => "Religou sem atingir a temperatura",
        Warming => "Tendência de aquecimento",
        ControllerLost => "Controlador sem sinal",
        BoardLost => "Placa sem comunicação",
        _ => "Fora da faixa"
    };

    public static string Guidance(string scenario) => scenario switch
    {
        Target => "Confira a temperatura de ajuste, a carga térmica e a circulação de ar.",
        Restart => "Confira o comando de partida e se a temperatura diminui depois que o equipamento liga.",
        Warming => "Confira as portas, a carga térmica e a capacidade de refrigeração no período.",
        ControllerLost => "Confira a alimentação, o cabeamento e o vínculo do controlador com a coleta.",
        BoardLost => "Confira a alimentação da placa e a conexão dela com a rede.",
        _ => "Confira a leitura, a faixa configurada e as condições do local."
    };

    public static string RuleTiming(string scenario) => scenario switch
    {
        Target => "Tempo acima da meta (min)",
        Restart => "Prazo após religar (min)",
        Warming => "Janela de observação (min)",
        ControllerLost => "Tempo sem medição (min)",
        BoardLost => "Tempo sem contato da placa (min)",
        _ => "Tempo fora do limite (min)"
    };

    internal static string Temperature(decimal value, string unit) =>
        value.ToString("0.###", CultureInfo.GetCultureInfo("pt-BR")) + " " + unit;
}

public sealed record ClimateOrderAlarmSource(Guid? Id, string? Diagnosis);

public sealed partial class ClimateMonitoring
{
    private sealed record AlarmSample(DateTimeOffset Measured, decimal Temperature, bool? EquipmentRunning);
    private sealed record AlarmCondition(string Direction, DateTimeOffset Since, string Evidence);

    private async Task<AlarmSample[]> ScenarioSamplesAsync(ClimateSensor sensor, ClimateReading reading,
        IReadOnlyList<ClimateAlarmRule> rules, CancellationToken ct)
    {
        var window = rules.Where(row => row.Scenario == ClimateAlarmScenarios.Warming).Select(row => row.DelayMinutes).DefaultIfEmpty().Max();
        if (rules.Any(row => row.Scenario == ClimateAlarmScenarios.Restart)) window = Math.Max(window, 3 * sensor.SampleMinutes);
        if (window == 0) return [];
        var from = reading.Measured.AddMinutes(-window);
        return await Scope(db.ClimateReadings).AsNoTracking()
            .Where(row => row.SensorId == sensor.Id && row.Evaluated && row.Measured >= from && row.Measured < reading.Measured)
            .OrderByDescending(row => row.Measured)
            .Select(row => new AlarmSample(row.Measured, row.Temperature, row.EquipmentRunning)).ToArrayAsync(ct);
    }

    private static AlarmCondition? Observe(ClimateSensor sensor, ClimateAlarmRule rule, ClimateReading reading,
        DateTimeOffset? previous, IReadOnlyList<AlarmSample> samples)
    {
        var maximumGap = TimeSpan.FromMinutes(3 * sensor.SampleMinutes);
        var continuous = previous.HasValue && reading.Measured - previous <= maximumGap;
        var current = ClimateAlarmScenarios.Temperature(reading.Temperature, sensor.Unit);
        if (rule.Scenario == ClimateAlarmScenarios.Outside)
        {
            var direction = reading.Temperature < rule.Minimum ? Below : reading.Temperature > rule.Maximum ? Above : null;
            if (direction is null) return null;
            var limit = ClimateAlarmScenarios.Temperature(direction == Above ? rule.Maximum : rule.Minimum, sensor.Unit);
            var since = continuous && direction == rule.Direction ? rule.OutsideSince ?? reading.Measured : reading.Measured;
            return new(direction, since, $"Temperatura de {current}. Limite da regra: {limit}.");
        }

        if (rule.Scenario == ClimateAlarmScenarios.Warming)
        {
            var earliest = reading.Measured.AddMinutes(-rule.DelayMinutes);
            var first = new AlarmSample(reading.Measured, reading.Temperature, reading.EquipmentRunning);
            var count = 1;
            foreach (var sample in samples)
            {
                if (sample.Measured < earliest || first.Measured - sample.Measured > maximumGap || sample.Temperature >= first.Temperature)
                    break;
                first = sample;
                count++;
            }
            if (count < 3 || reading.Temperature - first.Temperature < rule.Variation.GetValueOrDefault()) return null;
            var start = ClimateAlarmScenarios.Temperature(first.Temperature, sensor.Unit);
            return new(Above, first.Measured, $"A temperatura subiu de {start} para {current} em {count} leituras consecutivas.");
        }

        if (sensor.Setpoint is not decimal target || reading.Temperature <= target + rule.Variation.GetValueOrDefault()
            || reading.EquipmentRunning == false) return null;
        var allowed = ClimateAlarmScenarios.Temperature(target + rule.Variation.GetValueOrDefault(), sensor.Unit);
        var evidence = $"Temperatura de {current}. Meta com tolerância: até {allowed}.";
        if (rule.Scenario == ClimateAlarmScenarios.Target)
        {
            var since = continuous ? rule.OutsideSince ?? reading.Measured : reading.Measured;
            return new(Above, since, evidence);
        }

        if (!continuous || reading.EquipmentRunning != true || samples.FirstOrDefault() is not { } prior) return null;
        var restarted = prior.EquipmentRunning switch
        {
            false => reading.Measured,
            true => rule.OutsideSince,
            _ => null
        };
        return restarted is DateTimeOffset at ? new(Above, at, "Religamento confirmado pela telemetria. " + evidence) : null;
    }

    private static string AlarmEndReason(string scenario, AlarmCondition? condition) => scenario switch
    {
        ClimateAlarmScenarios.Outside when condition is not null => "Temperatura cruzou a faixa",
        ClimateAlarmScenarios.Outside => "Temperatura voltou à faixa",
        ClimateAlarmScenarios.Warming => "Tendência de aquecimento interrompida",
        ClimateAlarmScenarios.Restart => "Ciclo de religamento encerrado",
        _ => "Condição acima da meta encerrada"
    };

    public async Task<Guid?> AlarmForOrderAsync(Guid order, CancellationToken ct) =>
        May(ClimatePermissions.AlarmsRead) ? (await AlarmSourceForOrderAsync(order, ct))?.Id : null;

    public async Task<ClimateOrderAlarmSource?> AlarmSourceForOrderAsync(Guid order, CancellationToken ct)
    {
        if (product.Slug != "climatizacao" || !ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersRead))
            return null;
        if (!access.Unit.Administrator && !await Scope(db.Orders).AnyAsync(row => row.Id == order && row.AssignedId == access.User.Id, ct))
            return null;
        var linkVisible = May(ClimatePermissions.AlarmsRead);
        return await Scope(db.ClimateAlarms).AsNoTracking().Where(row => row.OrderId == order && (linkVisible || row.OrderDiagnosis != null))
            .Select(row => new ClimateOrderAlarmSource(linkVisible ? row.Id : null, row.OrderDiagnosis)).SingleOrDefaultAsync(ct);
    }
}
