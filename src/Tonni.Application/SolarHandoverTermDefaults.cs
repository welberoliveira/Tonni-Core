using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarHandoverTermDefaults(Guid? Template = null, string? Signers = null, bool Witnesses = false, bool PageInitials = false,
    string? Parties = null, string? Clauses = null, int Version = 0, int? LinkDays = null, SolarTermSeries? Numbering = null, int? AvailableNumber = null, bool? ElectronicSignature = null)
{
    public const int SignersLimit = 1200;
    public const int TermsLimit = 2500;
    public const int StandardLinkDays = 7;
    public const int MaximumLinkDays = 365;
    internal const string InitialsLine = "Rubricas: ______________________________________________________________";

    internal void AppendSections(List<string> lines)
    {
        if (Parties is { Length: > 0 }) lines.AddRange(["Qualificação das partes", Parties, ""]);
        if (Clauses is { Length: > 0 }) lines.AddRange(["Cláusulas do termo", Clauses, ""]);
        if (Signers is { Length: > 0 } || Witnesses) lines.Add("Campos para assinatura");
        if (Signers is { Length: > 0 })
            foreach (var signer in Signers.Split('\n'))
                lines.AddRange([signer, "Assinatura: __________________________________________", ""]);
        if (Witnesses)
            for (var number = 1; number <= 2; number++)
                lines.Add($"Testemunha {number} · Nome: _________________________  Assinatura: ____________________");
    }
}

public sealed partial class SolarEngineering
{
    public const string HandoverTermSettingsPath = "/configuracao/documentos";
    public const string HandoverTermSettingsTitle = "Padrões do termo de entrega";

    public async Task<SolarHandoverTermDefaults> HandoverTermSettingsAsync(CancellationToken ct)
    {
        Require(manage: true);
        var settings = await ReadHandoverTermSettingsAsync(ct);
        if (settings.Numbering?.Prefix is not { } prefix) return settings;
        var used = await SolarTermNumbering.UsedAsync(db, Company, Branch, ct);
        return settings with { AvailableNumber = SolarTermNumbering.NextNumber(used, prefix, settings.Numbering.NextNumber ?? 1) };
    }

    public async Task<IReadOnlyList<SolarEngineeringOption>> HandoverTermTemplatesAsync(CancellationToken ct)
    {
        Require(manage: true);
        var settings = await ReadHandoverTermSettingsAsync(ct);
        var rows = await HandoverTermChoices(settings.Template).OrderBy(row => row.Name).ThenBy(row => row.Number)
            .Select(row => new { row.Id, row.Name, row.Number }).ToArrayAsync(ct);
        return rows.Select(row => new SolarEngineeringOption(row.Id, $"{row.Name} · revisão {row.Number}")).ToArray();
    }

    public async Task SaveHandoverTermSettingsAsync(SolarHandoverTermDefaults input, CancellationToken ct)
    {
        await LockAsync(ct, manage: true);
        var branch = await HandoverTermBranch().SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        CheckVersion(branch.Version, input.Version);
        var template = input.Template == Guid.Empty ? null : input.Template;
        var current = ParseHandoverTermSettings(branch.SolarHandoverTermJson);
        var linkDays = input.LinkDays ?? current?.LinkDays ?? SolarHandoverTermDefaults.StandardLinkDays;
        var numbering = input.Numbering is { } series ? await ValidateTermSeriesAsync(series, current?.Numbering, ct) : current?.Numbering;
        if (linkDays is < 1 or > SolarHandoverTermDefaults.MaximumLinkDays)
            throw new InvalidData("Informe um prazo de 1 a 365 dias para o link público.");
        if (template is Guid selected && !await HandoverTermChoices(current?.Template).AnyAsync(row => row.Id == selected, ct))
            throw new InvalidData("Selecione uma revisão publicada de um modelo do tipo Termo desta empresa.");

        var signers = CleanHandoverText(input.Signers, "Assinantes padrão", SolarHandoverTermDefaults.SignersLimit)?
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
        if (signers.Length > 8 || signers.Any(name => name.Length > 150))
            throw new InvalidData("Informe até oito assinantes, um por linha, com até 150 caracteres cada.");
        var settings = input with
        {
            Template = template, Signers = signers.Length > 0 ? string.Join('\n', signers) : null, Version = 0,
            Parties = CleanHandoverText(input.Parties, "Qualificação das partes", SolarHandoverTermDefaults.TermsLimit),
            Clauses = CleanHandoverText(input.Clauses, "Cláusulas padrão", SolarHandoverTermDefaults.TermsLimit),
            LinkDays = linkDays, Numbering = numbering, AvailableNumber = null,
            ElectronicSignature = input.ElectronicSignature ?? current?.ElectronicSignature ?? false
        };
        branch.SolarHandoverTermJson = JsonSerializer.Serialize(settings);
        branch.Version++;
        audit.Log(branch.Id, "solar.termo_padrao_salvar");
        await db.SaveChangesAsync(ct);
    }

