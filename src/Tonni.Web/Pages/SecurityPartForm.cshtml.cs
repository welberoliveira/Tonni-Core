using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityPartFormModel(SecurityInventory inventory, SecurityOperations security, Access access) : SecurityRecordForm
{
    [BindProperty] public SecurityPartInput Input { get; set; } = new("", "", null, null);
    public IReadOnlyList<SecurityOption> Systems { get; private set; } = [];
    public IReadOnlyList<SecurityOption> Orders { get; private set; } = [];
    public SecurityPartRow? Detail { get; private set; }
    public bool MaySetOpening => Detail is null && access.Unit.Administrator;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail is { } row)
        {
            if (!row.Part.Active) return RedirectToPage("/SecurityParts", new { id });
            var part = row.Part;
            Input = new(part.Name, part.Location, part.Supplier, part.SystemId, Version: part.Version);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, [FromForm] Guid formCompany, [FromForm] Guid formBranch,
        CancellationToken ct)
    {
        inventory.Require();
        RequireFormContext(access, formCompany, formBranch);
        await LoadAsync(id, ct);
        return await PersistAsync(() => inventory.SaveAsync(id, Input, ct), "/SecurityParts", "Peça salva.");
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        inventory.Require();
        if (id.HasValue) Detail = await inventory.GetAsync(id.Value, ct);
        Systems = await security.SystemOptionsAsync(ct);
        if (Detail is { Part.SystemId: Guid systemId, System: { } name } && !Systems.Any(item => item.Id == systemId))
            Systems = [.. Systems, new SecurityOption(systemId, name + " (arquivado)")];
        if (MaySetOpening) Orders = await inventory.OrderOptionsAsync(Input.OpeningOrder, ct);
    }
}
