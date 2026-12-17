using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class OrderFormModel(WorkService work, CompanyService company, Access access, TeamAdministration team, ClimateAssets climate,
    ClimateProcedures procedures, SstStructure sst, Product product, LocalFormDrafts drafts, SecurityOrderReports securityReports,
    SecurityOperations securityOperations, SecurityChecklists checklists, SecurityServiceCatalog serviceCatalog,
    ClimateOrderIntake climateIntake, ClimateOrderDrafts climateDrafts) : RecordForm
{
    [BindProperty, FromForm(Name = "formCompany")] public Guid FormCompany { get; set; }
    [BindProperty, FromForm(Name = "formBranch")] public Guid FormBranch { get; set; }
    [BindProperty(SupportsGet = true, Name = "equipamento")] public Guid? EquipmentId { get; set; }
    public ClimateEquipmentSnapshot? Equipment { get; private set; }
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public Guid? WorkerId { get; set; }
    [BindProperty(SupportsGet = true, Name = "ghe")] public Guid? GroupId { get; set; }
    public SstExposureSnapshot? Exposure { get; private set; }
    [BindProperty(SupportsGet = true, Name = "contrato")] public Guid? SupplyId { get; set; }
    public WaterSupplyChoice? Supply { get; private set; }
    public bool MayChooseWorker => product.Slug == "sst" && Detail is null && Exposure is null;
    public bool IsClimate => product.Slug == "climatizacao";
    public bool IsWorkshop => product.Slug == "extintores";
    public bool IsWater => product.Slug == "agua-e-gas";
    [BindProperty] public bool WaterAppointmentSubmitted { get; set; }
    [BindProperty] public string? WaterDay { get; set; }
    [BindProperty] public string? WaterTime { get; set; }
    public string? WaterBack => IsWater ? WaterAgendaLinks.Address(Request, Detail is { } detail ? $"/{detail.Order.Id:D}" : "") : null;
    public bool MayEditWorkshopLinks => IsWorkshop && access.CanAccessClients(product.Slug);
    public bool MaySetWorkshopEstimate => IsWorkshop && WorkService.CanSetExtinguisherEstimate(access.Unit);
    [BindProperty] public ExtinguisherOpeningForm WorkshopOpening { get; set; } = new();
    public ExtinguisherOrderClientOptions? WorkshopOptions { get; private set; }
    public bool ShowClimateFields => IsClimate && (Detail is null || Detail.ClimateOpening is not null);
    public bool MayEditOpeningItems => ShowClimateFields && ClimatePermissions.CanManageFinance(access.Unit);
    public bool MayRegisterOpeningService => Detail is null && MayEditOpeningItems;
    public bool MayRegisterOpeningProduct => MayRegisterOpeningService && ClimatePermissions.CanManageStock(access.Unit);
    public IReadOnlyList<ClimateOpeningItemChoice> OpeningItemChoices { get; private set; } = [];
    public bool ClimateCategoryFixed => Detail?.ClimateVisit is not null || Detail?.ClimateRecord is not null
        || Detail?.History.Any(item => item.Stage == "ordens" && !item.Held) == true;
    [BindProperty] public ClimateIntakeForm Opening { get; set; } = new();
    public ClimateOrderOptions ClimateOptions { get; private set; } = new([], [], []);
    public string ClimateToday => ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    public bool MayChooseProcedure => product.Slug == "climatizacao" && Detail is null;
    [BindProperty] public Guid? ProcedureId { get; set; }
    public IReadOnlyList<ClimateProcedureChoice> Procedures { get; private set; } = [];
    public bool MaySetSecurityDetails => product.Slug == "seguranca" && !FixedContext;
    [BindProperty] public string? SecurityKind { get; set; }
    [BindProperty] public string? SecurityInitialStatus { get; set; }
    [BindProperty] public Guid? SecurityAssetId { get; set; }
    public IReadOnlyList<SecurityOrderEquipment> SecurityEquipment { get; private set; } = [];
    public bool MayEditAssets { get; private set; }
    public bool AllowsServicesWithoutEquipment { get; private set; }
    public bool MayEditPrimaryAsset => MaySetSecurityDetails && MayEditAssets
        && (MayScheduleSecurity || Detail?.SecurityAppointment is not { Cancelled: null });
    [BindProperty] public List<Guid> AdditionalAssets { get; set; } = [];
    [BindProperty] public bool AdditionalAssetsSubmitted { get; set; }
    [BindProperty] public SecurityPlanningForm Planning { get; set; } = new();
    public bool MayScheduleSecurity => MaySetSecurityDetails && access.Unit.Administrator;
    public IReadOnlyList<SecurityOption> SecuritySites { get; private set; } = [];
    public IReadOnlyList<SecurityOption> SecuritySystems { get; private set; } = [];
    public IReadOnlyList<SecurityChecklist> SecurityTemplates { get; private set; } = [];
    public bool ShowSecurityItems => product.Slug == "seguranca";
    public bool MayEditCheckItems => ShowSecurityItems && Detail?.History.Any(item => item.Stage == "checklists" && !item.Held) != true;
    [BindProperty] public bool SecurityItemsSubmitted { get; set; }
    [BindProperty] public List<Guid> ServiceIds { get; set; } = [];
    [BindProperty] public List<SecurityOrderCheckEditor> CheckItems { get; set; } = [];
    public IReadOnlyList<SecurityService> ServiceOptions { get; private set; } = [];
    public WorkView? Detail { get; private set; }
    public Guid? Occurrence { get; private set; }
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    public IReadOnlyList<TeamMember> Team { get; private set; } = [];
    public bool FixedContext => Occurrence.HasValue || Detail is { VisitId: not null, SecurityAppointment: null };
    public bool MayAssign => access.Unit.Administrator && !FixedContext && (!IsClimate ||
        ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersAssign)
        && Detail?.ClimateVisit is null && Detail?.ClimateRecord is null);
    public bool MayExecuteClimate => IsClimate && ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersEdit);
    public bool MayRegisterClimateVisit => IsClimate && Detail is null && ClimateVisitRegistration.CanRegister(access.Unit);
    public string ClimateVisitLink(string path, bool repair = false, string? material = null, bool sheet = false)
    {
        var preventive = path == ClimateVisitRegistration.PreventivePath;
        return QueryHelpers.AddQueryString(Request.PathBase + path, new Dictionary<string, string?>
        {
            ["cliente"] = !preventive && Client != Guid.Empty ? Client.ToString("D") : null,
            ["local"] = Opening.Place?.ToString("D"), ["equipamento"] = (Opening.Equipment ?? EquipmentId)?.ToString("D"),
            ["origemOrdem"] = preventive ? null : "true", ["conserto"] = repair ? "true" : null,
            ["material"] = material, ["folha"] = sheet ? "true" : null
        });
    }
    public bool MayScheduleClimate => MayAssign && MayExecuteClimate && ClimatePermissions.CanManageAgenda(access.Unit);
    public bool MayOpenClients => access.CanAccessClients(product.Slug);
    public bool MaySelectClient => Equipment is null && Exposure is null && Supply is null && Detail?.WaterSupply is null
        && Detail?.ClimateQuote is null && Detail?.ClimateOpening is null && Detail?.SecurityAppointment is null && !FixedContext
        && (Detail is null || Detail.Order.Step == 0);
    public bool MayRegisterClient => Detail is null && MaySelectClient && access.CanAccessClients(product.Slug, manage: true);
    private string NewOrderForm => ShowSecurityItems ? SecurityOrderLinks.Address(Request, "/novo", archived: Archived)
        : IsClimate ? ClimateOrderLinks.Address(Request, "/novo")
        : IsWorkshop ? ExtinguisherOrderLinks.Address(Request, "/novo")
        : IsWater ? WaterAgendaLinks.Address(Request, "/novo") : Address(Request, "ordens", null, Search, PageNumber, Archived);
    public string? WorkshopBack => IsWorkshop ? ExtinguisherOrderLinks.Address(Request, Detail is { } detail ? $"/{detail.Order.Id:D}" : "") : null;
    public string? ClimateBack => IsClimate ? ClimateOrderLinks.Address(Request, Detail is { } detail ? $"/{detail.Order.Id:D}" : "") : null;
    public string? SecurityBack => ShowSecurityItems ? SecurityOrderLinks.Address(Request, archived: Archived) : null;
    public string NewClientAction => QueryHelpers.AddQueryString(NewOrderForm, "handler", "NovoCliente");
    public string SaveDraftAction => QueryHelpers.AddQueryString(NewOrderForm, "handler", "Rascunho");
    public string NewCatalogItemAction(string kind) =>
        QueryHelpers.AddQueryString(NewOrderForm, new Dictionary<string, string?> { ["handler"] = "NovoItem", ["tipo"] = kind });
    public int Version { get; private set; }
    public string? Subject { get; private set; }
    public Guid Client { get; private set; }
    public Guid? Assigned { get; private set; }
    public string? Due { get; private set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, [FromQuery] Guid? rascunhoOrdem, [FromQuery] Guid? clienteCriado,
        [FromQuery] Guid? rascunho, CancellationToken ct)
    {
        ClimateOrderDraftData? savedDraft = null;
        if (Request.Query.ContainsKey("rascunho"))
        {
            if (!IsClimate || id.HasValue || rascunho is not Guid draftId || Request.Query.ContainsKey("rascunhoOrdem"))
                throw new MissingRecord();
            savedDraft = await climateDrafts.ReadAsync(draftId, ct);
            EquipmentId = savedDraft.SourceEquipment;
        }
        await LoadAsync(id, ct);
        if (savedDraft is not null)
        {
            Opening = savedDraft.Opening;
            Subject = savedDraft.Title;
            Client = Equipment?.ClientUnitId ?? savedDraft.Client ?? Guid.Empty;
            Assigned = MayAssign ? savedDraft.Assigned : null;
            Due = savedDraft.Due;
            ProcedureId = savedDraft.Procedure;
            return Page();
        }
        if (Request.Query.ContainsKey("rascunhoOrdem") || Request.Query.ContainsKey("clienteCriado"))
        {
            if (!ModelState.IsValid || rascunhoOrdem is not Guid token || id.HasValue || !MayRegisterClient) throw new MissingRecord();
            var draft = drafts.Read<OrderClientDraft>(access, token);
            if (draft is null || draft.Form != NewOrderForm) throw new MissingRecord();
            if (clienteCriado is Guid created && !Clients.Any(item => item.LocalId == created)) throw new MissingRecord();
            Subject = draft.Subject;
            Due = draft.Due;
            if (IsWater) (WaterDay, WaterTime) = (draft.WaterDay, draft.WaterTime);
            Client = clienteCriado ?? draft.Client ?? Guid.Empty;
            Assigned = MayAssign ? draft.Assigned : null;
            ProcedureId = MayChooseProcedure ? draft.Procedure : null;
            SecurityKind = MaySetSecurityDetails ? draft.SecurityKind : null;
            SecurityInitialStatus = MaySetSecurityDetails ? draft.SecurityInitialStatus : null;
            SecurityAssetId = MayEditPrimaryAsset && !clienteCriado.HasValue ? draft.SecurityAssetId : null;
            if (MayEditAssets && !clienteCriado.HasValue) AdditionalAssets = draft.SecurityAdditionalAssets?.ToList() ?? [];
            if (MaySetSecurityDetails && draft.SecurityPlanning is { } saved)
                Planning = clienteCriado.HasValue ? saved with { Site = null, System = null, Checklist = null } : saved;
            if (ShowSecurityItems && draft.SecurityItems is { } items) PopulateItems(items.Services, items.CheckItems);
            if (ShowClimateFields && draft.ClimateOpening is { } savedOpening)
                Opening = clienteCriado.HasValue ? savedOpening with { Place = null, Room = null, Equipment = null, ServiceAddress = new() } : savedOpening;
            if (IsWorkshop && draft.WorkshopOpening is { } workshop)
                WorkshopOpening = clienteCriado.HasValue ? workshop with { AddressId = null, ContactId = null } : workshop;
            await LoadWorkshopOptionsAsync(ct);
            return Page();
        }
        if (Detail is { } detail)
        {
            var order = detail.Order;
            if (order.Archived || order.Closed.HasValue) return ShowSecurityItems ? LocalRedirect(SecurityOrderLink(order.Id))
                : IsClimate ? LocalRedirect(ClimateOrderLinks.Address(Request, $"/{order.Id:D}"))
                : IsWorkshop ? LocalRedirect(ExtinguisherOrderLinks.Address(Request, $"/{order.Id:D}"))
                : RedirectToPage("/Orders", new { id, q = Search, p = PageNumber });
            Version = order.Version;
            Subject = order.Title;
            Client = order.ClientUnitId;
            Assigned = order.AssignedId;
            Due = WorkService.DueDay(order.Due).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            if (IsWater && order.WaterScheduledAt is { } scheduled)
            {
                var local = WaterOrderAgenda.LocalTime(scheduled);
                WaterDay = local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                WaterTime = local.ToString("HH:mm", CultureInfo.InvariantCulture);
            }
            if (detail.ClimateOpening is { } opening)
                Opening = new()
                {
                    Category = opening.Category, Priority = opening.Priority, Problem = opening.Problem, Notes = opening.Notes,
                    CustomerNotes = opening.CustomerNotes, Place = opening.Location.PlaceId,
                    ServiceAddress = opening.ServiceAddress?.ToInput() ?? new(),
                    Items = MayEditOpeningItems ? opening.Items?.Select(ClimateOpeningItemEditor.From).ToList() ?? [] : []
                };
            if (detail.WorkshopOpening is { } workshop) WorkshopOpening = ExtinguisherOpeningForm.From(workshop);
            SecurityKind = order.SecurityKind;
            SecurityAssetId = order.SecurityAssetId;
            AdditionalAssets = detail.SecurityEquipment?.Additional.Select(item => item.Id).ToList() ?? [];
            if (detail.SecurityItems is { } savedItems) PopulateItems(savedItems.Services.Select(item => item.Id), savedItems.CheckItems);
            if (MaySetSecurityDetails)
            {
                var appointment = detail.SecurityAppointment is { Cancelled: null } active ? active : null;
                Planning = new(order.SecurityRequestedAt is { } requested ? SecurityScheduling.LocalDateTime(requested) : null,
                    order.SecurityEstimatedMinutes, order.SecurityInternalNotes,
                    appointment is null ? null : SecurityScheduling.LocalDateTime(appointment.Starts),
                    appointment?.SiteId, appointment?.SystemId, appointment?.ChecklistId);
            }
        }
        else if (Equipment is { } equipment)
        {
            Subject = "Manutenção · " + equipment.Code + " · " + equipment.Room;
            Opening.Place = equipment.PlaceId;
            Opening.Room = equipment.RoomId;
            Opening.Equipment = equipment.EquipmentId;
        }
        else if (IsClimate && ClimateOrderLinks.Filter(Request).Client is Guid client && Clients.Any(item => item.LocalId == client))
            Client = client;
        else if (Exposure is { } exposure) Subject = "Atendimento ocupacional · " + exposure.Registration + " · " + exposure.GroupCode;
        else if (Supply is { } supply)
        {
            Subject = "Pedido de fornecimento · " + supply.Code;
            var today = WaterPricing.Today;
            Due = (supply.StartsOn > today ? supply.StartsOn : today).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        }
        await LoadWorkshopOptionsAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostNovoClienteAsync([FromRoute] Guid? id, string? title, Guid? client, Guid? assigned,
        string? due, CancellationToken ct)
    {
        await LoadAsync(id, ct, submitting: true);
        if (id.HasValue || !MayRegisterClient) throw new AccessDenied();
        Subject = title;
        Client = client ?? Guid.Empty;
        Assigned = MayAssign ? assigned : null;
        Due = due;
        await LoadWorkshopOptionsAsync(ct);
        if (!ModelState.IsValid || title is { Length: > 180 } || due is { Length: > 10 }
            || IsWater && (WaterDay is { Length: > 10 } || WaterTime is { Length: > 5 })
            || ShowClimateFields && (Opening.Category is { Length: > 20 } || Opening.Priority is { Length: > 20 }
                || Opening.Problem is { Length: > 1500 } || Opening.Notes is { Length: > 1500 } || Opening.Service is { Length: > 300 }
                || Opening.CustomerNotes is { Length: > 1500 } || !Opening.ValidItemDraft() || !Opening.ServiceAddress.FitsDraft())
            || client.HasValue && !Clients.Any(item => item.LocalId == client)
            || Assigned.HasValue && !Team.Any(item => item.Account == Assigned)
            || ProcedureId.HasValue && (!MayChooseProcedure || !Procedures.Any(item => item.Id == ProcedureId))
            || SecurityKind is not null && (!MaySetSecurityDetails || !SecurityOrderReports.Kinds.Contains(SecurityKind))
            || SecurityInitialStatus is not null && (!MaySetSecurityDetails || !SecurityOrderExecution.IsInitialStatus(SecurityInitialStatus))
            || SecurityAssetId.HasValue && (!MaySetSecurityDetails || !SecurityEquipment.Any(item => item.Id == SecurityAssetId && item.ClientId == client))
            || Planning.InternalNotes is { Length: > 2000 }
            || IsWorkshop && (WorkshopOpening.Description is { Length: > 2000 } || WorkshopOpening.Estimate is { Length: > 24 })
            || ServiceIds.Count > 20 || CheckItems.Count > 20 || CheckItems.Any(item => item.Question is { Length: > 180 })
            || AdditionalAssets.Count > 20)
            return FormError("Confira os dados da operação antes de cadastrar o cliente.");
        var form = NewOrderForm;
        var draft = new OrderClientDraft(form, Subject, client, Assigned, Due, ProcedureId, SecurityKind, SecurityAssetId,
            MaySetSecurityDetails ? Planning : null, ReadItems(), ReadAdditionalAssets(), SecurityInitialStatus,
            ShowClimateFields ? Opening : null, IsWorkshop ? WorkshopOpening : null, IsWater ? WaterDay : null, IsWater ? WaterTime : null);
        var draftSize = 1024L + 2L * (form.Length + (Subject?.Length ?? 0) + (draft.SecurityPlanning?.InternalNotes?.Length ?? 0)
            + CheckItems.Sum(item => item.Question?.Length ?? 0) + (draft.ClimateOpening?.Problem?.Length ?? 0)
            + (draft.ClimateOpening?.Notes?.Length ?? 0) + (draft.ClimateOpening?.Service?.Length ?? 0)
            + (draft.ClimateOpening?.CustomerNotes?.Length ?? 0) + (draft.ClimateOpening?.Items.Sum(item => item.DraftSize) ?? 0)
            + (draft.ClimateOpening is null ? 0 : 650)
            + (draft.WorkshopOpening?.Description?.Length ?? 0) + (draft.WorkshopOpening?.Estimate?.Length ?? 0)) + 36L * (ServiceIds.Count + AdditionalAssets.Count);
        var token = drafts.Save(access, draft, draftSize);
        return LocalRedirect(QueryHelpers.AddQueryString($"{Request.PathBase}/clientes/novo", "rascunhoOrdem", token.ToString("D")));
    }

    public Task<IActionResult> OnPostRascunhoAsync([FromRoute] Guid? id, string? title, Guid? client, Guid? assigned, string? due, CancellationToken ct) =>
        SaveOpeningDraftAsync(id, title, client, assigned, due, null, ct);

    public Task<IActionResult> OnPostNovoItemAsync([FromRoute] Guid? id, string? title, Guid? client, Guid? assigned, string? due,
        string? tipo, CancellationToken ct)
    {
        if (tipo is not ("servico" or "produto")) throw new MissingRecord();
        return SaveOpeningDraftAsync(id, title, client, assigned, due, tipo, ct);
    }

    private async Task<IActionResult> SaveOpeningDraftAsync(Guid? id, string? title, Guid? client, Guid? assigned, string? due,
        string? catalog, CancellationToken ct)
    {
        if (!IsClimate || id.HasValue) throw new MissingRecord();
        await LoadAsync(null, ct, submitting: true);
        Subject = title;
        Client = Equipment?.ClientUnitId ?? client ?? Guid.Empty;
        Assigned = MayAssign ? assigned : null;
        Due = due;
        if (!ModelState.IsValid) return FormError("Confira os campos do rascunho.");
        if (catalog is not null && !(catalog == "servico" ? MayRegisterOpeningService : MayRegisterOpeningProduct))
            throw new AccessDenied();
        if (catalog is not null && Opening.Items.Count >= ClimateOpeningItems.Limit)
            return FormError("Remova uma linha da ordem antes de cadastrar outro item.");
        try
        {
            await climateDrafts.SaveAsync(new(title, Client == Guid.Empty ? null : Client, Assigned, due, ProcedureId, EquipmentId, Opening), ct);
            if (catalog is not null)
            {
                var path = catalog == "servico" ? ClimateServiceCatalog.Path : "/estoque";
                return LocalRedirect(QueryHelpers.AddQueryString(Request.PathBase + path + "/novo", "rascunhoItem", Opening.Operation.ToString("D")));
            }
            TempData["RegistroSalvo"] = "Rascunho salvo.";
            return LocalRedirect(QueryHelpers.AddQueryString(NewOrderForm, "rascunho", Opening.Operation.ToString("D")));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, int version, string? title, Guid client, Guid? assigned, string? due, CancellationToken ct)
    {
        await LoadAsync(id, ct, submitting: true);
        Version = version;
        Subject = title;
        Client = Equipment?.ClientUnitId ?? Exposure?.ClientUnitId ?? Supply?.ClientId ?? (MaySelectClient ? client : Detail!.Order.ClientUnitId);
        Assigned = MayAssign ? assigned : Detail?.Order.AssignedId;
        Due = due;
        await LoadWorkshopOptionsAsync(ct);
        var parsed = DateOnly.TryParseExact(due, "yyyy-MM-dd", out var deadline);
        if (!ModelState.IsValid || !parsed && (id.HasValue || !IsClimate || !string.IsNullOrWhiteSpace(due)))
            return FormError("Confira o cliente, o responsável e as datas da operação.");
        if (id.HasValue && SecurityInitialStatus is not null) return FormError("Registre o início da execução pela ficha da ordem.");
        try
        {
            if (id is null && IsClimate)
            {
                if (Opening.Performed != Opening.PerformedOn.HasValue)
                    return FormError(Opening.Performed ? "Informe a data do atendimento realizado." : "Confira se o serviço já foi realizado.");
                if (EquipmentId.HasValue && Opening.Equipment != EquipmentId)
                    return FormError("Mantenha o equipamento de origem da ordem.");
                var created = await climateIntake.CreateAsync(new(Opening.Operation, title ?? "", Client, Assigned, parsed ? deadline : null,
                    Opening.Place ?? Guid.Empty, Opening.Room, EquipmentId ?? Opening.Equipment, ProcedureId, Opening.Fields,
                    Opening.ScheduledStart, Opening.ScheduledMinutes, Opening.PerformedOn, Opening.PerformedAt, Opening.Service,
                    Opening.DraftVersion > 0 ? Opening.DraftVersion : null), ct);
                return OrderSaved(created, Opening.Performed ? "Atendimento realizado registrado." : "Ordem de serviço criada.");
            }
            var planning = MaySetSecurityDetails ? Planning.ToInput() : null;
            var items = ReadItems();
            var primary = MayEditPrimaryAsset ? SecurityAssetId : Detail?.Order.SecurityAssetId;
            var additional = ReadAdditionalAssets();
            var workshopOpening = IsWorkshop ? WorkshopOpening.ToInput(MayEditWorkshopLinks, MaySetWorkshopEstimate) : null;
            var appointment = IsWater && WaterAppointmentSubmitted ? ReadWaterAppointment() : null;
            if (id is null)
                return OrderSaved(await work.CreateAsync(new NewWork(title ?? "", Client, Assigned, deadline, EquipmentId, WorkerId,
                    GroupId, SupplyId, ProcedureId, SecurityKind, primary, planning, items, additional, SecurityInitialStatus, WorkshopOpening: workshopOpening, WaterAppointment: appointment), ct), "Operação criada.");
            await work.EditAsync(id.Value, new EditWork(title ?? "", Client, Assigned, deadline, version, SecurityKind,
                MaySetSecurityDetails ? primary : null, ReplaceSecurityDetails: MaySetSecurityDetails, SecurityPlanning: planning, SecurityItems: items,
                SecurityAdditionalAssets: additional, ClimateFields: ShowClimateFields ? Opening.Fields : null, WorkshopOpening: workshopOpening,
                WaterAppointment: appointment), ct);
            return OrderSaved(id.Value, "Alterações salvas.");
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
    }

    private WaterAppointmentInput ReadWaterAppointment()
    {
        if (string.IsNullOrEmpty(WaterDay) && string.IsNullOrEmpty(WaterTime)) return new(null, null);
        if (!DateOnly.TryParseExact(WaterDay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ||
            !TimeOnly.TryParseExact(WaterTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            throw new InvalidData("Informe uma data e um horário válidos para o agendamento.");
        return new(day, time);
    }

    private string SecurityOrderLink(Guid id) => SecurityOrderLinks.Address(Request, $"/{id:D}", archived: Archived);

    private IActionResult OrderSaved(Guid id, string message)
    {
        if (IsWater)
        {
            TempData["RegistroSalvo"] = message;
            return LocalRedirect(WaterAgendaLinks.Address(Request, $"/{id:D}"));
        }
        if (!ShowSecurityItems && !IsClimate && !IsWorkshop) return Saved("/Orders", id, message);
        TempData["RegistroSalvo"] = message;
        return LocalRedirect(IsClimate ? ClimateOrderLinks.Address(Request, $"/{id:D}")
            : IsWorkshop ? ExtinguisherOrderLinks.Address(Request, $"/{id:D}") : SecurityOrderLink(id));
    }

    private Guid[]? ReadAdditionalAssets() => AdditionalAssetsSubmitted && MayEditAssets ? AdditionalAssets.ToArray() : null;

    private SecurityOrderContentInput? ReadItems() => ShowSecurityItems && SecurityItemsSubmitted
        ? new(ServiceIds.ToArray(), MayEditCheckItems ? CheckItems.Select(item => new SecurityOrderCheckItem(item.Question ?? "", item.Required)).ToArray() : null)
        : null;

    private void PopulateItems(IEnumerable<Guid>? services, SecurityOrderCheckItem[]? items)
    {
        ServiceIds = services?.ToList() ?? [];
        CheckItems = items?.Select(item => new SecurityOrderCheckEditor { Question = item.Question, Required = item.Required }).ToList() ?? [];
    }

    private async Task LoadWorkshopOptionsAsync(CancellationToken ct)
    {
        if (!MayEditWorkshopLinks || Client == Guid.Empty) return;
        if (MaySelectClient && !Clients.Any(item => item.LocalId == Client)) return;
        try { WorkshopOptions = await work.ExtinguisherOrderOptionsAsync(Client, ct); }
        catch (MissingRecord) when (!MaySelectClient) { }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct, bool submitting = false)
    {
        if (IsClimate) ClimatePermissions.RequireOrder(access.Unit, id.HasValue ? ClimatePermissions.OrdersEdit : ClimatePermissions.OrdersCreate);
        else access.Require(Permission.Operations);
        if (submitting) RequireFormContext(access, FormCompany, FormBranch);
        if (id.HasValue)
        {
            Detail = await work.GetAsync(id.Value, false, ct);
            Occurrence = await work.OccurrenceForOrderAsync(id.Value, ct);
            Equipment = Detail.ClimateEquipment;
            Exposure = Detail.SstExposure;
        }
        else if (EquipmentId is Guid asset) Equipment = await climate.SnapshotAsync(asset, ct);
        else if (WorkerId is Guid worker && GroupId is Guid group) Exposure = await sst.SnapshotAsync(worker, group, ct);
        else if (SupplyId is Guid contract) Supply = await work.WaterSupplyChoiceAsync(contract, ct);
        if (MaySelectClient) Clients = await company.OperationClientsAsync(ct);
        if (MayAssign) Team = await team.AssigneesAsync(ct);
        if (MayChooseProcedure) Procedures = await procedures.ChoicesAsync(null, ct);
        if (IsClimate && Detail is null) ClimateOptions = await climateIntake.OptionsAsync(ct);
        if (MayEditOpeningItems)
        {
            OpeningItemChoices = await climateIntake.ItemChoicesAsync(ct);
            var saved = Detail?.ClimateOpening?.Items ?? [];
            var listed = OpeningItemChoices.Select(item => item.Id).ToHashSet();
            OpeningItemChoices = [.. OpeningItemChoices, .. saved.Where(item => item.Reference.HasValue
                && listed.Add(item.Reference.Value)).Select(item => new ClimateOpeningItemChoice(
                    item.Reference!.Value, item.Kind, item.Code ?? "", item.Description, item.Unit ?? "", null))];
        }
        if (ShowSecurityItems)
        {
            if (Detail is null) (MayEditAssets, AllowsServicesWithoutEquipment) = await work.ReadNewSecurityOrderEquipmentAsync(ct);
            else if (Detail.SecurityEquipment is { } equipment)
                (MayEditAssets, AllowsServicesWithoutEquipment) = (equipment.CanEdit, equipment.AllowsServicesWithoutEquipment);
            if (MayEditAssets)
                SecurityEquipment = await securityReports.EquipmentOptionsAsync(Detail?.Order.SecurityAssetId, ct,
                    Detail?.SecurityEquipment?.Additional.Select(item => item.Id).ToArray());
            ServiceOptions = await serviceCatalog.ChoicesAsync(Detail?.SecurityItems?.Services.Select(item => item.Id).ToArray() ?? [], ct);
        }
        if (MayScheduleSecurity)
        {
            SecuritySites = await securityOperations.SiteOptionsAsync(ct);
            SecuritySystems = await securityOperations.SystemOptionsAsync(ct);
            SecurityTemplates = await checklists.OptionsAsync(ct);
            if (Detail?.SecurityAppointment is { Cancelled: null, ChecklistId: Guid template } &&
                !SecurityTemplates.Any(item => item.Id == template))
                SecurityTemplates = [.. SecurityTemplates, (await checklists.GetAsync(template, null, ct)).Template];
        }
    }
}

public sealed record ExtinguisherOpeningForm
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");

    public string? Description { get; set; }
    public TimeOnly? PromisedAt { get; set; }
    public Guid? AddressId { get; set; }
    public Guid? ContactId { get; set; }
    public string? Estimate { get; set; }

    public static ExtinguisherOpeningForm From(ExtinguisherOrderSummary value) => new()
    {
        Description = value.Description, PromisedAt = value.PromisedAt, AddressId = value.AddressId,
        ContactId = value.ContactId, Estimate = value.EstimatedAmount?.ToString("0.00", Culture)
    };

    public ExtinguisherOrderInput ToInput(bool updateLinks, bool updateEstimate)
    {
        decimal? estimate = null;
        if (!string.IsNullOrWhiteSpace(Estimate))
        {
            if (!decimal.TryParse(Estimate.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var amount))
                throw new Tonni.Application.InvalidData("Informe o valor previsto, por exemplo 150,00.");
            estimate = amount;
        }
        return new(Description, PromisedAt, AddressId, ContactId, estimate, updateLinks, updateEstimate);
    }
}

public sealed record ClimateOpeningEditorRow(ClimateOpeningItemEditor Item, IReadOnlyList<ClimateOpeningItemChoice> Choices, int? Index)
{
    public string? Field(string property) => Index.HasValue ? $"Opening.Items[{Index.Value}].{property}" : null;
}

public sealed class SecurityOrderCheckEditor
{
    public string? Question { get; set; }
    public bool Required { get; set; }
}

public sealed record SecurityOrderCheckEditorRow(SecurityOrderCheckEditor Item, int? Index)
{
    public string? Name(string field) => Index.HasValue ? $"CheckItems[{Index.Value}].{field}" : null;
}

public sealed record SecurityPlanningForm(DateTime? RequestedAt = null, int? EstimatedMinutes = null, string? InternalNotes = null,
    DateTime? ScheduledStart = null, Guid? Site = null, Guid? System = null, Guid? Checklist = null, bool CancelAppointment = false)
{
    internal SecurityOrderPlanningInput ToInput()
    {
        if (!CancelAppointment && ScheduledStart is null && (Site.HasValue || System.HasValue || Checklist.HasValue))
            throw new Tonni.Application.InvalidData("Informe a data e hora agendadas ou limpe a unidade, o sistema e o checklist.");
        var appointment = !CancelAppointment && ScheduledStart is { } start ? new SecurityOrderAppointmentInput(start, Site ?? Guid.Empty, System, Checklist) : null;
        return new(RequestedAt, EstimatedMinutes, InternalNotes, appointment, CancelAppointment);
    }
}
