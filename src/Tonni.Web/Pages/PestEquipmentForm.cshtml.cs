using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestEquipmentFormModel(PestEquipmentService equipment) : PestEquipmentPageModel(equipment)
{
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? Order { get; set; }
    [BindProperty] public PestEquipmentInput Input { get; set; } = new(Guid.Empty, null, null, null, null, null);
    public PestEquipmentDetail? Detail { get; private set; }
    public PestEquipmentOrder? Source { get; private set; }
    public IReadOnlyList<PestChoice> Technicians { get; private set; } = [];
    public string Back => Detail is { } detail ? Link($"/{detail.Item.Record.Id:D}") : Source is { } origin ? Link($"/ordem/{origin.Id:D}") : Link();
    public string FormAddress => Detail is { } detail ? Link($"/{detail.Item.Record.Id:D}/editar") : Link("/novo", order: Order);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail is { Item.Record.Active: false } || Source is { MayIssue: false }) return LocalRedirect(Back);
        Input = Detail is { Item.Record: var row } ? new(Guid.NewGuid(), row.Identification, row.Kind, row.ResponsibleId, row.NextReview, row.Notes, row.Version)
            : new(Guid.NewGuid(), null, Kind, Source?.Technician, null, null);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || id.HasValue && Order.HasValue) throw new Tonni.Application.InvalidData("Confira os dados do item.");
            var saved = await Equipment.SaveAsync(id, Input with { Order = Order }, ct);
            TempData["RegistroSalvo"] = Source is null ? "Item salvo." : "Item cadastrado e retirado para esta ordem.";
            return LocalRedirect(Source is null ? Link($"/{saved:D}") : Back);
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Equipment.Require(manage: true);
        if (id.HasValue) Detail = await Equipment.DetailAsync(id.Value, ct);
        else if (Order is Guid order) Source = await Equipment.OrderAsync(order, null, ct);
        Technicians = await Equipment.TechniciansAsync(ct);
    }
}
