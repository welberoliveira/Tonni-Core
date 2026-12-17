using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public abstract class SstPpePage(SstPpe service) : RecordForm
{
    protected SstPpe Ppe { get; } = service;
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Site { get; set; }
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public Guid? Worker { get; set; }
    [BindProperty(SupportsGet = true, Name = "ca")] public string? Approval { get; set; }
    [BindProperty(SupportsGet = true, Name = "equipamento")] public string? Equipment { get; set; }
    [BindProperty(SupportsGet = true, Name = "matricula")] public string? Registration { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "de")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "ate")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "ghe")] public Guid? Group { get; set; }
    [BindProperty(SupportsGet = true, Name = "terceiro")] public Guid? ThirdParty { get; set; }
    [BindProperty(SupportsGet = true, Name = "troca-prevista")] public bool Due { get; set; }
    [BindProperty(SupportsGet = true, Name = "tablet")] public bool Tablet { get; set; }
    public string BasePath => $"{Request.PathBase}/epis";
    public string TabletWorkerPath => $"{Request.PathBase}{SstPpe.TabletPath}/{Worker:D}";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public bool Administrator => Ppe.Administrator;
    public bool MayReport => Ppe.CanReport;
    public static string? Iso(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string Display(DateOnly? day) => day?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "—";
    public static string Code(SstPpeDelivery row) => RecordCode.Format(row.Number, SstPpe.DeliveryPrefix);
    public static string Code(SstPpeLot row) => RecordCode.Format(row.Number, SstPpe.LotPrefix);
    protected SstPpeFilter Filter => new(Site, Worker, Search, Approval, Equipment, Registration, Status, From, To, Group, Due, ThirdParty);
    public string Link(string suffix = "", int? page = null, string? handler = null, string? state = null, bool? due = null, bool keepThirdParty = true) =>
        QueryHelpers.AddQueryString(BasePath + suffix, new Dictionary<string, string?> {
            ["pai"] = Site?.ToString("D"), ["trabalhador"] = Worker?.ToString("D"), ["q"] = Search, ["ca"] = Approval,
            ["equipamento"] = Equipment, ["matricula"] = Registration, ["situacao"] = state ?? Status,
            ["de"] = Iso(From), ["ate"] = Iso(To), ["ghe"] = Group?.ToString("D"), ["terceiro"] = keepThirdParty ? ThirdParty?.ToString("D") : null,
            ["troca-prevista"] = (due ?? Due) ? "true" : null,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null,
            ["tablet"] = Tablet ? "true" : null, ["handler"] = handler });
}

public sealed class SstPpeListModel(SstPpe service, SstStructure structure) : SstPpePage(service)
{
    public SstPpeDelivery? Detail { get; private set; }
    public SstPpeDelivery? Replacement { get; private set; }
    public IReadOnlyList<SstPpeDelivery> Rows { get; private set; } = [];
    public IReadOnlyList<SstChoice> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> ThirdParties { get; private set; } = [];
    public SstPpeClose? Closure { get; private set; }
    public bool MayEdit => Detail is { } row && Ppe.MayEdit(row);
    public bool MayClose => MayEdit || Administrator && Detail?.Status == SstPpe.InUse;
    public bool MayExchange => Administrator && Detail?.Status == SstPpe.InUse;

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Ppe.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros das entregas.");
        if (id is Guid record) await LoadAsync(record, ct);
        else
        {
            Sites = await structure.OptionsAsync(SstStructure.Groups, ct);
            ThirdParties = await structure.ThirdPartyOptionsAsync(null, true, ct);
            Rows = await Ppe.ListAsync(Filter, Index, ct);
        }
    }

    public async Task<IActionResult> OnPostBaixaAsync([FromRoute] Guid id, SstPpeClose input, CancellationToken ct)
    {
        Closure = input;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da baixa.");
            if (Tablet) ValidateTabletWorker(await Ppe.DeliveryAsync(id, ct));
            await Ppe.CloseAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Entrega encerrada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnGetFichaAsync([FromRoute] Guid id, CancellationToken ct)
    {
        if (Tablet) ValidateTabletWorker(await Ppe.DeliveryAsync(id, ct));
        var file = await Ppe.ReceiptAsync(id, ct);
        return File(file.Content, file.MediaType, file.Name);
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Detail = await Ppe.DeliveryAsync(id, ct);
        ValidateTabletWorker(Detail);
        if (Detail.ExchangeOfId is Guid previous) Replacement = await Ppe.DeliveryAsync(previous, ct);
    }

    private void ValidateTabletWorker(SstPpeDelivery row)
    {
        if (Tablet && Worker != row.WorkerId) throw new MissingRecord();
    }
}

public sealed class SstPpeDashboardModel(SstPpe service, SstStructure structure, SstInspections inspections) : SstPpePage(service)
{
    public SstPpeSummary Counts { get; private set; } = new(0, 0, 0, 0);
    public IReadOnlyList<SstChoice> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Groups { get; private set; } = [];
    public IReadOnlyList<SstChoice> ThirdParties { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        Ppe.RequireReport();
        Sites = await structure.OptionsAsync(SstStructure.Groups, ct);
        Groups = await inspections.GroupOptionsAsync(ct);
        ThirdParties = await structure.ThirdPartyOptionsAsync(null, true, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do painel.");
            Counts = await Ppe.SummaryAsync(Filter, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }
}
