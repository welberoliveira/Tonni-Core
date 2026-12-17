using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopAuxiliaryFormModel(WorkshopAuxiliaries service) : WorkshopAuxiliaryPageModel(service)
{
    [BindProperty] public WorkshopAuxiliaryInput Input { get; set; } = new(Guid.NewGuid(), 0, null);
    public Guid? Id { get; private set; }
    public async Task<IActionResult> OnGetAsync([FromRoute] string tipo, [FromRoute] Guid? id, CancellationToken ct)
    {
        Group = Auxiliaries.Require(tipo);
        Id = id;
        if (id.HasValue)
        {
            var row = await Auxiliaries.ReadAsync(tipo, id.Value, ct);
            if (!row.Active) return LocalRedirect(Link(archived: true));
            Input = new(Guid.Empty, row.Version, row.Name);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] string tipo, [FromRoute] Guid? id, CancellationToken ct)
    {
        Group = Auxiliaries.Require(tipo);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira o nome do cadastro auxiliar.");
            await Auxiliaries.SaveAsync(tipo, id, Input, ct);
            TempData["RegistroSalvo"] = "Cadastro auxiliar salvo.";
            return LocalRedirect(Link());
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (InvalidData error) { return FormError(error.Message); }
    }
}
