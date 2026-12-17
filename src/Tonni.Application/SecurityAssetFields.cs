using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityAssetFieldConfiguration(int Version, string[] Required)
{
    public bool IsRequired(string key) => Required.Contains(key, StringComparer.Ordinal);
}

public static class SecurityAssetFields
{
    public const string Path = "/configuracao/campos-equipamento";
    public const string Title = "Campos do equipamento";
    internal const string Stage = "equipamentos";

    public static IReadOnlyDictionary<string, string> Labels { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["manufacturer"] = "Fabricante", ["brand"] = "Marca", ["model"] = "Modelo", ["serial"] = "Número de série",
        ["connectedPoints"] = "Pontos ligados", ["channels"] = "Capacidade em canais ou zonas",
        ["communication"] = "Comunicação", ["technicalReference"] = "IP ou identificador do acesso remoto",
        ["cctvTechnology"] = "Tecnologia do CFTV", ["storage"] = "Armazenamento", ["retention"] = "Retenção de imagens",
        ["battery"] = "Bateria", ["installedOn"] = "Data de instalação", ["warrantyUntil"] = "Garantia até",
        ["ownership"] = "Propriedade do equipamento", ["installationSpot"] = "Local de instalação",
        ["description"] = "Descrição do equipamento"
    };
    public static IReadOnlyList<string> CctvTechnologies { get; } = ["Analógico / HD", "IP / PoE", "Misto", "Não se aplica"];
    public static IReadOnlyList<string> OwnershipOptions { get; } = ["Do cliente", "Da empresa (comodato ou locação)"];
    public static IReadOnlyList<string> CommunicationOptions { get; } =
        ["Nenhum", "Linha telefônica", "GPRS / chip", "Ethernet / IP", "Wi-Fi", "Nuvem / aplicativo", "Mais de um"];

    internal static SecurityAssetFieldConfiguration From(WorkflowSettings? settings) =>
        new(settings?.Version ?? 1, WorkService.ReadRules(settings).GetValueOrDefault(Stage)?.RequiredSecurityAssetFields ?? []);

    internal static string[] Validate(string[]? required)
    {
        if (required is null || required.Length > Labels.Count || required.Any(key => key is null || !Labels.ContainsKey(key))
            || required.Distinct(StringComparer.Ordinal).Count() != required.Length)
            throw new InvalidData("Selecione apenas campos conhecidos do equipamento, sem repetir.");
        return Labels.Keys.Where(required.Contains).ToArray();
    }

    internal static void RequireConfiguredFields(InstalledSecurityAsset asset, SecurityAssetFieldConfiguration configuration)
    {
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["manufacturer"] = asset.Manufacturer, ["brand"] = asset.Brand, ["model"] = asset.Model, ["serial"] = asset.Serial,
            ["connectedPoints"] = asset.ConnectedPoints, ["channels"] = asset.Channels, ["communication"] = asset.Communication,
            ["technicalReference"] = asset.TechnicalReference, ["cctvTechnology"] = asset.CctvTechnology, ["storage"] = asset.Storage,
            ["retention"] = asset.Retention, ["battery"] = asset.Battery, ["installedOn"] = asset.InstalledOn,
            ["warrantyUntil"] = asset.WarrantyUntil, ["ownership"] = asset.Ownership, ["installationSpot"] = asset.InstallationSpot,
            ["description"] = asset.Description
        };
        var missing = configuration.Required.Where(key => fields[key] is null or "").Select(key => Labels[key]).ToArray();
        if (missing.Length > 0) throw new InvalidData("Preencha os campos obrigatórios do equipamento. " + string.Join(", ", missing) + ".");
    }
}

public sealed partial class WorkService
{
    public async Task<SecurityAssetFieldConfiguration> ReadSecurityAssetFieldsAsync(CancellationToken ct)
    {
        RequireSecurityWorkflowConfiguration();
        return SecurityAssetFields.From(await CurrentSettingsAsync(ct));
    }

    public async Task SaveSecurityAssetFieldsAsync(SecurityAssetFieldConfiguration input, CancellationToken ct)
    {
        RequireSecurityWorkflowConfiguration();
        var current = await CurrentSettingsAsync(ct);
        var previous = SecurityAssetFields.From(current);
        if (previous.Version != input.Version) throw new ConcurrentEdit();
        var required = SecurityAssetFields.Validate(input.Required);
        if (previous.Required.SequenceEqual(required)) return;
        var rules = ReadRules(current);
        var stage = rules.GetValueOrDefault(SecurityAssetFields.Stage) ?? new FlowRule(null, [], false);
        rules[SecurityAssetFields.Stage] = stage with { RequiredSecurityAssetFields = required.Length == 0 ? null : required };
        await ConfigureAsync(new(rules, current?.DocumentTitle ?? product.CaseName, current?.DocumentRevisionId), ct, input.Version);
    }
}
