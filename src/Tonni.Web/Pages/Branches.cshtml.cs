using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class BranchesModel(CompanyService company, Access access) : PageModel
{
    public IReadOnlyList<Branch> Branches { get; private set; } = [];
    public Branch? Detail { get; private set; }
    public Guid CurrentBranch => access.BranchId;

    public async Task OnGetAsync(Guid? id, CancellationToken ct)
    {
        Branches = await company.BranchesAsync(ct);
        if (id.HasValue) Detail = Branches.FirstOrDefault(branch => branch.Id == id.Value) ?? throw new MissingRecord();
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await company.SetBranchActiveAsync(id, active, version, ct);
        return RedirectToPage(new { id });
    }
}
