using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class OrdersModel(WorkService work, CatalogService catalog, Access access, Product product,
    SecurityInventory inventory, OrderDocuments documents, StageDocuments stageDocuments, ExtinguisherSchedule extinguisherSchedule, ClimateAgenda climateAgenda,
    ClimateBilling climateBilling, WorkshopReceivables receivables, ClimateMonitoring monitoring, SecurityFleet fleet,
    ClimateOrderDirectory climateDirectory, TeamAdministration team, ClimateOrderDirectorySettings climateSettings, WaterOrderAgenda waterAgenda) : PageModel
{
    public Product Product => product;
    public bool IsSecurity => product.Slug == "seguranca";
    public bool IsClimate => product.Slug == "climatizacao";
    public bool IsWorkshop => product.Slug == "extintores";
    public bool IsWater => product.Slug == "agua-e-gas";
    public WaterAgendaResult? WaterAgenda { get; private set; }
    public string? WaterAgendaError { get; private set; }
    public bool MaySendWaterOrder => IsWater && WaterDocumentDeliveries.CanManage(access.Unit);
    public string WaterLink(string suffix = "", int? page = null, string? handler = null)
        => WaterAgendaLinks.Address(Request, suffix, page, handler);
    public ExtinguisherOrderPage? WorkshopDirectory { get; private set; }
    public string? WorkshopDirectoryError { get; private set; }
    public IReadOnlyList<TeamMember> WorkshopTechnicians { get; private set; } = [];
    public string WorkshopLink(string suffix = "", int? page = null, string? status = null, string? handler = null)
        => ExtinguisherOrderLinks.Address(Request, suffix, page, status, handler);
    public ClimateOrderDirectoryPage? ClimateDirectory { get; private set; }
    public ClimateOrderDirectoryPreference ClimateDirectoryPreference { get; private set; } = ClimateOrderDirectorySettings.Default();
    public bool MayCloseClimateOrders => IsClimate && climateBilling.MayCloseOrders;
    public bool MayRegisterClimateArrival => IsClimate && MayEdit &&
        Detail?.ClimateTiming?.CanRegisterArrival == true && Detail?.ClimateVisit?.Grouped != true;

    public async Task<IActionResult> OnPostChegadaClimaAsync(Guid id, int version, CancellationToken ct)
    {
        try { await work.RecordClimateArrivalAsync(id, version, ct); }
        catch (Tonni.Application.InvalidData error) { return await ExecutionFailureAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ExecutionFailureAsync(id, error.Message, 409, ct); }
        TempData["RegistroSalvo"] = "Chegada ao atendimento registrada.";
        return ReturnToOrder(id);
    }

    public string ClimateLink(string suffix = "", int? page = null, string? status = null, bool clearClient = false) =>
        ClimateOrderLinks.Address(Request, suffix, page, status, clearClient);

    public string ClimateClosingLink(Guid client, Guid order) =>
        QueryHelpers.AddQueryString(Request.PathBase + ClimateBilling.ClosingPath, new Dictionary<string, string?>
        { ["periodo"] = "qualquer", ["cliente"] = client.ToString("D"), ["selecionada"] = order.ToString("D") });
    public SecurityOrderDirectoryFilter SecurityFilter { get; private set; } = new();
    public SecurityOrderDirectoryPage? SecurityDirectory { get; private set; }
    public SecurityOrderSetup? SecuritySetup { get; private set; }
    public bool MayManageCompany => access.CanManageCompany;
    public bool MayManageClients => access.Unit.Can(Permission.Clients);

    public string SecurityLink(string suffix = "", int? page = null, string? status = null, string? period = null, string? handler = null) =>
        SecurityOrderLinks.Address(Request, suffix, page, status, period, handler,
            bool.TryParse(Request.Query["arquivados"], out var archived) && archived);

    public string StartFleetUse(Guid order) => QueryHelpers.AddQueryString(Request.PathBase + SecurityFleet.Path + "/usos/novo",
        new Dictionary<string, string?>
        {
            ["ordem"] = order.ToString("D"),
            ["voltar"] = SecurityLink($"/{order:D}") + "#deslocamentos-frota"
        });

    public string OrderHandler(Guid id, string handler) => IsSecurity ? SecurityLink($"/{id:D}", handler: handler)
        : IsClimate ? ClimateOrderLinks.Address(Request, $"/{id:D}", handler: handler)
        : IsWorkshop ? WorkshopLink($"/{id:D}", handler: handler)
        : IsWater ? WaterLink($"/{id:D}", handler: handler) : Url.Page("/Orders", handler, new { id })!;

    private IActionResult ReturnToOrder(Guid id) => IsSecurity ? LocalRedirect(SecurityLink($"/{id:D}"))
        : IsClimate ? LocalRedirect(ClimateLink($"/{id:D}"))
        : IsWorkshop ? LocalRedirect(WorkshopLink($"/{id:D}"))
        : IsWater ? LocalRedirect(WaterLink($"/{id:D}")) : RedirectToPage(new { id });
    public string? Search { get; private set; }
    public IReadOnlyList<WorkSummary> Rows { get; private set; } = [];
    public IReadOnlyList<CatalogRow> Suggestions { get; private set; } = [];
    public string SuggestionField => catalog.Definition.Field;
    public WorkView? Detail { get; private set; }
    public Guid? Occurrence { get; private set; }
    public SecurityFleetOrder? Fleet { get; private set; }
    public IReadOnlyList<SecurityMovementRow> PartMovements { get; private set; } = [];
    public IReadOnlyList<ExtinguisherAppointmentRow> Appointments { get; private set; } = [];
    public bool Archived { get; private set; }
    public int PageNumber { get; private set; }
    public const int PageSize = 25;
    public bool MayAssign => access.Unit.Administrator;
    public bool MayEdit => !IsClimate || ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersEdit);
    public bool MayArchive => IsClimate ? ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersArchive) : MayAssign;
    public bool MayAssignClimate => IsClimate && ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersAssign)
        && Detail is { Order.Archived: false, Order.Closed: null, ClimateVisit: null };
    public IReadOnlyList<TeamMember> ClimateTechnicians { get; private set; } = [];
    public bool MayViewWaterContract => access.Unit.Administrator && access.Unit.Can(Permission.Finance);
    public bool MayViewSecurityQuote => product.Slug == "seguranca" && SecurityQuotes.CanManage(access.Unit);
    public bool MayCreateSecurityCharge => product.Slug == "seguranca" && receivables.MayCreate
        && Detail is { Order.Closed: not null, Order.Archived: false };
    public Guid? SecurityCharge { get; private set; }
    public bool MayPrepareWaterFiscal => product.Slug == "agua-e-gas" && FiscalDocuments.CanManage(access.Unit)
        && Detail is { Order.Archived: false } detail && detail.History.Any(entry => entry.Stage == "entregas" && !entry.Held);
    public Guid? WorkshopCharge { get; private set; }
    public bool MayViewWaterPublicRequest => Product.Slug == "agua-e-gas" && WaterPublicOrders.CanManage(access.Unit);
    public bool MayManagePestVisits => product.Slug == "dedetizacao" && access.Unit.Administrator;
    public bool MayViewPestExpenses => product.Slug == "dedetizacao" && access.Unit.Can(Permission.Finance);
    public bool MayViewPestReports => product.Slug == "dedetizacao" && access.Unit.Can(Permission.Reports);
    public bool MayBookClimate { get; private set; }
    public bool MayViewClimateAgenda => IsClimate && ClimatePermissions.CanReadAgenda(access.Unit);
    public bool MayViewClimateBilling => product.Slug == "climatizacao" && access.Unit.Can(Permission.Finance);
    public bool MayReadClimateQuote => product.Slug == "climatizacao" && ClimatePermissions.CanReadQuotes(access.Unit);
    public bool MayReadClimateQr => product.Slug == "climatizacao" && ClimateQrRequests.CanManage(access.Unit);
    public Guid? ClimateClosingBill { get; private set; }
    public bool ClimateDeferred => Detail?.History.LastOrDefault(row => row.Stage == "recebimentos" && !row.Held) is { } entry
        && WorkService.Parse(entry.Values).GetValueOrDefault(ClimateBillingMode.Field) == ClimateBillingMode.Deferred;
    public bool MayPrepareClimateFiscal => product.Slug == "climatizacao" && ClimatePermissions.CanFiscal(access.Unit, ClimatePermissions.FiscalIssue)
        && Detail?.Order is { Archived: false, Closed: not null } && ClimateBill.HasValue;
    public bool MayViewClimateStock => IsClimate && ClimatePermissions.CanReadStock(access.Unit);
    public bool MayRegisterClimateOpportunity => IsClimate && access.Unit.Can(Permission.Operations);
    public bool MayViewClimateExecution => product.Slug == "climatizacao" && access.Unit.Can(Permission.Operations)
        && (Detail?.ClimateRecord is not null || Detail?.History.Any(entry => entry.Stage == "ordens" && !entry.Held && !entry.Clinical) == true);
    public Guid? ClimateBill { get; private set; }
    public ClimateOrderAlarmSource? ClimateAlarm { get; private set; }
    public bool MayCreate => IsClimate ? ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersCreate) : access.Unit.Can(Permission.Operations);
    public bool MayViewSolarProposal => product.Slug == "energia-solar" && access.Unit.Can(Permission.Finance);
    public bool MayViewSolarComparison => MayViewSolarProposal && access.SolarModuleEnabled(SolarPlanModules.Comparison);
    public bool MayUseEsocial => product.Slug == "sst" && access.Unit.Can(Permission.Clinical);
    public bool MayViewDocuments => product.Stages.Any(stage => stageDocuments.HasStage(stage.Key));
    public bool UseDedicatedStage => Detail?.Next is { } stage &&
        (product.Slug == "extintores" && (stage.Key is "recebimentos" or "lotes" or "inspecoes" or "orcamentos" or "recargas" or "selos" or "cobranca")
            || Detail.SolarSource is not null && stage.Key is "oportunidades" or "consumo" or "dimensionamento" or "propostas" or "aceite" or "projetos"
            || Detail.SolarInstallation is not null && stage.Key is SolarEngineering.Installation or SolarEngineering.ConnectionStage
            || Detail.ClimateEquipment is not null && stage.Key is "locais" or "equipamentos"
            || Detail.SstExposure is not null && stage.Key is "empregadores" or "ghe"
            || Detail.SecurityQuote is not null && stage.Key is "unidades" or "equipamentos"
            || product.Slug == "dedetizacao" && stage.Key is "visitas" or "retornos"
            || product.Slug == "agua-e-gas" && stage.Key is "pedidos" or "rotas"
            || product.Slug == "climatizacao" && (stage.Key is "agenda" or "ordens" || Detail.ClimateVisit is not null && stage.Key == "locais"
                || Detail.ClimateRecord is not null && stage.Key == "historico" || Detail.ClimateQuote is not null && stage.Key == "recebimentos"));
    public bool MayViewWorkshopBilling => product.Slug == "extintores" && access.Unit.Can(Permission.Finance)
        && Detail?.History.Any(entry => entry.Stage == "cobranca" && !entry.Held) == true;
    public string? StageError { get; private set; }
    public string? ExecutionError { get; private set; }
    public bool MayStartSecurityExecution => IsSecurity && MayCreate && Detail is { Order.AssignedId: not null } detail
        && SecurityOrderExecution.StatusOf(detail.Order) == SecurityOrderExecution.Pending;
    public Dictionary<string, string?> StageValues { get; private set; } = [];

    public async Task OnGetAsync(Guid? id, string? q, bool arquivados, int? p, CancellationToken ct)
    {
        Archived = arquivados;
        Search = q;
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        if (id.HasValue)
        {
            Detail = await work.GetAsync(id.Value, true, ct);
            if (MayAssignClimate) ClimateTechnicians = await team.AssigneesAsync(ct);
            Occurrence = await work.OccurrenceForOrderAsync(id.Value, ct);
            if (IsSecurity)
            {
                PartMovements = await inventory.HistoryAsync(null, id, 0, 8, ct);
                Fleet = await fleet.OrderAsync(id.Value, ct);
            }
            if (product.Slug == "extintores") Appointments = await extinguisherSchedule.ForOrderAsync(id.Value, ct);
            if (product.Slug == "climatizacao" && Detail.ClimateVisit is null && Detail.ClimateRecord is null) MayBookClimate = await climateAgenda.CanBookAsync(Detail.Order, ct);
            if (MayViewClimateBilling)
            {
                ClimateClosingBill = await climateBilling.ClosingBillForOrderAsync(id.Value, ct);
                ClimateBill = ClimateClosingBill ?? await climateBilling.ByOrderAsync(id.Value, ct);
            }
            if (product.Slug == "climatizacao" && access.Unit.Can(Permission.Operations))
                ClimateAlarm = await monitoring.AlarmSourceForOrderAsync(id.Value, ct);
            if (product.Slug == "seguranca" && access.Unit.Can(Permission.Finance)) SecurityCharge = await receivables.FindByOrderAsync(id.Value, ct);
            if (product.Slug == "extintores" && FiscalDocuments.CanManage(access.Unit))
                WorkshopCharge = await receivables.FindByOrderAsync(id.Value, ct);
            Archived = Detail.Order.Archived;
            if (Detail.Order.Closed is null && !Archived)
            {
                if (Detail.CanAdvance && !UseDedicatedStage && Detail.Next?.Key == catalog.Definition.Stage
                    && (product.Slug != "climatizacao" || ClimatePermissions.CanReadAssets(access.Unit)))
                    Suggestions = await catalog.ListAsync(null, false, 0, 100, ct);
            }
        }
        else if (IsSecurity)
        {
            SecurityFilter = SecurityOrderLinks.Filter(Request, arquivados);
            Archived = SecurityFilter.Status == SecurityOrderDirectoryFilter.Archived;
            SecurityDirectory = await work.SecurityOrderDirectoryAsync(SecurityFilter, (PageNumber - 1) * PageSize, PageSize, ct);
            if (MayAssign) SecuritySetup = await work.SecurityOrderSetupAsync(ct);
        }
        else if (IsClimate)
        {
            ClimateDirectoryPreference = await climateSettings.ReadAsync(ct);
            ClimateDirectory = await climateDirectory.ReadAsync(ClimateOrderLinks.Filter(Request, arquivados, ClimateDirectoryPreference.PageSize), ct);
            Archived = ClimateDirectory.Filter.Status == ClimateOrderDirectory.Archived;
        }
        else if (IsWorkshop)
        {
            access.Require(Permission.Operations);
            var directory = HttpContext.RequestServices.GetRequiredService<ExtinguisherOrderDirectory>();
            try
            {
                if (!ModelState.IsValid) throw new InvalidData("Confira os filtros da lista de ordens.");
                WorkshopDirectory = await directory.ReadAsync(ExtinguisherOrderLinks.Filter(Request, arquivados, PageNumber), ct);
                Archived = WorkshopDirectory.Filter.Status == ExtinguisherOrderDirectory.Archived;
                PageNumber = WorkshopDirectory.Filter.Page;
            }
            catch (InvalidData error)
            {
                WorkshopDirectoryError = error.Message;
                Response.StatusCode = StatusCodes.Status400BadRequest;
            }
            if (MayAssign) WorkshopTechnicians = await team.AssigneesAsync(ct);
        }
        else if (IsWater)
        {
            try
            {
                if (!ModelState.IsValid) throw new InvalidData("Confira os filtros da agenda.");
                WaterAgenda = await waterAgenda.ReadAsync(WaterAgendaLinks.Filter(Request, arquivados, PageNumber), ct);
            }
            catch (InvalidData error)
            {
                WaterAgendaError = error.Message;
                Response.StatusCode = StatusCodes.Status400BadRequest;
            }
        }
        else Rows = await work.ListAsync(q, (PageNumber - 1) * PageSize, PageSize, ct, Archived);
    }

    public async Task<IActionResult> OnPostAtribuirClimaAsync(Guid id, Guid? technician, int version, CancellationToken ct)
    {
        if (!ModelState.IsValid) return await ExecutionFailureAsync(id, "Confira o técnico e a versão da ordem.", 400, ct);
        try { await work.AssignClimateOrderAsync(id, new(technician, version), ct); }
        catch (Tonni.Application.InvalidData error) { return await ExecutionFailureAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ExecutionFailureAsync(id, error.Message, 409, ct); }
        TempData["RegistroSalvo"] = "Responsável da ordem atualizado.";
        return ReturnToOrder(id);
    }

    public async Task<IActionResult> OnPostEditarAsync(Guid id, string title, Guid client, Guid? assigned, DateOnly due, int version, CancellationToken ct)
    {
        await work.EditAsync(id, new EditWork(title, client, assigned, due, version), ct);
        return ReturnToOrder(id);
    }

    public async Task<IActionResult> OnPostArquivarAsync(Guid id, bool archived, int version, CancellationToken ct)
    {
        await work.SetArchivedAsync(id, archived, version, ct);
        return ReturnToOrder(id);
    }
    public async Task<IActionResult> OnPostIniciarExecucaoAsync(Guid id, int version, CancellationToken ct)
    {
        try { await work.StartSecurityOrderAsync(id, version, ct); }
        catch (Tonni.Application.InvalidData error) { return await ExecutionFailureAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ExecutionFailureAsync(id, error.Message, 409, ct); }
        TempData["RegistroSalvo"] = "Início da execução registrado.";
        return ReturnToOrder(id);
    }

    private async Task<IActionResult> ExecutionFailureAsync(Guid id, string error, int status, CancellationToken ct)
    {
        await OnGetAsync(id, null, false, null, ct);
        ExecutionError = error;
        Response.StatusCode = status;
        return Page();
    }

    public async Task<IActionResult> OnPostCreateAsync(string title, Guid client, Guid? assigned, DateOnly due, CancellationToken ct)
    {
        var id = await work.CreateAsync(new NewWork(title, client, assigned, due), ct);
        return ReturnToOrder(id);
    }

    public async Task<IActionResult> OnPostAdvanceAsync(Guid id, int version, string stage, Guid operation, CancellationToken ct)
    {
        if (product.Slug == "extintores" && (stage is "recebimentos" or "lotes" or "inspecoes" or "orcamentos" or "recargas" or "selos" or "cobranca")
            || product.Slug == "climatizacao" && stage == "agenda")
            return RedirectToPage("/OperationStage", new { id, etapa = stage });
        var form = await Request.ReadFormAsync(ct);
        StageValues = StageForm.Values(form);
        WorkResult result;
        try
        {
            var files = await StageForm.FilesAsync(form.Files, ct);
            result = await work.AdvanceAsync(id, new WorkAction(operation, version, stage, StageValues, Files: files), false, ct);
        }
        catch (Tonni.Application.InvalidData error) { return await StageFailureAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await StageFailureAsync(id, error.Message, 409, ct); }
        if (result.AwaitingApproval) TempData["RegistroSalvo"] = "Etapa encaminhada para aprovação.";
        else if (result.Held) TempData["RegistroSalvo"] = "A condição da transição manteve a ordem nesta etapa.";
        return ReturnToOrder(id);
    }

    private async Task<IActionResult> StageFailureAsync(Guid id, string error, int status, CancellationToken ct)
    {
        await OnGetAsync(id, null, false, null, ct);
        StageError = error;
        Response.StatusCode = status;
        return Page();
    }

    public async Task<IActionResult> OnPostDecidirAsync(Guid id, Guid approval, int version, bool approve, string? note, CancellationToken ct)
    {
        var result = await work.DecideApprovalAsync(id, approval, new(version, approve, note), ct);
        TempData["RegistroSalvo"] = result.Held ? "Aprovação registrada. A condição da transição manteve a ordem nesta etapa."
            : approve ? "Etapa aprovada." : "Etapa devolvida para correção.";
        return ReturnToOrder(id);
    }

    public async Task<IActionResult> OnGetFichaOsAsync(Guid id, CancellationToken ct)
    {
        var result = await waterAgenda.DocumentAsync(id, ct);
        Response.Headers.CacheControl = "private, no-store";
        return File(result.Content, "application/pdf", result.Name);
    }

    public async Task<IActionResult> OnGetDocumentoAsync(Guid id, CancellationToken ct)
    {
        var result = await documents.CreateAsync(id, ct);
        return File(result.Content, "application/pdf", result.Name);
    }
}