    private async Task<SolarTermSeries?> ValidateTermSeriesAsync(SolarTermSeries input, SolarTermSeries? current, CancellationToken ct)
    {
        var prefix = input.Prefix?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(prefix) && input.NextNumber is null) return null;
        if (prefix is not { Length: 2 } || !prefix.All(char.IsAsciiLetterUpper))
            throw new InvalidData("Informe um prefixo de duas letras para o termo.");
        if (input.NextNumber is not (>= 1 and <= SolarTermNumbering.LastNumber))
            throw new InvalidData("Informe o próximo número do termo de 1 a 999.");
        var configured = new SolarTermSeries(prefix, input.NextNumber);
        if (configured == current) return configured;
        var used = await SolarTermNumbering.UsedAsync(db, Company, Branch, ct);
        var next = SolarTermNumbering.NextNumber(used, prefix, input.NextNumber.Value);
        if (next > SolarTermNumbering.LastNumber)
            throw new InvalidData("A série do termo de entrega está esgotada. Configure outro prefixo.");
        if (next > input.NextNumber)
            throw new InvalidData($"A sequência do prefixo {prefix} deve começar em {next:D3} ou depois.");
        return configured;
    }

    private IQueryable<Branch> HandoverTermBranch() => db.Branches.Where(row => row.CompanyId == Company && row.Id == Branch && row.Active);

    private IQueryable<DocumentRevision> HandoverTermChoices(Guid? selected) =>
        from revision in db.DocumentRevisions.AsNoTracking()
        join template in db.DocumentTemplates.AsNoTracking() on revision.TemplateId equals template.Id
        where revision.CompanyId == Company && template.CompanyId == Company && template.Kind == "Termo"
            && (revision.Id == selected || template.Active && revision.Number == template.Published)
        select revision;

    private async Task<SolarHandoverTermDefaults> ReadHandoverTermSettingsAsync(CancellationToken ct)
    {
        var branch = await HandoverTermBranch().AsNoTracking().Select(row => new { row.SolarHandoverTermJson, row.Version })
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var settings = ParseHandoverTermSettings(branch.SolarHandoverTermJson) ?? new();
        return settings with { Version = branch.Version, LinkDays = settings.LinkDays ?? SolarHandoverTermDefaults.StandardLinkDays,
            ElectronicSignature = settings.ElectronicSignature ?? false };
    }

    internal static SolarHandoverTermDefaults? ParseHandoverTermSettings(string? json) =>
        json is null ? null : JsonSerializer.Deserialize<SolarHandoverTermDefaults>(json);

    private static string? CleanHandoverText(string? input, string label, int max)
    {
        var text = CompanyService.Text(input?.ReplaceLineEndings("\n"), label, max, false);
        if (text.Any(character => character != '\n' && char.IsControl(character)))
            throw new InvalidData($"Confira os caracteres em {label.ToLowerInvariant()}.");
        return text.Length == 0 ? null : text;
    }
}
