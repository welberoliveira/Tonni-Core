using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestAssetFormModel(PestMonitoring service, PestInspectionDrafts drafts) : PestAssetPageModel(service)
{
    [BindProperty] public PestAssetInput Input { get; set; } = new(null, null, null, null, null, null, null);
    [BindProperty(SupportsGet = true, Name = "rascunhoInspecao")] public Guid? InspectionDraft { get; set; }
    public PestAssetDetail? Detail { get; private set; }
    public PestAssetView? Parent { get; private set; }
    public IReadOnlyList<PestChoice> Clients { get; private set; } = [];
    public IReadOnlyList<PestChoice> Addresses { get; private set; } = [];
    public IReadOnlyList<PestChoice> Areas { get; private set; } = [];
    private PestInspectionDraft? Source { get; set; }
    private bool ScopeLocked => Detail is not null || Parent is not null;
    public bool ClientLocked => ScopeLocked || Source?.Client is not null;
    public bool AddressLocked => ScopeLocked || Source?.Category == PestMonitoring.Point;
    public bool CategoryLocked => ScopeLocked || Source is not null;
    public bool AreaLocked => ScopeLocked || Source?.Category == PestMonitoring.Area;
    public bool IsInspectionPoint => Source?.Category == PestMonitoring.Point;
    public string FormAddress => QueryHelpers.AddQueryString(Link(Detail is { Item.Record.Id: var id } ? $"/{id:D}/editar" : "/novo"),
        new Dictionary<string, string?> { ["rascunhoInspecao"] = InspectionDraft?.ToString("D") });
    public string Back => Source is not null ? Source.Return(InspectionDraft!.Value)
        : Detail is { Item.Record.Id: var id } ? Link($"/{id:D}")
        : Parent is { Record.Id: var area } ? $"{BasePath}/{area:D}" : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o contexto do cadastro de manejo.");
        await LoadAsync(id, false, ct);
        Input = Detail is { Item.Record: var row } ? new(row.ClientUnitId, row.AddressId, row.AreaId, row.Category, row.Name, row.Reference, row.Notes, row.Version)
            : new(Parent?.Record.ClientUnitId ?? Source?.Client ?? Client, Parent?.Record.AddressId, Parent?.Record.Id,
                Source?.Category ?? Category ?? (Parent is not null ? PestMonitoring.Point : PestMonitoring.Area),
                null, null, null, Operation: Source?.AssetOperation ?? Guid.NewGuid());
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, true, ct);
        try
        {
            if (!ModelState.IsValid || Parent is { Record: var parent } && (Input.Area != parent.Id || Input.Client != parent.ClientUnitId)
                || Source is { } origin && (Input.Category != origin.Category || origin.Client.HasValue && Input.Client != origin.Client))
                throw new Tonni.Application.InvalidData("Confira os dados e a área de origem.");
            var saved = await Service.SaveAssetAsync(id, Source is null ? Input : Input with { Operation = Source.AssetOperation }, ct);
            if (Source is { Category: PestMonitoring.Area, PointOperation: Guid pointOperation } step)
            {
                var area = (await Service.AssetAsync(saved, ct)).Item.Record;
                TempData["RegistroSalvo"] = "Área salva. Cadastre o ponto para retomar a inspeção.";
                return LocalRedirect(drafts.Start(Request, step with { Client = area.ClientUnitId, Area = area.Id,
                    Category = PestMonitoring.Point, AssetOperation = pointOperation, PointOperation = null }));
            }
            if (Source is not null)
            {
                TempData["RegistroSalvo"] = "Ponto salvo e selecionado na inspeção.";
                return LocalRedirect(Source.Return(InspectionDraft!.Value, saved));
            }
            TempData["RegistroSalvo"] = "Cadastro de manejo salvo.";
            return LocalRedirect(!id.HasValue && Parent is not null ? Back : Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, bool saving, CancellationToken ct)
    {
        Service.Require(true);
        if (Request.Query.ContainsKey("rascunhoInspecao") && !InspectionDraft.HasValue || InspectionDraft.HasValue && id.HasValue)
            throw new MissingRecord();
        if (InspectionDraft.HasValue) Source = await drafts.SourceAsync(InspectionDraft.Value, saving, ct);
        if (id.HasValue)
        {
            Detail = await Service.AssetAsync(id.Value, ct);
            if (!Detail.Item.Record.Active) throw new Tonni.Application.InvalidData("Restaure o cadastro antes de editar.");
        }
        else if ((Source is null ? Area : Source.Area) is Guid area)
        {
            Parent = (await Service.AssetAsync(area, ct)).Item;
            if (!Parent.Record.Active || Parent.Record.Category != PestMonitoring.Area
                || Source?.Client is Guid client && Parent.Record.ClientUnitId != client)
                throw new MissingRecord();
        }
        Clients = await Service.ClientsAsync(ct);
        Addresses = await Service.AddressesAsync(ct);
        if (Source?.Client is Guid customer)
        {
            Clients = Clients.Where(row => row.Id == customer).ToArray();
            Addresses = Addresses.Where(row => row.Client == customer).ToArray();
        }
        Areas = await Service.ChoicesAsync(PestMonitoring.Area, Source?.Client, ct);
    }
}
