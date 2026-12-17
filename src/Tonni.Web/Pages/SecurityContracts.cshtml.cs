using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SecurityContractPageModel : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "unidade")] public Guid? SiteFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);

    public string Link(string suffix = "", int? page = null, string? handler = null, Guid? quote = null, Guid? sourceSite = null) =>
        QueryHelpers.AddQueryString($"{Request.PathBase}/contratos{suffix}", new Dictionary<string, string?>
        {
            ["unidade"] = SiteFilter?.ToString("D"), ["situacao"] = Status, ["q"] = Search,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null,
            ["handler"] = handler, ["orcamento"] = quote?.ToString("D"), ["origem"] = sourceSite?.ToString("D")
        });
}

public sealed class SecurityContractsModel(SecurityContracts contracts) : SecurityContractPageModel
{
    [BindProperty] public string? DecisionNote { get; set; }
    public SecurityContractDetail? Detail { get; private set; }
    public SecurityContractList? Results { get; private set; }
    public IReadOnlyList<SecurityContractSite> Sites { get; private set; } = [];

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do contrato.");
        if (id.HasValue) Detail = await contracts.GetAsync(id.Value, ct);
        else
        {
            Results = await contracts.ListAsync(Search, SiteFilter, Status, Index, ct);
            Sites = await contracts.SitesAsync(ct);
        }
    }

    public async Task<IActionResult> OnGetPdfAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var document = await contracts.PdfAsync(id, ct);
        return File(document.Bytes, "application/pdf", document.Name);
    }

    public async Task<IActionResult> OnPostDecidirAsync([FromRoute] Guid id, int version, string? decision, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da decisão.");
            await contracts.DecideAsync(id, new(version, decision, DecisionNote), ct);
            TempData["RegistroSalvo"] = "Situação do contrato registrada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error)
        {
            Detail = await contracts.GetAsync(id, ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
        catch (Tonni.Application.InvalidData error)
        {
            Detail = await contracts.GetAsync(id, ct);
            return FormError(error.Message);
        }
    }
}
