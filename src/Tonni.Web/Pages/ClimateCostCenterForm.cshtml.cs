using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ValidateRecordFormContext]
public sealed class ClimateCostCenterFormModel(ClimateCostCenters centers) : ClimateCostCenterPage
{
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public int Version { get; set; }
    [BindProperty] public string? Name { get; set; }
    public Guid? Id { get; private set; }
    public string Title => Id.HasValue ? "Editar centro de custo" : "Novo centro de custo";
    public string FormPath => Link(Id is Guid id ? $"/{id:D}/editar" : "/novo");
    public string Back => Link(Id is Guid id ? $"/{id:D}" : "");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        centers.Require(true);
        Id = id;
        if (id is Guid key)
        {
            var row = await centers.ReadAsync(key, ct);
            Name = row.Name;
            Version = row.Version;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        centers.Require(true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira o nome do centro de custo.");
            var key = await centers.SaveAsync(id, new(Operation, Version, Name), ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Centro de custo atualizado." : "Centro de custo cadastrado.";
            return LocalRedirect(Link($"/{key:D}"));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
