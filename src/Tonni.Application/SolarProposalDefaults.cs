using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarDesignDefaults(decimal? Tariff = null, decimal? SunHours = null, decimal? Loss = null, decimal? ModuleWatts = null)
{
    public decimal? AnnualIrradiation() => SunHours is decimal hours ? decimal.Round(hours * 365, 2) : null;
}

public sealed record SolarProposalDefaults(int ValidityDays = 15, bool MarkExpired = false, Guid? Template = null,
    string? CommercialNotes = null, string? Terms = null, SolarDesignDefaults? Design = null, int Version = 0, int? LinkDays = null)
{
    public const int StandardLinkDays = 7;

    public DateOnly SuggestedValidity() => SolarEngineering.Today.AddDays(ValidityDays);
}

public sealed partial class SolarEngineering
{
    public const string ProposalDefaultsPath = "/configuracao/propostas";
    public const string ProposalDefaultsTitle = "Padrões de propostas";
    public bool MayManageProposalDefaults => Manage && Finance;

    public Task<SolarProposalDefaults> ProposalDefaultsAsync(CancellationToken ct, bool manage = false)
    {
        RequireComparison();
        if (manage) Require(manage: true);
        return ReadProposalDefaultsAsync(ct);
    }

    public async Task<SolarDesignDefaults> DesignDefaultsAsync(CancellationToken ct)
    {
        Require();
        return (await ReadProposalDefaultsAsync(ct)).Design ?? new();
    }

    public async Task<Guid?> SuggestedModuleAsync(CancellationToken ct)
    {
        var design = await DesignDefaultsAsync(ct);
        if (design.ModuleWatts is not decimal watts) return null;
        var matches = await Items().Where(row => row.Active && row.Category == Module && row.PowerWatts == watts && row.Area.HasValue)
            .Select(row => row.Id).Take(2).ToArrayAsync(ct);
        return matches.Length == 1 ? matches[0] : null;
    }

    public async Task SaveProposalDefaultsAsync(SolarProposalDefaults input, CancellationToken ct)
    {
        RequireComparison();
        await LockAsync(ct, manage: true);
        var row = await DefaultsBranch().SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        CheckVersion(row.Version, input.Version);
        if (input.ValidityDays is < 1 or > 365) throw new InvalidData("Informe uma validade padrão de 1 a 365 dias.");
        var previous = ParseProposalDefaults(row.SolarProposalDefaultsJson);
        var linkDays = input.LinkDays ?? previous.LinkDays ?? SolarProposalDefaults.StandardLinkDays;
        if (linkDays is < 1 or > 365) throw new InvalidData("Informe um prazo de 1 a 365 dias para o link público.");
        var template = input.Template == Guid.Empty ? null : input.Template;
        if (template is Guid selected &&
            !(await ProposalTemplatesAsync(previous.Template, ct)).Any(option => option.Id == selected))
            throw new InvalidData("Selecione uma revisão publicada de um modelo de proposta desta empresa e filial.");

        var technical = input.Design ?? new();
        var clean = input with
        {
            Version = 0, Template = template, LinkDays = linkDays,
            CommercialNotes = CompanyService.Text(input.CommercialNotes, "Observações e condições comerciais", 2000, false),
            Terms = CompanyService.Text(input.Terms, "Termos padrão", 3000, false),
            Design = new(technical.Tariff.HasValue ? Measure(technical.Tariff, .00001m, 99999, 5, "a tarifa por kWh") : null,
                technical.SunHours.HasValue ? Measure(technical.SunHours, .01m, 24, 2, "as horas de sol") : null,
                technical.Loss.HasValue ? Measure(technical.Loss, 0, 60, 2, "as perdas") : null,
                technical.ModuleWatts.HasValue ? Measure(technical.ModuleWatts, .01m, 99_999_999, 2, "a potência do módulo") : null)
        };
        row.SolarProposalDefaultsJson = JsonSerializer.Serialize(clean);
        row.Version++;
        audit.Log(Branch, "solar.proposta_padrao_salvar");
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<Branch> DefaultsBranch() => db.Branches.Where(row => row.CompanyId == Company && row.Id == Branch && row.Active);

    private async Task<SolarProposalDefaults> ReadProposalDefaultsAsync(CancellationToken ct)
    {
        var row = await DefaultsBranch().AsNoTracking().Select(branch => new { branch.Version, branch.SolarProposalDefaultsJson })
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var defaults = ParseProposalDefaults(row.SolarProposalDefaultsJson);
        return defaults with { Version = row.Version, LinkDays = defaults.LinkDays ?? SolarProposalDefaults.StandardLinkDays };
    }

    private static SolarProposalDefaults ParseProposalDefaults(string? value) =>
        value is null ? new() : JsonSerializer.Deserialize<SolarProposalDefaults>(value) ?? new();
}
