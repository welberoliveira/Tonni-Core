using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class ClimateWarrantyPoliciesModel(ClimateAftercare service) : PageModel
{
    public IReadOnlyList<ClimateWarrantyPolicy> Rows { get; private set; } = [];
    public string BasePath => $"{Request.PathBase}/garantias/regras";

    public async Task OnGetAsync(CancellationToken ct) => Rows = await service.PoliciesAsync(ct);
}
