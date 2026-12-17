using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;

namespace Tonni.Application;

public sealed record ClimateReportSection(string Key, bool Enabled);
public sealed record ClimateReportInput(ClimateReportSection[]? Sections, string? Footer, bool Automatic, int Version);
public sealed record ClimateReportLayout(int Revision, ClimateReportSection[] Sections, string Footer)
{
    public const string Path = "/configuracoes/relatorio-os";
    public const string Title = "Personalizar relatório de OS";
    public const string DocumentKind = "relatorio-manutencao";
    public const string Identification = "identificacao";
    public const string Time = "horas";
    public const string Tasks = "tarefas";
    public const string Checklist = "checklist";
    public const string Temperatures = "temperaturas";
    public const string Materials = "materiais";
    public const string Value = "valor";
    public const string Signature = "assinatura";
    public const int FooterLimit = 160;
    public static IReadOnlyDictionary<string, string> Labels { get; } = new Dictionary<string, string>
    {
        [Identification] = "Identificação", [Time] = "Horas das visitas", [Tasks] = "Tarefas e fotos por visita",
        [Checklist] = "Checklist da execução", [Temperatures] = "Temperaturas do equipamento", [Materials] = "Materiais usados",
        [Value] = "Valor do serviço", [Signature] = "Assinatura do cliente"
    };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static ClimateReportLayout Default() => new(0, Labels.Keys.Select(key => new ClimateReportSection(key, key != Value)).ToArray(), "");
    [JsonIgnore] public bool IncludesValue => Sections.Any(section => section.Key == Value && section.Enabled);
    internal string Serialize() => JsonSerializer.Serialize(this, Json);
    internal static ClimateReportLayout? Read(string? json) => json is null ? null : JsonSerializer.Deserialize<ClimateReportLayout>(json, Json);

    internal static ClimateReportLayout Normalize(ClimateReportInput input, int revision)
    {
        var sections = input.Sections ?? [];
        if (sections.Length != Labels.Count || sections.Any(section => section is null || section.Key is null || !Labels.ContainsKey(section.Key))
            || sections.Select(section => section.Key).Distinct(StringComparer.Ordinal).Count() != Labels.Count)
            throw new InvalidData("Informe todas as seções do relatório, sem repetir a mesma seção.");
        var footer = CompanyService.Text(input.Footer, "Rodapé do relatório", FooterLimit, false);
        return new(revision, sections, footer);
    }
}

internal sealed record ClimateReportPolicy(ClimateReportLayout Layout, Guid? DeliveryOwner, Guid? DeliveryRevision)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    internal string Serialize() => JsonSerializer.Serialize(this, Json);
    internal static ClimateReportPolicy? Read(string? json) => json is null ? null : JsonSerializer.Deserialize<ClimateReportPolicy>(json, Json);

    // The order and worker callers validate the company and branch before reading their policy.
    internal static async Task<ClimateReportPolicy?> ForCompanyAsync(TonniDb db, Guid company, CancellationToken ct) =>
        Read(await db.ClimateCompanyProfiles.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == company)
            .Select(row => row.OrderReportPolicy).SingleOrDefaultAsync(ct));
}
