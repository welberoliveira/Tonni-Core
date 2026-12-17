using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ValidateRecordFormContext]
public sealed class ClimateSupplierFormModel(ClimateSuppliers suppliers) : ClimateSupplierPage
{
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public int Version { get; set; }
    [BindProperty] public string? Name { get; set; }
    [BindProperty] public string? TaxId { get; set; }
    [BindProperty] public string? Phone { get; set; }
    public Guid? Id { get; private set; }
    public string Title => Id.HasValue ? "Editar fornecedor" : "Novo fornecedor";
    public string FormPath => Link(Id is Guid id ? $"/{id:D}/editar" : "/novo");
    public string Back => Link(Id is Guid id ? $"/{id:D}" : "");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        suppliers.Require(true);
        Id = id;
        if (id is Guid key)
        {
            var row = await suppliers.ReadAsync(key, ct);
            Name = row.Name;
            TaxId = row.TaxId;
            Phone = row.Phone;
            Version = row.Version;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        suppliers.Require(true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados do fornecedor.");
            var key = await suppliers.SaveAsync(id, new(Operation, Version, Name, TaxId, Phone), ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Fornecedor atualizado." : "Fornecedor cadastrado.";
            return LocalRedirect(Link($"/{key:D}"));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
