using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstChecklistFormModel(SstInspections inspections) : SstChecklistPage(inspections)
{
    [BindProperty] public SstChecklistInput Input { get; set; } = new(null, null, null, false);
    public SstChecklistView? Detail { get; private set; }
    public string Back => Detail is { } detail ? Link($"/{detail.Template.Id:D}") : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail?.Template.Active == false) return LocalRedirect(Back);
        Input = Detail is { } detail ? new(detail.Revision.Name, detail.Template.Kind, string.Join('\n', detail.Questions), detail.Revision.EvidenceRequired,
            detail.Template.Version, Guid.NewGuid()) : new(null, null, null, false, Operation: Guid.NewGuid());
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do checklist.");
            var record = await Inspections.SaveChecklistAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Checklist salvo.";
            return LocalRedirect(Link($"/{record:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Inspections.Require();
        if (!Administrator) throw new AccessDenied();
        if (id is Guid record) Detail = await Inspections.ChecklistAsync(record, null, ct);
    }
}
