using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ValidateRecordFormContext]
public sealed class PestExpenseCatalogFormModel(PestExpenseCatalog catalog) : PestExpenseCatalogPage(catalog)
{
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public int Version { get; set; }
    [BindProperty] public string? Name { get; set; }
    [BindProperty] public string? TaxId { get; set; }
    [BindProperty] public string? Phone { get; set; }
    [BindProperty] public string? Email { get; set; }
    public Guid? Id { get; private set; }
    public string Title => Id.HasValue ? EditTitle : NewTitle;
    public string Back => Link(Id);

    public async Task<IActionResult> OnGetAsync([FromRoute] string resource, [FromRoute] Guid? id, CancellationToken ct)
    {
        Open(resource, true);
        Id = id;
        if (id is Guid key)
        {
            var row = await Catalog.ReadAsync(Resource, key, ct);
            if (!row.Active) return LocalRedirect(Link(key, true));
            (Name, TaxId, Phone, Email, Version) = (row.Name, row.TaxId, row.Phone, row.Email, row.Version);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] string resource, [FromRoute] Guid? id, CancellationToken ct)
    {
        Open(resource, true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados do cadastro financeiro.");
            var key = await Catalog.SaveAsync(Resource, id, new(Operation, Version, Name, TaxId, Phone, Email), ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Alterações salvas." : "Cadastro salvo.";
            return LocalRedirect(Link(key));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
