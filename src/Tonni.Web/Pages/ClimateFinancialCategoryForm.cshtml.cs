using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ValidateRecordFormContext]
public sealed class ClimateFinancialCategoryFormModel(ClimateFinancialCategories categories) : RecordForm
{
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public int Version { get; set; }
    [BindProperty] public string? Kind { get; set; }
    [BindProperty] public string? Name { get; set; }
    public Guid? Id { get; private set; }
    public string Title => Id.HasValue ? "Editar categoria financeira" : "Nova categoria financeira";
    public string FormPath => Request.PathBase + ClimateFinancialCategories.Path + (Id is Guid id ? $"/{id:D}/editar" : "/nova");
    public string Back => DirectoryAddress(Request, ClimateFinancialCategories.Path, Id, Search, null, Archived);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? tipo, CancellationToken ct)
    {
        categories.Require(true);
        Id = id;
        if (id is Guid key)
        {
            var row = await categories.ReadAsync(key, ct);
            Name = row.Name;
            Kind = row.Kind;
            Version = row.Version;
        }
        else Kind = tipo is ClimateBilling.Income or ClimateBilling.Expense ? tipo : null;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        categories.Require(true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da categoria.");
            var key = await categories.SaveAsync(id, new(Operation, Version, Kind, Name), ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Categoria atualizada." : "Categoria cadastrada.";
            return LocalRedirect(DirectoryAddress(Request, ClimateFinancialCategories.Path, key, Search, null, Archived));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
