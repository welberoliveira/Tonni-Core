using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityTechnicianFormModel(TeamAdministration team) : RecordForm
{
    [BindProperty] public SecurityTechnicianChange Input { get; set; } = new(0);
    [BindProperty(SupportsGet = true, Name = "voltarTecnicos")] public string? ReturnToTechnicians { get; set; }
    public SecurityTechnician Technician { get; private set; } = null!;
    public string Back => SecurityTechnicianRoutes.SafeReturn(Request, Url, ReturnToTechnicians) ?? Request.PathBase + SecurityTechnicianRoutes.Path;

    public async Task OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        Technician = await team.SecurityTechnicianAsync(id, ct);
        Input = new(Technician.Version, Technician.Mobile);
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, CancellationToken ct)
    {
        Technician = await team.SecurityTechnicianAsync(id, ct);
        if (!ModelState.IsValid) return FormError("Confira os dados do técnico.");
        try { await team.UpdateSecurityTechnicianAsync(id, Input, ct); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit) { return FormError("O vínculo foi alterado. Reabra a ficha para conferir os dados atuais.", StatusCodes.Status409Conflict); }
        TempData["RegistroSalvo"] = "Dados do técnico atualizados.";
        return LocalRedirect(Back);
    }
}
