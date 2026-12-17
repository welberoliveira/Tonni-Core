using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ValidateRecordFormContext]
public sealed class SecurityServiceFormModel(SecurityServiceCatalog catalog) : SecurityRecordForm
{
    [BindProperty] public SecurityServiceInput Input { get; set; } = new("", null);
    public Guid? Id { get; private set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        catalog.Require(manage: true);
        Id = id;
        if (id.HasValue)
        {
            var row = await catalog.GetAsync(id.Value, ct);
            if (!row.Active) return RedirectToPage("/SecurityServices", new { id });
            Input = new(row.Name, row.Description, row.Version);
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        catalog.Require(manage: true);
        Id = id;
        return PersistAsync(() => catalog.SaveAsync(id, Input, ct), "/SecurityServices", "Serviço salvo.");
    }
}
