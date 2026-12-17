using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ValidateRecordFormContext]
public sealed class PestResourceFormModel(PestRouting routing) : PestResourcePageModel(routing)
{
    [BindProperty] public PestResourceInput Input { get; set; } = new(Guid.Empty, null, null, null, true, null);
    public PestResourceDetail? Detail { get; private set; }
    public IReadOnlyList<PestChoice> People { get; private set; } = [];
    public string Back => Link(Detail is null ? "" : $"/{Detail.Item.Record.Id:D}");
    public string FormAddress => Link(Detail is null ? "/novo" : $"/{Detail.Item.Record.Id:D}/editar");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail is { Item.Record: var row })
        {
            if (!row.Active) return LocalRedirect(Back);
            Input = new(Guid.NewGuid(), row.Identification, row.Kind, row.ResponsibleId, row.Available, row.Notes,
                Detail.Members.Select(member => member.Id).ToArray(), row.Version);
        }
        else Input = new(Guid.NewGuid(), null, PestRouting.ResourceKinds.Contains(Kind) ? Kind : PestRouting.Team, null, true, null);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do recurso.");
            var saved = await Routing.SaveResourceAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Recurso salvo.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Routing.Require(true);
        if (id.HasValue) Detail = await Routing.ResourceAsync(id.Value, ct);
        People = await Routing.TechniciansAsync(ct);
    }
}
