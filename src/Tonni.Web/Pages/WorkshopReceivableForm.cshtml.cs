using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopReceivableFormModel(WorkshopReceivables service) : WorkshopReceivablePage
{
    [BindProperty] public Guid? ClientUnitId { get; set; }
    [BindProperty] public string? Description { get; set; }
    [BindProperty] public string? Reference { get; set; }
    [BindProperty] public string? ExpectedMethod { get; set; }
    [BindProperty] public DateOnly? IssuedOn { get; set; }
    [BindProperty] public DateOnly? DueOn { get; set; }
    [BindProperty] public string? Amount { get; set; }
    [BindProperty] public string? Schedule { get; set; }
    [BindProperty] public int Version { get; set; }
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public Guid? ContractOrder { get; set; }
    [BindProperty] public string? Period { get; set; }
    [BindProperty(SupportsGet = true, Name = "origem")] public string? SecurityEntry { get; set; }
    [BindProperty] public string? SecurityKey { get; set; }
    [BindProperty] public Guid? SecuritySite { get; set; }
    public ReceivableRow? Record { get; private set; }
    public IReadOnlyList<ReceivableClient> Clients { get; private set; } = [];
    public IReadOnlyList<PestBillingContract> Contracts { get; private set; } = [];
    public PestVisitCharge? VisitSource { get; private set; }
    public SecurityChargeSource? SecuritySource { get; private set; }
    public SecurityChargePreview? Preview { get; private set; }
    public IReadOnlyList<SecurityChargeSource> SecuritySources { get; private set; } = [];
    public IReadOnlyList<SecurityChargeSite> SecuritySites { get; private set; } = [];
    public bool IsPest => service.IsPest;
    public bool IsWater => service.IsWater;
    public bool IsSecurity => service.IsSecurity;
    public string Back => Record is { } row ? Link($"/{row.Id:D}")
        : VisitSource is { } visit ? $"{Request.PathBase}/visitas/{visit.Visit:D}"
        : SecurityEntry is not null && SecuritySource is { } origin
            ? $"{Request.PathBase}/{(origin.IsContract ? "contratos" : "ordens")}/{origin.Id:D}" : Link();
    public string FormAddress => Record is { } row ? Link($"/{row.Id:D}/editar") : VisitSource is { } visit
        ? QueryHelpers.AddQueryString(Link("/nova"), "visita", visit.Visit.ToString("D"))
        : IsSecurity && SecurityEntry is not null ? QueryHelpers.AddQueryString(Link("/nova"), "origem", SecurityEntry) : Link("/nova");
    public string PreviewAddress => QueryHelpers.AddQueryString(FormAddress, "handler", "Prever");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, [FromQuery] Guid? visita, CancellationToken ct)
    {
        service.Require(manage: true);
        if (IsSecurity && !service.MayCreate) throw new AccessDenied();
        if (id.HasValue)
        {
            var detail = await service.GetAsync(id.Value, ct);
            var row = Record = detail.Header;
            if (!IsSecurity && row.OrderId.HasValue || row.ActivityRecorded || row.Cancelled || row.CounterSale is not null || row.SupplyCharge is not null) return LocalRedirect(Back);
            ClientUnitId = row.ClientUnitId;
            Description = row.Description;
            Reference = row.Reference;
            ExpectedMethod = row.ExpectedMethod;
            IssuedOn = row.IssuedOn;
            DueOn = row.DueOn;
            Amount = WorkshopPayableFormModel.UiAmount(row.Amount);
            if (detail.Parts.Count > 1) Schedule = WorkshopReceivableScheduleModel.FormatParts(detail.Parts);
            Version = row.Version;
            ContractOrder = row.Origin?.Order;
            Period = row.Origin?.Period?.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
            if (row.SecurityOrigin is { } binding)
            {
                SecurityKey = binding.ContractId is Guid contract ? $"contrato:{contract:D}" : $"ordem:{row.OrderId:D}";
                SecuritySite = binding.SiteId;
            }
        }
        else
        {
            IssuedOn = WorkshopPayables.Today;
            if (service.HasClientBalance) ClientUnitId = ClientFilter;
            if (IsSecurity && SecurityEntry is not null)
            {
                SecuritySource = await service.SecuritySourceAsync(SecurityChoice(SecurityEntry), ct);
                if (SecuritySource.Receivable is Guid existing) return LocalRedirect(Link($"/{existing:D}"));
                SecurityKey = SecuritySource.Key;
                SecuritySite = SecuritySource.SiteId;
                ClientUnitId = SecuritySource.ClientUnitId;
                Description = SecuritySource.Description;
                Reference = SecuritySource.Code;
                DueOn = IssuedOn;
                if (SecuritySource.SuggestedAmount is decimal amount) Amount = WorkshopPayableFormModel.UiAmount(amount);
            }
            if (IsPest && visita is Guid source)
            {
                VisitSource = await service.PestVisitChargeAsync(source, ct) ?? throw new MissingRecord();
                if (VisitSource.Receivable is Guid existing) return LocalRedirect(Link($"/{existing:D}"));
                ClientUnitId = VisitSource.ClientId;
                ContractOrder = VisitSource.Order;
                Period = VisitSource.Period.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
                Description = "Serviço recorrente · " + VisitSource.Site[..Math.Min(220, VisitSource.Site.Length)];
                if (VisitSource.ApprovedAmount is decimal approved) Amount = WorkshopPayableFormModel.UiAmount(approved);
            }
        }
        await LoadClientsAsync(ct);
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, [FromQuery] Guid? visita, CancellationToken ct) => SubmitAsync(id, visita, false, ct);

    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, CancellationToken ct) =>
        IsSecurity ? SubmitAsync(id, null, true, ct) : Task.FromResult<IActionResult>(NotFound());

    private async Task<IActionResult> SubmitAsync(Guid? id, Guid? visita, bool preview, CancellationToken ct)
    {
        service.Require(manage: true);
        if (IsSecurity && !service.MayCreate) throw new AccessDenied();
        if (id.HasValue) Record = (await service.GetAsync(id.Value, ct)).Header;
        if (id is null && IsPest && visita is Guid source) VisitSource = await service.PestVisitChargeAsync(source, ct) ?? throw new MissingRecord();
        await LoadClientsAsync(ct);
        try
        {
            SecurityChargeOrigin? binding = null;
            if (IsSecurity)
            {
                if (id is null && SecurityEntry is not null && !string.Equals(SecurityEntry, SecurityKey, StringComparison.OrdinalIgnoreCase))
                    throw new Tonni.Application.InvalidData("Mantenha a ordem ou o contrato de origem.");
                binding = SecurityChoice(SecurityKey) with { SiteId = SecuritySite };
                if (Record is { } record) ClientUnitId = record.ClientUnitId;
                else
                {
                    SecuritySource = await service.SecuritySourceAsync(binding, ct);
                    ClientUnitId = SecuritySource.ClientUnitId;
                }
            }
            if (!ModelState.IsValid || ClientUnitId is null || IssuedOn is null || DueOn is null)
                throw new Tonni.Application.InvalidData("Informe o cliente, a emissão e o vencimento.");
            DateOnly? period = null;
            if (IsPest)
            {
                if (!DateOnly.TryParseExact(Period + "-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var date)) throw new Tonni.Application.InvalidData("Informe uma competência válida.");
                period = date;
                if (VisitSource is { } visit && (visit.Period != period || visit.ClientId != ClientUnitId || visit.Order != ContractOrder))
                    throw new Tonni.Application.InvalidData("Preserve os dados da visita vinculada.");
            }
            var input = new ReceivableInput(ClientUnitId.Value, Description, Reference, ExpectedMethod,
                IssuedOn.Value, DueOn.Value, WorkshopStockModel.ReadQuantity(Amount), Version,
                string.IsNullOrWhiteSpace(Schedule) ? null : WorkshopPayableFormModel.ReadParts(Schedule), ContractOrder, period, Operation, VisitSource?.Visit, binding);
            if (preview)
            {
                Preview = await service.PreviewSecurityChargeAsync(id, input, ct);
                return Page();
            }
            var saved = await service.SaveAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Cobrança salva.";
            return LocalRedirect(VisitSource is null ? Link($"/{saved:D}") : Back);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadClientsAsync(CancellationToken ct)
    {
        if (IsSecurity)
        {
            if (Record is null && SecurityEntry is null) SecuritySources = await service.SecuritySourcesAsync(ct);
            if (Record is null && (SecuritySource?.SiteId is null)) SecuritySites = await service.SecuritySitesAsync(ct);
            return;
        }
        var clients = await service.ClientsAsync(ct);
        Clients = Record is { } row && !clients.Any(client => client.LocalId == row.ClientUnitId)
            ? [new(row.ClientUnitId, row.Client), .. clients] : clients;
        if (IsPest && Record is null && VisitSource is null) Contracts = await service.PestContractsAsync(ct);
    }

    private static SecurityChargeOrigin SecurityChoice(string? key)
    {
        var parts = key?.Split(':', 2);
        if (parts?.Length != 2 || !Guid.TryParse(parts[1], out var id) || id == Guid.Empty)
            throw new Tonni.Application.InvalidData("Selecione uma ordem ou um contrato.");
        return parts[0] switch
        {
            "ordem" => new(id, null),
            "contrato" => new(null, id),
            _ => throw new Tonni.Application.InvalidData("Selecione uma origem válida.")
        };
    }
}
