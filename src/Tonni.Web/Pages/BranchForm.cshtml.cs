using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class BranchFormModel(CompanyService company, Access access) : RecordForm
{
    public Branch? Branch { get; private set; }
    public string? Name { get; private set; }
    public string? City { get; private set; }
    public int Version { get; private set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        access.RequireAdmin();
        await LoadAsync(id, ct);
        Name = Branch?.Name;
        City = Branch?.City;
        Version = Branch?.Version ?? 0;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, int version, string? name, string? city,
        [FromForm] Guid formCompany, [FromForm] Guid formBranch, CancellationToken ct)
    {
        access.RequireAdmin();
        RequireFormContext(access, formCompany, formBranch);
        await LoadAsync(id, ct);
        Name = name;
        City = city;
        Version = version;
        try
        {
            if (id is null)
                return Saved("/Branches", await company.AddBranchAsync(name ?? "", city ?? "", ct), "Filial cadastrada.");
            await company.UpdateBranchAsync(id.Value, name ?? "", city ?? "", version, ct);
            return Saved("/Branches", id.Value, "Alterações salvas.");
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        if (id.HasValue) Branch = (await company.BranchesAsync(ct)).FirstOrDefault(branch => branch.Id == id.Value) ?? throw new MissingRecord();
    }
}
