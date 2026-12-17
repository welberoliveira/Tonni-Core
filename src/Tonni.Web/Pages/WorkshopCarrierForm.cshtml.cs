using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopCarrierFormModel(WorkshopCarriers service) : RecordForm
{
    [BindProperty] public WorkshopCarrierInput Input { get; set; } = new(Guid.NewGuid(), 0, null, null, null, null, null);
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public Guid? Id { get; private set; }
    public string Back => Link(Id is Guid id ? $"/{id:D}" : "");
    public string Action => Link(Id is Guid id ? $"/{id:D}/editar" : "/nova");

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require(true);
        Id = id;
        if (id is not Guid key) return;
        var row = await service.GetAsync(key, ct);
        Input = new(Guid.Empty, row.Version, row.Name, row.City, row.Address, row.Phone, row.AlternatePhone);
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require(true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da transportadora.");
            var saved = await service.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Transportadora atualizada." : "Transportadora cadastrada.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private string Link(string suffix) => WorkshopCarrierDirectoryModel.Address(Request, suffix, Search, Status, PageNumber);
}
