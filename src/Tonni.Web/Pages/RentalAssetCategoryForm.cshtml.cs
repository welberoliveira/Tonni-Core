using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalAssetCategoryFormModel(RentalAssetCategories categories) : RecordForm
{
    [BindProperty] public string? Name { get; set; }
    [BindProperty] public string? Description { get; set; }
    [BindProperty] public int Version { get; set; }
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    public Guid? Id { get; private set; }
    public string Title => Id.HasValue ? "Editar categoria" : "Nova categoria";
    public string Back => RentalAssetCategoryDirectoryModel.AddressOf(Request, Id, Search, PageNumber, Archived);

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        categories.Require();
        Id = id;
        if (id is not Guid key) return;
        var row = await categories.ReadAsync(key, ct);
        Name = row.Name;
        Description = row.Description;
        Version = row.Version;
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        categories.Require();
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da categoria.");
            var saved = await categories.SaveAsync(id, new(Name, Description, Version, Operation), ct);
            TempData["RegistroSalvo"] = "Categoria do acervo salva.";
            return LocalRedirect(RentalAssetCategoryDirectoryModel.AddressOf(Request, saved, Search, PageNumber, Archived));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
