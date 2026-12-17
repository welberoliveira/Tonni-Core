using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstInspectionDashboardModel(SstInspections service, SstStructure structure, Access access) : SstInspectionPage(service)
{
    public IReadOnlyList<SstInspectionTotals> Rows { get; private set; } = [];
    public IReadOnlyList<SstChoice> Sites { get; private set; } = [];
    public string List(string? kind = null, string? state = null) => QueryHelpers.AddQueryString($"{Request.PathBase}/inspecoes",
        new Dictionary<string, string?> { ["pai"] = Parent?.ToString("D"), ["tipo"] = kind, ["situacao"] = state,
            ["de"] = From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["ate"] = To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) });

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        access.Require(Permission.Reports);
        Sites = await structure.OptionsAsync(SstStructure.Groups, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o estabelecimento e o período.");
            Rows = await Inspections.TotalsAsync(Parent, From, To, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }
}
