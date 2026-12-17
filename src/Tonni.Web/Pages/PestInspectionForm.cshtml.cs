using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestInspectionFormModel(PestMonitoring service, PestInspectionDrafts drafts) : PestInspectionPageModel(service)
{
    [BindProperty] public PestInspectionInput Input { get; set; } = new(null, null, null, null, null, null, null);
    public PestInspectionDetail? Detail { get; private set; }
    public WorkView? Source { get; private set; }
    public IReadOnlyList<PestChoice> Points { get; private set; } = [];
    public IReadOnlyList<PestChoice> Targets { get; private set; } = [];
    public Guid? FixedPoint => Detail?.Record.PointId ?? Point;
    private string FormSuffix => Detail is { Record.Id: var id } ? $"/{id:D}/editar" : "/novo";
    public string FormAddress => Link(FormSuffix);
    public string NewPoint => Link(FormSuffix, handler: "NovoPonto");
    public string NewArea => Link(FormSuffix, handler: "NovaArea");
    public bool MayAddPoint => MayManage && Detail is null && FixedPoint is null && Source?.Order.Archived != true;
    public bool HasActiveArea { get; private set; }
    public string Back => Detail is { Record.Id: var id } ? Link($"/{id:D}") : Order is Guid order ? $"{Request.PathBase}/ordens/{order:D}"
        : Point is Guid point ? $"{Request.PathBase}/areas-pragas/{point:D}" : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? rascunhoInspecao, Guid? pontoCriado, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a origem da inspeção.");
        await LoadAsync(id, ct);
        Input = Detail is { Record: var row } ? new(row.PointId, row.PestId, row.OrderId, row.PestId.HasValue ? null : row.Pest, row.InspectedOn,
            row.Evidence, row.Action, row.Version) : new(FixedPoint, null, Source?.Order.Id, null, PestMonitoring.Today,
                Evidence ?? PestMonitoring.EvidenceLevels[0], null, Operation: Guid.NewGuid());
        if (rascunhoInspecao is Guid token)
        {
            if (!MayAddPoint) throw new AccessDenied();
            var draft = await drafts.SourceAsync(token, false, ct);
            if (draft.Form != FormAddress) throw new MissingRecord();
            Input = draft.Input;
            if (pontoCriado is Guid created)
            {
                if (draft.Category != PestMonitoring.Point || !Points.Any(point => point.Id == created
                    && (!draft.Client.HasValue || point.Client == draft.Client) && (!draft.Area.HasValue || point.Area == draft.Area)))
                    throw new MissingRecord();
                Input = Input with { Point = created };
            }
        }
        return Page();
    }

    public Task<IActionResult> OnPostNovoPontoAsync([FromRoute] Guid? id, CancellationToken ct) =>
        OpenAssetFormAsync(id, PestMonitoring.Point, ct);

    public Task<IActionResult> OnPostNovaAreaAsync([FromRoute] Guid? id, CancellationToken ct) =>
        OpenAssetFormAsync(id, PestMonitoring.Area, ct);

    private async Task<IActionResult> OpenAssetFormAsync(Guid? id, string category, CancellationToken ct)
    {
        Service.Require(true);
        await LoadAsync(id, ct);
        if (!MayAddPoint || category == PestMonitoring.Area && Area.HasValue) throw new AccessDenied();
        try
        {
            var point = Points.FirstOrDefault(item => item.Id == Input.Point);
            if (!ModelState.IsValid || Input.Order != Source?.Order.Id || Input.Point.HasValue && point is null)
                throw new Tonni.Application.InvalidData("Confira os dados e a origem da inspeção.");
            var client = Source?.Order.ClientUnitId ?? Client ?? point?.Client;
            var area = Area;
            if (area is Guid key)
            {
                var parent = (await Service.AssetAsync(key, ct)).Item.Record;
                if (!parent.Active || parent.Category != PestMonitoring.Area || client.HasValue && client != parent.ClientUnitId)
                    throw new Tonni.Application.InvalidData("Selecione uma área ativa do cliente da inspeção.");
                client = parent.ClientUnitId;
            }
            var draft = new PestInspectionDraft(FormAddress, Source?.Order.Id, client, area, category, Guid.NewGuid(), Input,
                category == PestMonitoring.Area ? Guid.NewGuid() : null);
            return LocalRedirect(drafts.Start(Request, draft));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || Input.Order != Source?.Order.Id || FixedPoint.HasValue && Input.Point != FixedPoint
                || Input.Point.HasValue && !Points.Any(point => point.Id == Input.Point))
                throw new Tonni.Application.InvalidData("Confira os dados e a origem da inspeção.");
            var saved = await Service.SaveInspectionAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Inspeção salva em rascunho.";
            return LocalRedirect(!id.HasValue && (Order.HasValue || Point.HasValue) ? Back : Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Service.Require();
        if (id.HasValue)
        {
            Detail = await Service.InspectionAsync(id.Value, ct);
            if (Detail.Record.Status != PestMonitoring.Draft) throw new Tonni.Application.InvalidData("Altere apenas inspeções em rascunho.");
        }
        if ((Detail?.Record.OrderId ?? Order) is Guid order) Source = await Service.OrderAsync(order, ct);
        var client = Source?.Order.ClientUnitId ?? Detail?.Record.ClientUnitId ?? Client;
        Points = await Service.ChoicesAsync(PestMonitoring.Point, client, ct);
        if (FixedPoint is Guid point && !Points.Any(item => item.Id == point)) throw new MissingRecord();
        Targets = await Service.ChoicesAsync(PestMonitoring.Target, client, ct);
        if (MayAddPoint)
            HasActiveArea = (await Service.ChoicesAsync(PestMonitoring.Area, client, ct)).Any(area => !Area.HasValue || area.Id == Area);
    }
}
