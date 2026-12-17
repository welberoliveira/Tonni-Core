using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstCipaCandidateDirectoryModel(SstCipa service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "empregador")] public Guid? Employer { get; set; }
    [BindProperty(SupportsGet = true, Name = "estabelecimento")] public Guid? Establishment { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public IReadOnlyList<SstCipaSite> Sites { get; private set; } = [];
    public SstDirectoryPage<SstCipaCandidateFilter, SstCipaCandidateRow>? Results { get; private set; }
    public string CandidateLink(int page) => QueryHelpers.AddQueryString($"{Request.PathBase}{SstCipa.CandidatePath}", new Dictionary<string, string?>
    {
        ["q"] = Search, ["empregador"] = Employer?.ToString("D"), ["estabelecimento"] = Establishment?.ToString("D"), ["situacao"] = Status,
        ["arquivados"] = Archived ? "true" : null, ["p"] = page > 1 ? page.ToString(System.Globalization.CultureInfo.InvariantCulture) : null
    });
    public string CyclesLink => QueryHelpers.AddQueryString($"{Request.PathBase}/cipa", new Dictionary<string, string?>
    {
        ["empregador"] = Employer?.ToString("D"), ["estabelecimento"] = Establishment?.ToString("D"), ["arquivados"] = Archived ? "true" : null
    });
    public string OpenCandidate(SstCipaCandidateRow row) => QueryHelpers.AddQueryString($"{Request.PathBase}/cipa/{row.CycleId:D}",
        "voltar", CandidateLink(Results?.Page ?? 1)) + $"#candidato-{row.Id:D}";

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        Sites = await service.SitesAsync(true, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros das candidaturas.");
            Results = await service.CandidateDirectoryAsync(new(Search, Employer, Establishment, Status, Archived), PageNumber ?? 1, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }
}
