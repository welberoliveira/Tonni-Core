using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstAccidentDashboardModel(SstAccidents service, Access access) : SstAccidentPage(service)
{
    public IReadOnlyList<SstAccidentCount> Counts { get; private set; } = [];
    public int Total => Counts.Sum(item => item.Count);
    public string Occurrences(string? status = null) => QueryHelpers.AddQueryString($"{Request.PathBase}/acidentes",
        new Dictionary<string, string?>(ScopeQuery) { ["situacao"] = status });

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        access.Require(Permission.Reports);
        ScopeOptions = await Accidents.SiteOptionsAsync(ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o empregador, o estabelecimento e o período.");
            Counts = await Accidents.TotalsAsync(Parent, From, To, ct, Employer, EmployerGroup);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }
}
