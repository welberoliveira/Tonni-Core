using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityPmocDraftModel(SecurityPmoc pmoc, SecurityScheduling scheduling) : RecordForm
{
    [BindProperty] public SecurityPmocDraftForm Input { get; set; } = new();
    public MaintenanceRow Plan { get; private set; } = null!;
    public string Back => SecurityPmocPlanModel.Address(Request, Plan.Plan.Id);

    public async Task<IActionResult> OnGetAsync(Guid id, string modo, CancellationToken ct)
    {
        Plan = await scheduling.PlanAsync(id, ct);
        var draft = await pmoc.EditAsync(id, ct);
        var expected = draft.Version == 0 ? "novo" : "editar";
        if (modo != expected) return LocalRedirect(Back + "/" + expected);
        Input = new()
        {
            PlanVersion = draft.PlanVersion, Version = draft.Version, Responsible = draft.Responsible,
            Registration = draft.Registration, Art = draft.Art, Notes = draft.Notes,
            Equipment = draft.Equipment is { Count: > 0 } equipment ? [.. equipment.OfType<SecurityPmocEquipment>()] : [new(null, null, null, 0)]
        };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        Plan = await scheduling.PlanAsync(id, ct);
        if (!ModelState.IsValid) return FormError("Confira os dados técnicos e a capacidade dos equipamentos.");
        try
        {
            await pmoc.SaveAsync(id, new(Input.PlanVersion, Input.Version, Input.Responsible, Input.Registration, Input.Art, Input.Equipment, Input.Notes), ct);
            TempData["RegistroSalvo"] = "Dados técnicos do PMOC salvos.";
            return LocalRedirect(Back);
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
    }
}

public sealed class SecurityPmocDraftForm
{
    public int PlanVersion { get; set; }
    public int Version { get; set; }
    public string? Responsible { get; set; }
    public string? Registration { get; set; }
    public string? Art { get; set; }
    public string? Notes { get; set; }
    public List<SecurityPmocEquipment> Equipment { get; set; } = [];
}
