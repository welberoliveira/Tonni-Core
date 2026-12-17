using System.Globalization;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityVisitTiming(string Execution, string Travel)
{
    public const string Disabled = "desativado";
    public const string Optional = "opcional";
    public const string Required = "obrigatorio";
    public const string Path = "/configuracao/tempos-visita";
    public const string Stage = "checklists";
    public const string ExecutionKey = "execucao_minutos";
    public const string TravelKey = "deslocamento_minutos";
    public const int MaximumMinutes = 1440;

    public static SecurityVisitTiming Off { get; } = new(Disabled, Disabled);
    public static IReadOnlyDictionary<string, string> Modes { get; } = new Dictionary<string, string>
    {
        [Disabled] = "Desativado", [Optional] = "Opcional", [Required] = "Obrigatório"
    };

    internal IEnumerable<Field> Fields()
    {
        if (Execution != Disabled) yield return new(ExecutionKey, "Tempo de execução (min)", "integer", Execution == Required);
        if (Travel != Disabled) yield return new(TravelKey, "Tempo de deslocamento (min)", "integer", Travel == Required);
    }

    internal void Check(string product, string stage)
    {
        if (product != "seguranca" || stage != Stage) throw new InvalidData("A configuração de tempos pertence ao checklist de Segurança Eletrônica.");
        if (Execution is not (Disabled or Optional or Required) || Travel is not (Disabled or Optional or Required))
            throw new InvalidData("Escolha como o tempo será registrado para execução e deslocamento.");
    }

    internal static void Normalize(Dictionary<string, string> values)
    {
        Normalize(ExecutionKey, 1, "tempo de execução");
        Normalize(TravelKey, 0, "tempo de deslocamento");

        void Normalize(string key, int minimum, string label)
        {
            if (!values.TryGetValue(key, out var raw)) return;
            if (Minutes(raw, minimum) is not int minutes)
                throw new InvalidData($"Informe o {label} em minutos inteiros, entre {minimum} e 1.440.");
            values[key] = minutes.ToString(CultureInfo.InvariantCulture);
        }
    }

    internal static void CheckReplay(IReadOnlyDictionary<string, string> stored, IReadOnlyDictionary<string, string?>? supplied)
    {
        Check(ExecutionKey, 1);
        Check(TravelKey, 0);

        void Check(string key, int minimum)
        {
            var entered = supplied?.GetValueOrDefault(key);
            var before = Minutes(stored.GetValueOrDefault(key), minimum);
            var after = Minutes(entered, minimum);
            if (before != after || (after is null && !string.IsNullOrWhiteSpace(entered)))
                throw new ConcurrentEdit("A mesma operação já foi usada com outros tempos de visita.");
        }
    }

    internal static (int? Execution, int? Travel) Read(string? values)
    {
        if (values is null) return (null, null);
        var data = WorkService.Parse(values);
        return (Minutes(data.GetValueOrDefault(ExecutionKey), 1), Minutes(data.GetValueOrDefault(TravelKey), 0));
    }

    private static int? Minutes(string? raw, int minimum) =>
        int.TryParse(raw?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) &&
        number >= minimum && number <= MaximumMinutes ? number : null;
}

public sealed record SecurityVisitTimingConfiguration(string Execution, string Travel, int Version);

public sealed partial class WorkService
{
    public async Task<SecurityVisitTimingConfiguration> ReadSecurityVisitTimingAsync(CancellationToken ct)
    {
        RequireSecurityWorkflowConfiguration();
        var current = await CurrentSettingsAsync(ct);
        var policy = ReadRules(current).GetValueOrDefault(SecurityVisitTiming.Stage)?.VisitTiming ?? SecurityVisitTiming.Off;
        return new(policy.Execution, policy.Travel, current?.Version ?? 1);
    }

    public async Task SaveSecurityVisitTimingAsync(SecurityVisitTimingConfiguration input, CancellationToken ct)
    {
        RequireSecurityWorkflowConfiguration();
        var policy = new SecurityVisitTiming(input.Execution, input.Travel);
        policy.Check(product.Slug, SecurityVisitTiming.Stage);
        var current = await CurrentSettingsAsync(ct);
        if ((current?.Version ?? 1) != input.Version) throw new ConcurrentEdit();
        var rules = ReadRules(current);
        var stage = rules.GetValueOrDefault(SecurityVisitTiming.Stage) ?? new FlowRule(null, [], false);
        if ((stage.VisitTiming ?? SecurityVisitTiming.Off) == policy) return;
        rules[SecurityVisitTiming.Stage] = stage with { VisitTiming = policy };
        await ConfigureAsync(new(rules, current?.DocumentTitle ?? product.CaseName, current?.DocumentRevisionId), ct, input.Version);
    }

    private void RequireSecurityWorkflowConfiguration()
    {
        if (product.Slug != "seguranca") throw new MissingRecord();
        if (!access.CanManageCompany) throw new AccessDenied();
        access.Require(Permission.Operations);
    }
}
