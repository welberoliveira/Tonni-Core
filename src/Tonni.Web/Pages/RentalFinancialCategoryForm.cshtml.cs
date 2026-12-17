using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalFinancialCategoryFormModel(RentalFinancialCategories categories) : RecordForm
{
    [BindProperty] public string? Name { get; set; }
    [BindProperty] public string? Kind { get; set; }
    [BindProperty] public string? Description { get; set; }
    [BindProperty] public string? DreLine { get; set; }
    [BindProperty] public int Version { get; set; }
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    public Guid? Id { get; private set; }
    public string Title => Id.HasValue ? "Editar categoria financeira" : "Nova categoria financeira";
    public string Back => DirectoryAddress(Request, RentalFinancialCategories.Path, Id, Search, PageNumber, Archived);

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        categories.Require();
        Id = id;
        if (id is not Guid key) return;
        var row = await categories.ReadAsync(key, ct);
        Name = row.Name;
        Kind = row.Kind;
        Description = row.Description;
        DreLine = row.DreLine;
        Version = row.Version;
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        categories.Require();
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da categoria.");
            var saved = await categories.SaveAsync(id, new(Name, Kind, Description, Version, Operation, DreLine), ct);
            TempData["RegistroSalvo"] = "Categoria financeira salva.";
            return LocalRedirect(DirectoryAddress(Request, RentalFinancialCategories.Path, saved, Search, PageNumber, Archived));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
