using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record NewWork(string Title, Guid ClientUnit, Guid? Assigned, DateOnly Due, Guid? ClimateEquipmentId = null,
    Guid? SstWorkerId = null, Guid? SstGroupId = null, Guid? WaterSupplyContractId = null, Guid? ClimateProcedureId = null,
    string? SecurityKind = null, Guid? SecurityAssetId = null, SecurityOrderPlanningInput? SecurityPlanning = null, SecurityOrderContentInput? SecurityItems = null,
    Guid[]? SecurityAdditionalAssets = null, string? SecurityInitialStatus = null, string? ClimatePriority = null, ExtinguisherOrderInput? WorkshopOpening = null,
    WaterAppointmentInput? WaterAppointment = null);
public sealed record EditWork(string Title, Guid ClientUnit, Guid? Assigned, DateOnly Due, int Version,
    string? SecurityKind = null, Guid? SecurityAssetId = null, bool ReplaceSecurityDetails = false, SecurityOrderPlanningInput? SecurityPlanning = null, SecurityOrderContentInput? SecurityItems = null,
    Guid[]? SecurityAdditionalAssets = null, ClimateOrderFields? ClimateFields = null, ExtinguisherOrderInput? WorkshopOpening = null,
    WaterAppointmentInput? WaterAppointment = null);
public sealed record WorkAction(Guid OperationId, int Version, string Stage, Dictionary<string,string?> Values, string? Evidence = null,
    string? Signature = null, Dictionary<string, StageUpload>? Files = null, FieldReportInput? FieldReport = null, string? PricingQuote = null,
    Guid[]? InstallationTasks = null, SecurityPhotoLocation? PhotoLocation = null);
public sealed record WorkView(WorkOrder Order, string Client, Stage? Next, bool CanAdvance, IReadOnlyList<WorkEvent> History, string DocumentTitle,
    Guid? VisitId = null, ChecklistSpec? Checklist = null, Guid? DocumentRevisionId = null, IReadOnlyList<ApprovalStatus>? Approvals = null,
    string? Executor = null, IReadOnlyDictionary<string, Stage>? StageDefinitions = null, IReadOnlyDictionary<string, Guid>? StageDocumentRevisions = null,
    IReadOnlyList<WorkflowStep>? Workflow = null, ClimateEquipmentSnapshot? ClimateEquipment = null, ClimatePlannedWork? ClimateRoutine = null,
    ClimateVisitSummary? ClimateVisit = null, RecordedVisitSummary? ClimateRecord = null, SstExposureSnapshot? SstExposure = null,
    SstEncounterReference? SstEncounter = null, SstExamReference? SstExam = null, WaterSupplyReference? WaterSupply = null,
    WaterPublicOrderReference? WaterPublicOrder = null, WaterDispatchBinding? WaterDeliveryRoute = null, SecurityQuoteOrderOrigin? SecurityQuote = null,
    ClimateProcedureSpec? ClimateProcedure = null, ClimateQuoteOrigin? ClimateQuote = null, SolarOrderSource? SolarSource = null,
    IReadOnlyList<SolarTaskPlan>? SolarInstallation = null, RentalHandoffContext? RentalHandoff = null, RentalCustodyView? RentalCustody = null,
    ClimateWarrantyContext? ClimateWarranty = null, ClimateQrOrderSource? ClimateQrRequest = null,
    WaterFailedAttempt? LastWaterFailure = null, string? WaterDispatchBlock = null,
    IReadOnlyList<RentalLocationChoice>? RentalLocations = null, SecurityOrderAppointment? SecurityAppointment = null, SecurityOrderContent? SecurityItems = null,
    SecurityOrderEquipmentSelection? SecurityEquipment = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    int ClimatePartsWaiting = 0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    ClimateOrderDescription? ClimateOpening = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    ClimateOrderTiming? ClimateTiming = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    ExtinguisherOrderSummary? WorkshopOpening = null);
public sealed record WorkSummary(Guid Id, string Number, string Title, string Client, int Step, int Total, int Version, DateTimeOffset? Closed);
public sealed record FlowRule(string? Title, string[] Required, bool Approval, ApprovalRule[]? Reviews = null, StageTransition? Transition = null,
    WorkflowField[]? Fields = null, Guid? StageDocumentRevisionId = null, CustomStage? Custom = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    SecurityVisitTiming? VisitTiming = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    bool? AllowTechnicianAssetChanges = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    bool? AllowServicesWithoutEquipment = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string[]? RequiredSecurityAssetFields = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    bool? StampSecurityPhotos = null);
public sealed record ConfigInput(Dictionary<string,FlowRule> Stages, string DocumentTitle, Guid? DocumentRevisionId = null);
public sealed record WorkResult(Guid Order, int Version, int Step, bool Completed, bool Repeated, bool AwaitingApproval = false, bool Held = false,
    string? FieldStatus = null);
public sealed record FieldQueuePage(IReadOnlyList<WorkView> Orders, int? Next);

public sealed partial class WorkService(TonniDb db, Access access, AccessService security, Product product, FileVerification? verifier = null,
    SecurityReportDeliveries? securityReportDeliveries = null, ClimateFeedback? climateFeedback = null,
    ClimateReportDelivery? climateReportDelivery = null)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal IQueryable<WorkOrder> Visible()
    {
        RequireWorkPermission(ClimatePermissions.OrdersRead);
        var query = db.Orders.Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId);
        return access.Unit.Administrator ? query : query.Where(item => item.AssignedId == access.User.Id);
    }

    public Task<IReadOnlyList<WorkSummary>> ListAsync(string? search, int offset, int take, CancellationToken ct, bool archived = false)
        => ListAsync(Visible(), search, offset, take, ct, archived);

    internal async Task<IQueryable<WorkOrder>> PendingStageOrdersAsync(Stage stage, CancellationToken ct)
    {
        RequireStage(stage);
        var open = Visible().Where(order => order.Closed == null && !order.Archived);
        return open.Where(AtStages(await LayoutsAsync(ct), item => item.Key == stage.Key));
    }

    public async Task<IReadOnlyList<WorkSummary>> StageOrdersAsync(Stage stage, bool done, string? search, int offset, int take, CancellationToken ct)
    {
        RequireStage(stage);
        var orders = Visible();
        if (done)
        {
            var completed = db.WorkEvents.Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId
                && item.Stage == stage.Key && !item.Held && (!item.Clinical || access.Unit.Can(Permission.Clinical)));
            orders = orders.Where(order => completed.Any(item => item.OrderId == order.Id));
        }
        else
        {
            var layouts = await LayoutsAsync(ct);
            var open = orders.Where(order => order.Closed == null);
            orders = open.Where(AtStages(layouts, item => item.Key == stage.Key));
            if (product.Slug == "locacao" && stage.Key == RentalInspectionStage)
            {
                var partial = open.Where(AtStages(layouts, item => item.Key == RentalReturnStage))
                    .Where(order => db.RentalReturnedUnits.Any(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
                        && row.OrderId == order.Id && row.InspectionEventId == null));
                orders = orders.Concat(partial);
            }
        }
        return await ListAsync(orders, search, offset, take, ct, false);
    }

    public static bool CanViewStage(AllowedUnit unit, Stage stage) => unit.Can(Permission.Operations)
        && (!stage.Clinical || unit.Can(Permission.Clinical))
        && (!IsFinancial(stage) || unit.Can(Permission.Finance));

    public void RequireStage(Stage stage)
    {
        if (!CanViewStage(access.Unit, stage)) throw new AccessDenied();
    }

    private async Task<IReadOnlyList<WorkSummary>> ListAsync(IQueryable<WorkOrder> orders, string? search,
        int offset, int take, CancellationToken ct, bool archived)
    {
        var query = from item in orders.AsNoTracking()
            join unit in db.ClientUnits on item.ClientUnitId equals unit.Id
            join client in db.Clients on unit.ClientId equals client.Id
            where item.Archived == archived
            select new { item, client.Name };
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            var sequence = RecordCode.Parse(text, RecordCode.OrderPrefix).GetValueOrDefault();
            var legacyPattern = RecordCode.LegacyIdPrefix(text, RecordCode.OrderPrefix) is { } fragment ? fragment + "%" : null;
            var pattern = "%" + text + "%";
            query = query.Where(row => row.item.SequenceNumber == sequence
                || legacyPattern != null && EF.Functions.Like(row.item.Id.ToString().Replace("-", ""), legacyPattern)
                || EF.Functions.Like(row.item.Title, pattern) || EF.Functions.Like(row.Name, pattern));
        }
        var result = await query.OrderByDescending(row => row.item.Created).ThenBy(row => row.item.Id)
            .Skip(Math.Max(0, offset)).Take(Math.Clamp(take, 1, 100)).ToListAsync(ct);
        var layouts = await LayoutsAsync(ct);
        return result.Select(row => new WorkSummary(row.item.Id, row.item.Number, row.item.Title, row.Name,
            row.item.Step, (layouts.GetValueOrDefault(row.item.WorkflowVersion) ?? product.Stages).Length, row.item.Version, row.item.Closed)).ToArray();
    }

    public Task<Guid> CreateAsync(NewWork input, CancellationToken ct) => CreateAsync(input, ct, automaticClimate: false);

    internal async Task<Guid> CreateAsync(NewWork input, CancellationToken ct, bool automaticClimate, bool securityQuoteWithoutEquipment = false,
        bool historicalClimate = false)
    {
        access.Require(Permission.Operations);
        if (automaticClimate && product.Slug != "climatizacao") throw new AccessDenied();
        if (product.Slug == "climatizacao" && !automaticClimate)
        {
            RequireWorkPermission(ClimatePermissions.OrdersCreate);
            if (access.Unit.Administrator && input.Assigned.HasValue)
                RequireWorkPermission(ClimatePermissions.OrdersAssign);
        }
        if ((input.ClimateProcedureId.HasValue || input.ClimatePriority is not null || historicalClimate) && product.Slug != "climatizacao")
            throw new MissingRecord();
        if (input.ClimatePriority is { } priority && !ClimateOrderIntake.Priorities.Contains(priority))
            throw new InvalidData("Selecione uma prioridade válida para a ordem.");
        if (input.WaterSupplyContractId.HasValue)
        {
            RequireWaterSupply();
            if (input.ClimateEquipmentId.HasValue || input.SstWorkerId.HasValue || input.SstGroupId.HasValue)
                throw new InvalidData("Escolha apenas a origem do segmento desta operação.");
        }
        if (input.Due == default) throw new InvalidData("Informe o prazo de atendimento.");
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct, shared: automaticClimate)) throw new MissingRecord();
        if (!await DbScope.ActiveClientAsync(db, access.CompanyId, access.BranchId, input.ClientUnit, ct, shared: automaticClimate))
            throw new InvalidData("Escolha um cliente ativo nesta filial.");
        var assignee = automaticClimate || access.Unit.Administrator ? input.Assigned : access.User.Id;
        ValidateSecurityInitialStatus(input, assignee);
        var procedure = input.ClimateProcedureId is Guid procedureId
            ? await ClimateProcedures.CurrentAsync(db, access.CompanyId, access.BranchId, procedureId, null, ct) : null;
        await ValidateAssignmentAsync(assignee, ct);
        var latest = await CurrentSettingsAsync(ct);
        if (securityQuoteWithoutEquipment && !AllowsServicesWithoutEquipment(ReadRules(latest)))
            throw new InvalidData("Vincule um equipamento ao orçamento antes de gerar a ordem.");
        var work = new WorkOrder { CompanyId = access.CompanyId, BranchId = access.BranchId, ClientUnitId = input.ClientUnit,
            AssignedId = assignee, Title = CompanyService.Text(input.Title, "Assunto", 180), Created = DateTimeOffset.UtcNow,
            Due = DueAt(input.Due),
            UsesPestStock = product.Slug == "dedetizacao",
            RequiresWorkshopQuote = product.Slug == "extintores",
            WorkflowVersion = latest?.Version ?? 1 };
        if (input.WaterAppointment is { } appointment)
            SetWaterAppointment(work, WaterOrderAgenda.ResolveAppointment(product, appointment));
        if (input.SecurityKind is not null || input.SecurityAssetId.HasValue)
            await SetSecurityDetailsAsync(work, input.ClientUnit, input.SecurityKind, input.SecurityAssetId, ct);
        if (input.SecurityPlanning is { } planning) await ApplySecurityPlanningAsync(work, planning, null, ct);
        if (input.SecurityItems is { } items) await ApplySecurityContentAsync(work, items, ct);
        if (input.SecurityAdditionalAssets is not null || work.SecurityAssetId is not null || input.SecurityItems?.Services is { Length: > 0 })
            await UpdateSecurityAdditionalAssetsAsync(work, input.SecurityAdditionalAssets, input.SecurityPlanning?.Appointment?.SiteId, null, null, ct);
        if (input.WaterSupplyContractId is Guid contract && await BindWaterSupplyAsync(work, contract, input.Due, ct) is { } existing)
            return existing;
        if (product.Slug == "climatizacao")
            await SnapshotClimateServiceAsync(work, input.ClimatePriority ?? ClimateServiceDeadlines.DefaultPriority, historicalClimate, ct);
        await SetExtinguisherOpeningAsync(work, input.WorkshopOpening, false, ct);
        db.Orders.Add(work);
        if (procedure is not null)
            db.ClimateOrderProcedures.Add(new() { OrderId = work.Id, CompanyId = work.CompanyId, BranchId = work.BranchId, RevisionId = procedure.Id });
        if (input.ClimateEquipmentId is Guid asset)
        {
            if (product.Slug != "climatizacao") throw new InvalidData("O vínculo de equipamento pertence à Climatização.");
            var snapshot = await ClimateAssets.FindSnapshotAsync(db, work.CompanyId, work.BranchId, asset, ct);
            if (snapshot.ClientUnitId != work.ClientUnitId) throw new InvalidData("O equipamento pertence a outro cliente.");
            db.ClimateOrderEquipment.Add(new ClimateOrderEquipment { OrderId = work.Id, CompanyId = work.CompanyId, BranchId = work.BranchId,
                EquipmentId = asset, Snapshot = JsonSerializer.Serialize(snapshot) });
        }
        if (input.SstWorkerId.HasValue || input.SstGroupId.HasValue)
        {
            if (product.Slug != "sst" || input.SstWorkerId is not Guid worker || input.SstGroupId is not Guid group)
                throw new InvalidData("Informe o trabalhador e o grupo vinculados a Medicina e SST.");
            var snapshot = await SstStructure.FindSnapshotAsync(db, work.CompanyId, work.BranchId, worker, group, ct);
            if (snapshot.ClientUnitId != work.ClientUnitId) throw new InvalidData("O trabalhador pertence a outro empregador.");
            db.SstOrderExposures.Add(new SstOrderExposure { OrderId = work.Id, CompanyId = work.CompanyId, BranchId = work.BranchId,
                EstablishmentId = snapshot.EstablishmentId, WorkerId = worker, GroupId = group, Snapshot = JsonSerializer.Serialize(snapshot) });
        }
        security.Log(work.Id, "ordem.criar");
        if (input.SecurityInitialStatus == SecurityOrderExecution.InProgress)
        {
            work.SecurityExecutionStartedAt = work.Created;
            security.Log(work.Id, "seguranca.ordem_iniciar_execucao");
        }
        await db.SaveChangesAsync(ct);
        return work.Id;
    }

    public async Task EditAsync(Guid id, EditWork input, CancellationToken ct, bool throughTriage = false, bool throughClimateAgenda = false,
        bool throughPestVisits = false, bool throughSolarProject = false)
    {
        if (product.Slug == "climatizacao") RequireWorkPermission(ClimatePermissions.OrdersEdit);
        if (product.Slug is "climatizacao" or "dedetizacao" or "agua-e-gas" or "extintores" or "energia-solar" or "locacao" or "seguranca")
        {
            access.Require(Permission.Operations);
            if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        }
        var order = await Visible().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (order.Version != input.Version) throw new ConcurrentEdit();
        if (order.Archived || order.Closed.HasValue) throw new InvalidData("A edição está disponível para operações abertas e ativas.");
        var clientChanged = input.ClientUnit != order.ClientUnitId;
        if (product.Slug == "climatizacao" && access.Unit.Administrator && input.Assigned != order.AssignedId)
            RequireWorkPermission(ClimatePermissions.OrdersAssign);
        if (await HasPendingApprovalAsync(id, ct)) throw new InvalidData("Decida a aprovação pendente antes de editar a ordem.");
        if ((input.ClientUnit != order.ClientUnitId || access.Unit.Administrator && input.Assigned != order.AssignedId)
            && await ActiveExtinguisherStopAsync(order, false, ct) is { } stop
            && (input.ClientUnit != order.ClientUnitId || stop.Route.Dispatched.HasValue))
            throw new InvalidData("Cancele a parada da rota antes de alterar o cliente ou trocar seu responsável após o despacho.");
        if (input.Due == default) throw new InvalidData("Informe o prazo de atendimento.");
        if (input.ClimateFields is not null || product.Slug == "climatizacao" && input.ClientUnit != order.ClientUnitId)
        {
            if (product.Slug != "climatizacao") throw new MissingRecord();
            var opening = await ClimateOrderIntake.For(db, order).SingleOrDefaultAsync(ct);
            if (opening is not null && input.ClientUnit != order.ClientUnitId)
                throw new InvalidData("O cliente está vinculado ao local da ordem.");
            if (input.ClimateFields is not null)
            {
                if (opening is null) throw new InvalidData("Esta ordem usa os dados de sua origem.");
                if (opening.Category != input.ClimateFields.Category)
                {
                    if (await ClimateVisitRegistration.ForOrderAsync(db, order, ct) is not null
                        || await Events(id).AnyAsync(row => row.Stage == "ordens" && !row.Held, ct))
                        throw new InvalidData("A categoria foi registrada no atendimento realizado.");
                    if (await ClimateAgenda.ForOrderAsync(db, order, ct) is not null)
                        throw new InvalidData("Cancele o agendamento antes de mudar a categoria da ordem.");
                }
                var previousPriority = opening.Priority;
                var equipment = input.ClimateFields.Items is not null ? await db.ClimateOrderEquipment.AsNoTracking()
                    .Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.OrderId == order.Id)
                    .Select(row => (Guid?)row.EquipmentId).SingleOrDefaultAsync(ct) : null;
                var commercial = await ClimateOpeningItems.PrepareAsync(db, access.Unit, opening, order.ClientUnitId, equipment, input.ClimateFields, ct);
                var serviceAddress = opening.ServiceAddress;
                if (input.ClimateFields.ServiceAddress is { } address)
                {
                    var place = await ClimateOrderAddresses.ForClient(db, access.Unit, order.ClientUnitId).AsNoTracking()
                        .SingleOrDefaultAsync(row => row.Id == opening.PlaceId, ct) ?? throw new MissingRecord();
                    serviceAddress = await ClimateOrderAddresses.PrepareAsync(db, access.Unit, order.ClientUnitId, place, address, serviceAddress, ct);
                }
                ClimateOrderIntake.SetFields(opening, input.ClimateFields);
                opening.CommercialDetails = commercial;
                opening.ServiceAddress = serviceAddress;
                if (previousPriority != opening.Priority) ClimateServiceDeadlines.SetPriority(order, opening.Priority);
            }
        }
        if (!throughSolarProject && product.Slug == "energia-solar"
            && (DueAt(input.Due) != order.Due || access.Unit.Administrator && input.Assigned != order.AssignedId)
            && await SolarProjectRows(order).AnyAsync(row => row.RegisteredEventId == null, ct))
            throw new InvalidData("Altere o prazo e o responsável técnico pela ficha do projeto fotovoltaico.");
        if (product.Slug == "energia-solar" && access.Unit.Administrator && input.Assigned != order.AssignedId
            && await SolarInstallationRows(order).AnyAsync(task => task.Completed == null && task.Cancelled == null, ct))
            throw new InvalidData("Cancele ou conclua as tarefas agendadas antes de trocar o responsável da ordem.");
        if (product.Slug == "agua-e-gas" && (input.ClientUnit != order.ClientUnitId || DueAt(input.Due) != order.Due)
            && await WaterOrderLinks.AnyAsync(row => row.OrderId == order.Id, ct))
            throw new InvalidData("O cliente e a data da entrega foram definidos no pedido vinculado ao contrato.");
        if (product.Slug == "agua-e-gas" && input.ClientUnit != order.ClientUnitId && await WaterPublicSourceAsync(order, ct) is not null)
            throw new InvalidData("O cliente foi definido no recebimento do pedido pelo link.");
        if (product.Slug == "dedetizacao" && (input.ClientUnit != order.ClientUnitId || access.Unit.Administrator && input.Assigned != order.AssignedId)
            && await PestEquipmentService.HasOutstandingAsync(db, order.CompanyId, order.BranchId, order.Id, ct))
            throw new InvalidData("Devolva os equipamentos e EPIs antes de trocar o cliente ou o técnico da ordem.");
        if (!throughPestVisits && product.Slug == "dedetizacao" && (DueAt(input.Due) != order.Due
            || (access.Unit.Administrator && input.Assigned != order.AssignedId))
            && await PestVisits.StageScheduleAsync(db, order, "visitas", ct) is { Completed: null })
            throw new InvalidData("Altere o horário e o técnico na agenda de visitas.");
        var securityVisit = product.Slug == "seguranca" ? await SecurityVisitsFor(id).SingleOrDefaultAsync(ct) : null;
        if (securityVisit is { DirectOrder: true } && input.ClientUnit != order.ClientUnitId)
            throw new InvalidData("O cliente desta ordem está vinculado ao histórico de agendamento.");
        var changesSecurityDetails = input.ReplaceSecurityDetails || input.SecurityKind is not null || input.SecurityAssetId.HasValue;
        var securityOrigin = product.Slug == "seguranca" ? await SecurityOrderOccurrences(id)
            .Select(row => new { row.SiteId, row.AssetId }).SingleOrDefaultAsync(ct) : null;
        if (!throughTriage && (input.ClientUnit != order.ClientUnitId || DueAt(input.Due) != order.Due
            || access.Unit.Administrator && input.Assigned != order.AssignedId))
        {
            if (securityOrigin is not null)
                throw new InvalidData("O cliente, o responsável e o prazo estão vinculados à ocorrência. Ajuste o atendimento pela triagem.");
            if (securityVisit is { DirectOrder: false })
                throw new InvalidData("O cliente, o responsável e o prazo desta ordem foram definidos na agenda.");
        }
        if (input.SecurityPlanning is not null && securityOrigin is not null)
            throw new InvalidData("A ocorrência de origem define o planejamento desta ordem.");
        var originalSecurityDetails = (order.ClientUnitId, order.AssignedId, order.SecurityKind, order.SecurityAssetId);
        if (product.Slug == "seguranca" && input.ClientUnit != order.ClientUnitId && await db.SecurityQuotes.AnyAsync(quote =>
            quote.CompanyId == order.CompanyId && quote.BranchId == order.BranchId && quote.OrderId == order.Id, ct))
            throw new InvalidData("O cliente foi definido no orçamento técnico de origem.");
        if (changesSecurityDetails)
        {
            if (product.Slug != "seguranca") throw new InvalidData("O tipo e o equipamento deste atendimento pertencem à Segurança Eletrônica.");
            if (securityOrigin is not null || securityVisit is { DirectOrder: false })
                throw new InvalidData("A ocorrência ou a visita de origem define o tipo e o equipamento deste atendimento.");
            await SetSecurityDetailsAsync(order, input.ClientUnit,
                input.ReplaceSecurityDetails ? input.SecurityKind : input.SecurityKind ?? order.SecurityKind,
                input.ReplaceSecurityDetails ? input.SecurityAssetId : input.SecurityAssetId ?? order.SecurityAssetId, ct);
        }
        else if (input.ClientUnit != order.ClientUnitId && order.SecurityAssetId.HasValue)
            await SetSecurityDetailsAsync(order, input.ClientUnit, order.SecurityKind, order.SecurityAssetId, ct);
        if (!throughClimateAgenda && product.Slug == "climatizacao"
            && (input.ClientUnit != order.ClientUnitId || DueAt(input.Due) != order.Due || (access.Unit.Administrator && input.Assigned != order.AssignedId)))
        {
            await RequireClimateOrderOutsideAgendaAsync(order, ct);
            if (input.ClientUnit != order.ClientUnitId && (await ClimateServiceVisits.IsLinkedAsync(db, order, true, ct)
                || await db.ClimateVisits.AnyAsync(row => row.CompanyId == order.CompanyId
                    && row.BranchId == order.BranchId && row.OrderId == id, ct)))
                throw new InvalidData("O cliente da ordem está no histórico de visitas.");
        }
        if (input.ClientUnit != order.ClientUnitId)
        {
            if (product.Slug == "locacao" && await RentalQuotes.ForOrder(db, order).AnyAsync(ct))
                throw new InvalidData("O cliente é definido pelo orçamento de locação vinculado.");
            if (product.Slug == "locacao" && await RentalBookings.ResolveOrder(db, order).AnyAsync(ct))
                throw new InvalidData("O cliente é definido pela reserva de locação vinculada.");
            if (product.Slug == "energia-solar" && await SolarIntakes(order).AnyAsync(ct))
                throw new InvalidData("O cliente da operação foi definido pela unidade consumidora de origem.");
            if (order.Step > 0) throw new InvalidData("A troca de cliente está disponível antes do registro da primeira etapa.");
            if (product.Slug == "climatizacao" && await db.ClimateOrderEquipment.AnyAsync(row => row.OrderId == id, ct))
                throw new InvalidData("O cliente é definido pelo equipamento vinculado.");
            if (product.Slug == "climatizacao" && (await ClimateCommercial.ForOrderAsync(db, order, false, ct) is not null
                || await db.ClimateOpportunities.AnyAsync(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.SourceOrderId == id, ct)))
                throw new InvalidData("O cliente está vinculado ao histórico comercial desta ordem.");
            if (product.Slug == "sst" && await db.SstOrderExposures.AnyAsync(row => row.CompanyId == order.CompanyId
                && row.BranchId == order.BranchId && row.OrderId == id, ct))
                throw new InvalidData("O empregador é definido pelo trabalhador vinculado.");
            if (product.Slug == "dedetizacao" && await db.PestInspections.AnyAsync(row => row.CompanyId == order.CompanyId
                && row.BranchId == order.BranchId && row.OrderId == id, ct))
                throw new InvalidData("O cliente já está vinculado ao histórico de manejo desta ordem.");
            if (product.Slug == "dedetizacao" && await PestCommercial.ForOrderAsync(db, order, ct) is not null)
                throw new InvalidData("O cliente é definido pelo orçamento vinculado à ordem.");
            if (product.Slug == "dedetizacao" && await PestVisits.HasOrderVisitAsync(db, order, false, ct))
                throw new InvalidData("O cliente está vinculado ao histórico da agenda.");
            if (product.Slug == "locacao" && (await db.RentalClientDocuments.AnyAsync(row => row.CompanyId == order.CompanyId
                    && row.BranchId == order.BranchId && row.OrderId == id, ct) || await db.RentalReminders.AnyAsync(row => row.CompanyId == order.CompanyId
                    && row.BranchId == order.BranchId && row.OrderId == id, ct)))
                throw new InvalidData("O cliente já está vinculado aos documentos ou lembretes da locação.");
            if (product.Slug == "extintores")
            {
                if (!await DbScope.LockActiveBranchAsync(db, order.CompanyId, order.BranchId, ct)) throw new MissingRecord();
                if (await DbScope.ExtinguisherOrderHasScheduleAsync(db, order.CompanyId, order.BranchId, order.Id, ct))
                    throw new InvalidData("O cliente está vinculado ao compromisso da agenda de oficina.");
            }
            if (!await DbScope.ActiveClientAsync(db, access.CompanyId, access.BranchId, input.ClientUnit, ct))
                throw new InvalidData("Escolha um cliente ativo nesta filial.");
            order.ClientUnitId = input.ClientUnit;
        }
        if (access.Unit.Administrator && input.Assigned != order.AssignedId)
        {
            if (await ActiveWaterDispatchAsync(order, ct) is { Status: WaterDeliveryRouting.Dispatched or WaterDeliveryRouting.Completed })
                throw new InvalidData("O responsável pela entrega está vinculado à rota despachada.");
            if (product.Slug == "locacao" && await RentalDeliveries.PlannedForOrder(db, order).AnyAsync(ct))
                throw new InvalidData("Altere o responsável pela agenda de entregas.");
            await ValidateAssignmentAsync(input.Assigned, ct);
            order.AssignedId = input.Assigned;
        }
        if (input.WaterAppointment is { } appointment)
        {
            var scheduled = WaterOrderAgenda.ResolveAppointment(product, appointment);
            if (scheduled != order.WaterScheduledAt)
            {
                if (await ActiveWaterDispatchAsync(order, ct) is { Status: WaterDeliveryRouting.Dispatched or WaterDeliveryRouting.Completed })
                    throw new InvalidData("O agendamento está vinculado à rota despachada.");
                SetWaterAppointment(order, scheduled);
            }
        }
        order.Title = CompanyService.Text(input.Title, "Assunto", 180);
        order.Due = DueAt(input.Due);
        if (securityVisit is { DirectOrder: true, Cancelled: null } && input.SecurityPlanning is not { Appointment: not null }
            && input.SecurityPlanning is not { CancelAppointment: true }
            && (originalSecurityDetails != (order.ClientUnitId, order.AssignedId, order.SecurityKind, order.SecurityAssetId) || securityVisit.Ends > order.Due))
            throw new InvalidData("Confira os dados do agendamento no mesmo formulário antes de salvar a ordem.");
        if (input.SecurityPlanning is { } planning) await ApplySecurityPlanningAsync(order, planning, securityVisit, ct);
        if (input.SecurityItems is { } items) await ApplySecurityContentAsync(order, items, ct);
        if (product.Slug == "seguranca" || input.SecurityAdditionalAssets is not null)
        {
            var site = securityVisit is { Cancelled: null } ? securityVisit.SiteId
                : input.SecurityPlanning?.Appointment?.SiteId ?? securityOrigin?.SiteId;
            await UpdateSecurityAdditionalAssetsAsync(order, input.SecurityAdditionalAssets, site, originalSecurityDetails.SecurityAssetId,
                (securityVisit is { Cancelled: null } ? securityVisit.AssetId : null) ?? securityOrigin?.AssetId, ct);
        }
        await SetExtinguisherOpeningAsync(order, input.WorkshopOpening, clientChanged, ct);
        order.Version++;
        security.Log(id, "ordem.editar");
        await db.SaveChangesAsync(ct);
    }

    private void SetWaterAppointment(WorkOrder order, DateTimeOffset? scheduled)
    {
        if (order.WaterScheduledAt == scheduled) return;
        order.WaterScheduledAt = scheduled;
        security.Log(order.Id, scheduled.HasValue ? "agua.ordem_agendar" : "agua.ordem_cancelar_agendamento");
    }

    private async Task SetSecurityDetailsAsync(WorkOrder order, Guid client, string? kind, Guid? asset, CancellationToken ct)
    {
        if (product.Slug != "seguranca") throw new InvalidData("O tipo e o equipamento deste atendimento pertencem à Segurança Eletrônica.");
        if (kind is not null && !SecurityOrderReports.Kinds.Contains(kind)) throw new InvalidData("Selecione um tipo de ordem válido.");
        if (asset is Guid id && (id != order.SecurityAssetId || client != order.ClientUnitId)
            && !await SecurityOrderReports.AvailableEquipment(db, order.CompanyId, order.BranchId, client: client, assetId: id).AnyAsync(ct))
            throw new InvalidData("Selecione um equipamento ativo do cliente nesta filial.");
        order.SecurityKind = kind;
        order.SecurityAssetId = asset;
    }

    public async Task SetArchivedAsync(Guid id, bool archived, int version, CancellationToken ct)
    {
        access.RequireAdmin();
        if (product.Slug == "climatizacao") RequireWorkPermission(ClimatePermissions.OrdersArchive);
        if (product.Slug is "climatizacao" or "sst" or "dedetizacao" or "extintores" or "energia-solar" or "locacao" or "seguranca" or "agua-e-gas"
            && !await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct))
            throw new MissingRecord();
        var order = await Visible().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (order.Version != version) throw new ConcurrentEdit();
        if (order.Archived == archived) return;
        if (archived && product.Slug == "locacao" && order.Closed is null && await RentalBookings.ResolveOrder(db, order).AnyAsync(ct))
            throw new InvalidData("Encerre a locação pela reserva vinculada antes de arquivar a operação.");
        if (archived && await HasPendingApprovalAsync(id, ct)) throw new InvalidData("Decida a aprovação pendente antes de arquivar a ordem.");
        if (archived && await ActiveExtinguisherStopAsync(order, false, ct) is not null)
            throw new InvalidData("Cancele a programação da parada antes de arquivar a ordem.");
        if (archived && order.Closed is null && (order.Step > 0 || order.SecurityExecutionStartedAt.HasValue))
            throw new InvalidData("Conclua as etapas da operação antes de arquivá-la.");
        if (archived && order.Closed is null && product.Slug == "seguranca" &&
            await SecurityVisitsFor(id).AnyAsync(row => row.DirectOrder && row.Cancelled == null, ct))
            throw new InvalidData("Cancele o agendamento da ordem antes de arquivá-la.");
        if (archived && order.Closed is null && product.Slug == "climatizacao" && await ClimateAgenda.ForOrderAsync(db, order, ct) is not null)
            throw new InvalidData("Cancele a visita agendada antes de arquivar a ordem.");
        if (archived && product.Slug == "dedetizacao" && await PestVisits.HasOrderVisitAsync(db, order, true, ct))
            throw new InvalidData("Conclua ou cancele as visitas agendadas antes de arquivar a ordem.");
        if (archived && product.Slug == "dedetizacao" && await PestEquipmentService.HasOutstandingAsync(db, order.CompanyId, order.BranchId, order.Id, ct))
            throw new InvalidData("Devolva os equipamentos e EPIs antes de arquivar a ordem.");
        if (archived && product.Slug == "extintores" && await WorkshopReceipts(order).AnyAsync(row => row.ReleasedOn == null, ct))
            throw new InvalidData("Registre a entrega dos extintores antes de arquivar a ordem.");
        if (!archived && !await DbScope.LockActiveBranchAsync(db, order.CompanyId, order.BranchId, ct)) throw new MissingRecord();
        if (!archived && product.Slug == "locacao" && await RentalBookings.ResolveOrder(db, order).AnyAsync(row => row.Cancelled != null, ct))
            throw new InvalidData("A locação foi encerrada pelo cancelamento da reserva.");
        if (!archived && product.Slug == "climatizacao" && order.Closed is null &&
            await ClimateAssets.OrderEquipmentAsync(db, order.CompanyId, order.BranchId, id, ct) is { } equipment)
            await ClimateAssets.FindSnapshotAsync(db, order.CompanyId, order.BranchId, equipment.EquipmentId, ct);
        if (!archived && product.Slug == "sst" && order.Closed is null && await SstStructure.ForOrderAsync(db, order, ct) is { } exposure)
            await SstStructure.FindSnapshotAsync(db, order.CompanyId, order.BranchId, exposure.WorkerId, exposure.GroupId, ct);
        order.Archived = archived;
        order.Version++;
        if (archived && product.Slug == "climatizacao")
            await ClimatePortal.RevokeWarrantyLinksAsync(db, access, security, id, ct);
        security.Log(id, archived ? "ordem.arquivar" : "ordem.restaurar");
        await db.SaveChangesAsync(ct);
    }

    internal async Task ValidateAssignmentAsync(Guid? assigned, CancellationToken ct)
    {
        if (assigned is Guid id && !await AllowsAssignmentAsync(id, ct))
            throw new InvalidData("Escolha um responsável habilitado para esta filial.");
    }

    private async Task<bool> AllowsAssignmentAsync(Guid id, CancellationToken ct)
    {
        var grants = await (from member in db.Memberships
            join account in db.Accounts on member.AccountId equals account.Id
            where member.CompanyId == access.CompanyId && member.BranchId == access.BranchId && member.AccountId == id
                && member.Active && account.Active select member.Permissions).SingleOrDefaultAsync(ct);
        return grants?.Contains(Permission.Operations) == true;
    }

    internal async Task<bool> MayScheduleStageAsync(WorkOrder order, string stage, CancellationToken ct)
    {
        if (order.Archived || order.Closed.HasValue) return false;
        var settings = await SettingsAsync(order.WorkflowVersion, ct);
        var layout = WorkflowStages.Layout(product, ReadRules(settings));
        return Array.FindIndex(layout, candidate => candidate.Key == stage) >= order.Step;
    }

    internal async Task<bool> CurrentStageIsAsync(WorkOrder order, string key, CancellationToken ct)
    {
        var settings = await SettingsAsync(order.WorkflowVersion, ct);
        return WorkflowStages.Layout(product, ReadRules(settings)).ElementAtOrDefault(order.Step)?.Key == key;
    }

    // O prazo é uma data civil armazenada com deslocamento fixo. Visitas e eventos usam seus horários reais.
    private static readonly TimeSpan DueOffset = TimeSpan.FromHours(-3);
    internal static DateTimeOffset StartOfDueDay(DateOnly day) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), DueOffset).ToUniversalTime();

    internal static DateTimeOffset DueAt(DateOnly due) =>
        new DateTimeOffset(due.ToDateTime(new TimeOnly(23, 59)), DueOffset).ToUniversalTime();
    public static DateOnly DueDay(DateTimeOffset timestamp) => DateOnly.FromDateTime(timestamp.ToOffset(DueOffset).DateTime);

    public async Task<WorkView> GetAsync(Guid id, bool audit, CancellationToken ct)
    {
        var order = await Visible().AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var client = await (from unit in db.ClientUnits join item in db.Clients on unit.ClientId equals item.Id
            where unit.Id == order.ClientUnitId select item.Name).SingleAsync(ct);
        var config = await SettingsAsync(order.WorkflowVersion, ct);
        var (visit, checklist, appointment) = await VisitDetailsAsync(order, ct);
        var quote = product.Slug == "seguranca" ? await SecurityQuotes.ForOrderAsync(db, order, ct) : null;
        var securityItems = product.Slug == "seguranca" ? SecurityOrderContent.Read(order) : null;
        var climateProcedure = product.Slug == "climatizacao" ? await ClimateProcedures.ForOrderAsync(db, order, ct) : null;
        var climateRecordedEvidence = product.Slug == "climatizacao" &&
            (order.ClimateRequireAttendancePhoto || order.ClimateRequireCustomerSignature || climateProcedure?.RequirePhoto == true)
            ? await ClimateRecordedEvidenceAsync(order, ct) : default;
        var rules = ReadRules(config);
        var layout = WorkflowStages.Layout(product, rules);
        List<WorkshopItem> workshopItems = product.Slug == "extintores"
            ? await ApprovedWorkshopServicesAsync(order, await WorkshopItemListAsync(order, ct), ct) : [];
        var history = await Events(order.Id, layout: layout).AsNoTracking().OrderBy(item => item.ResultVersion).ToListAsync(ct);
        var securityEquipment = product.Slug == "seguranca" ? await GetSecurityEquipmentAsync(order, visit, quote, rules,
            (access.Unit.Administrator || TechnicianCanChangeEquipment(rules)) && !order.Archived && order.Closed is null
                && !history.Any(item => item.Stage == "checklists" && !item.Held), ct) : null;
        var climate = product.Slug == "climatizacao" ? await ClimateAssets.OrderEquipmentAsync(db, order.CompanyId, order.BranchId, order.Id, ct) : null;
        Stage Describe(Stage item)
        {
            var stage = WithChecklist(EffectiveStage(item, rules), checklist)!;
            if (product.Slug == "seguranca" && stage.FieldWork && SecurityPhotoLocationEnabled(rules))
                stage = stage with { PhotoLocationEnabled = true };
            stage = DescribeSecurityEquipmentStage(stage, securityEquipment?.ServiceWithoutEquipment == true);
            if (securityItems is not null) stage = securityItems.Apply(stage);
            if (climateProcedure is not null) stage = climateProcedure.Apply(stage);
            if (product.Slug == "climatizacao" && stage.Key == "ordens")
            {
                stage = ClimateEvidenceStage(stage, order, climateRecordedEvidence);
                if (!ClimatePermissions.CanConsumeStock(access.Unit))
                    stage = stage with { Fields = stage.Fields.Where(field => field.Key != ClimateInventory.UsageField).ToArray() };
            }
            stage = DescribeClimateEquipmentStage(stage, climate);
            return PestInventory.DescribeApplication(WithWorkshopSeals(WithWorkshopService(WithWorkshopInspection(
                stage, workshopItems), workshopItems), workshopItems), order);
        }
        var stage = order.Step < layout.Length ? layout[order.Step] : null;
        var next = order.Archived || stage is null ? null : CanViewStage(access.Unit, stage)
            ? Describe(stage)
            : stage with { Fields = [], Title = WorkflowStages.IsCustom(stage.Key) ? "Etapa restrita" : stage.Title };
        foreach (var entry in history) entry.Evidence = HideStageFiles(entry.Evidence) ?? "{}";
        if (!access.Unit.Can(Permission.Finance)) order.Amount = 0;
        if (audit && product.Slug == "sst")
        {
            security.Log(order.Id, "sst.consultar", access.Unit.Can(Permission.Clinical) ? "permitido" : "restrito");
            await db.SaveChangesAsync(ct);
        }
        var approvals = await ReadApprovalsAsync(order, layout, ct);
        if (audit && product.Slug == "seguranca"
            && (history.Any(row => HasSecurityPhotoStamp(row.Evidence)) || approvals.Any(row => HasSecurityPhotoStamp(row.Evidence))))
        {
            security.Log(order.Id, "seguranca.evidencia_localizacao_consultar");
            await db.SaveChangesAsync(ct);
        }
        var authorized = layout.Where(stage => CanViewStage(access.Unit, stage)).ToDictionary(stage => stage.Key, Describe);
        var climateQr = product.Slug == "climatizacao" ? await ClimateQrRequests.ForOrderAsync(db, order, ct) : null;
        if (audit && climateQr is not null)
        {
            security.Log(order.Id, "clima.atendimento_qr_consultar_ordem");
            await db.SaveChangesAsync(ct);
        }
        var routine = product.Slug == "climatizacao" ? await ClimatePlans.ForOrderAsync(db, order, ct) : null;
        var climateVisit = product.Slug == "climatizacao" ? await ClimateAgenda.ForOrderAsync(db, order, ct) : null;
        var climateRecord = product.Slug == "climatizacao" ? await ClimateVisitRegistration.ForOrderAsync(db, order, ct) : null;
        var climateWarranty = product.Slug == "climatizacao" ? await new ClimateAftercare(db, access, security, product).ForOrderAsync(order,
            climate?.EquipmentId, climateRecord?.Performed ?? climateVisit?.Starts ?? order.Created, ct) : null;
        var exposure = product.Slug == "sst" ? await SstStructure.ForOrderAsync(db, order, ct) : null;
        var encounter = product.Slug == "sst" && access.Unit.Can(Permission.Clinical)
            ? await SstEncounters.ForOrderAsync(db, order.CompanyId, order.BranchId, order.Id, ct) : null;
        var exam = product.Slug == "sst" && access.Unit.Can(Permission.Operations)
            ? await SstExams.ForOrderAsync(db, order.CompanyId, order.BranchId, order.Id, ct) : null;
        var supply = await WaterSupplyForOrderAsync(order, ct);
        var publicRequest = await WaterPublicSourceAsync(order, ct);
        var publicReference = publicRequest is null ? null : new WaterPublicOrderReference(publicRequest.Id, WaterPublicOrders.Code(publicRequest),
            await db.Stock.Where(row => row.Id == publicRequest.ProductId && row.CompanyId == order.CompanyId && row.BranchId == order.BranchId)
                .Select(row => row.Code).SingleAsync(ct), publicRequest.AddressId!.Value, publicRequest.Quantity, publicRequest.Mode, publicRequest.Payment);
        var climateQuote = product.Slug == "climatizacao" ? await ClimateCommercial.ForOrderAsync(db, order,
            access.Unit.Can(Permission.Finance) && !access.Unit.Can(ClimatePermissions.QuotesDenied), ct) : null;
        var custody = product.Slug == "locacao" && (next?.Key is RentalReturnStage or RentalInspectionStage or "receber"
            || history.Any(row => row.Stage == RentalReturnStage)) ? await RentalCustodyAsync(order, history,
                next?.Key is RentalReturnStage or RentalInspectionStage && MayAdvance(order, authorized.GetValueOrDefault(RentalInspectionStage), rules)
                    && !approvals.Any(item => item.Pending), ct) : null;
        var waterDispatch = await ActiveWaterDispatchAsync(order, ct);
        var lastWaterFailure = product.Slug == "agua-e-gas" ? (await ReadWaterFailures([order.Id]).FirstOrDefaultAsync(ct))?.Failure : null;
        var waterBlock = product.Slug == "agua-e-gas" ? WaterDispatchBlock(next?.Key, waterDispatch, lastWaterFailure is not null) : null;
        var climateParts = product.Slug == "climatizacao" ? await ClimateOrderParts.PendingAsync(db, order, ct) : 0;
        var partsBlock = climateParts > 0 && ClimateOrderParts.Blocks(next?.Key, order.Step + 1, layout.Length);
        var stockBlocked = next?.Key == "ordens" && !string.IsNullOrWhiteSpace(climateRecord?.Repair?.StockUsage)
            && !ClimatePermissions.CanConsumeStock(access.Unit);
        var mayAdvance = MayAdvance(order, next, rules) && !approvals.Any(item => item.Pending) && waterBlock is null && !partsBlock && !stockBlocked;
        var rentalHandoff = product.Slug == "locacao" && next?.Key == RentalDeliveries.StageKey ? await RentalHandoffAsync(order, ct) : null;
        var locations = product.Slug == "locacao" && mayAdvance && (next?.Key == RentalReturnStage || rentalHandoff is { Delivery: null })
            ? await RentalLocations.OptionsAsync(db, order, next?.Key == RentalReturnStage, ct) : null;
        return new WorkView(order, client, next, mayAdvance, history,
            config?.DocumentTitle ?? product.CaseName, visit?.Id, checklist, config?.DocumentRevisionId, approvals,
            next is null ? null : rules.GetValueOrDefault(next.Key)?.Transition?.Executor,
            authorized,
            StageDocumentCatalog.For(product).Where(document => StageDocuments.CanView(access.Unit, product, document)
                && rules.GetValueOrDefault(document.Stage)?.StageDocumentRevisionId is not null)
                .ToDictionary(document => document.Stage, document => rules[document.Stage].StageDocumentRevisionId!.Value),
            layout.Select(item => new WorkflowStep(item.Key, authorized.GetValueOrDefault(item.Key)?.Title ?? "Etapa restrita",
                authorized.ContainsKey(item.Key))).ToArray(), climate, routine, climateVisit, climateRecord, exposure, encounter, exam, supply?.Reference,
            publicReference, waterDispatch, quote, climateProcedure, climateQuote, await SolarSourceAsync(order, ct),
            await SolarInstallationPlanAsync(order, layout, ct), rentalHandoff, custody, climateWarranty, climateQr, lastWaterFailure, waterBlock,
            locations, appointment, securityItems, securityEquipment, climateParts,
            product.Slug == "climatizacao" ? await ClimateOrderIntake.DescribeAsync(db, order, ct, access.Unit.Can(Permission.Finance)) : null,
            product.Slug == "climatizacao" ? ClimateOrderTiming.From(order, DateTimeOffset.UtcNow) : null,
            await DescribeExtinguisherOpeningAsync(order.Id, ct));
    }

    private async Task<(SecurityVisit? Visit, ChecklistSpec? Checklist, SecurityOrderAppointment? Appointment)> VisitDetailsAsync(WorkOrder order, CancellationToken ct)
    {
        if (product.Slug != "seguranca") return (null, null, null);
        var result = await (from visit in SecurityVisitsFor(order.Id).AsNoTracking()
                            join revision in db.SecurityChecklistRevisions.AsNoTracking() on visit.ChecklistRevisionId equals revision.Id into snapshots
                            from revision in snapshots.DefaultIfEmpty()
                            select new { Visit = visit, Revision = revision }).SingleOrDefaultAsync(ct);
        if (result is null) return (null, null, null);
        var scheduled = result.Visit;
        var checklist = scheduled.Cancelled is null && result.Revision is { } storedRevision ? ChecklistSpec.Read(storedRevision) : null;
        return (scheduled, checklist, scheduled.DirectOrder
            ? new(scheduled.Id, scheduled.SiteId, scheduled.SystemId, result.Revision?.ChecklistId, scheduled.Starts, scheduled.Ends, scheduled.Cancelled) : null);
    }

    public static Stage? WithChecklist(Stage? stage, ChecklistSpec? checklist) => stage is { Key: "checklists" } && checklist is not null
        ? stage with { Fields = [.. stage.Fields, .. checklist.Fields], PhotoRequired = checklist.RequirePhoto, SignatureRequired = checklist.RequireSignature } : stage;

    public async Task<Guid?> OccurrenceForOrderAsync(Guid id, CancellationToken ct)
    {
        if (product.Slug != "seguranca") return null;
        access.Require(Permission.Operations);
        return await db.SecurityOccurrences.AsNoTracking().Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId
            && (item.OrderId == id || db.SecurityReopenings.Any(history => history.CompanyId == item.CompanyId && history.BranchId == item.BranchId
                && history.OccurrenceId == item.Id && history.OrderId == id))
            && (access.Unit.Administrator || item.AssigneeId == access.User.Id))
            .Select(item => (Guid?)item.Id).SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<WorkView>> FieldQueueAsync(CancellationToken ct) =>
        (await FieldQueuePageAsync(0, ct)).Orders;

    public async Task<FieldQueuePage> FieldQueuePageAsync(int after, CancellationToken ct)
    {
        const int pageSize = 50;
        RequireWorkPermission(ClimatePermissions.OrdersEdit);
        if (after is < 0 or > ushort.MaxValue) throw new InvalidData("Informe uma posição válida para a fila de campo.");
        var fieldSteps = AtStages(await LayoutsAsync(ct), stage => stage.FieldWork && !stage.Clinical && !IsFinancial(stage));
        var candidates = await Visible().AsNoTracking()
            .Where(order => order.AssignedId == access.User.Id && order.Closed == null && !order.Archived && order.SequenceNumber > after)
            .Where(fieldSteps)
            .Where(order => !db.WorkApprovals.Any(approval => approval.CompanyId == order.CompanyId && approval.BranchId == order.BranchId
                && approval.OrderId == order.Id && approval.Approved == null))
            .OrderBy(order => order.SequenceNumber).Take(pageSize + 1)
            .Select(order => new { order.Id, order.SequenceNumber }).ToListAsync(ct);

        var orders = new List<WorkView>();
        foreach (var candidate in candidates.Take(pageSize))
        {
            var view = await GetAsync(candidate.Id, false, ct);
            if (view.Next is { FieldWork: true, Clinical: false } && view.CanAdvance) orders.Add(view);
        }

        // A continuação depende dos candidatos examinados. Uma página pode não ter ordens executáveis.
        return new(orders, candidates.Count > pageSize ? candidates[pageSize - 1].SequenceNumber : null);
    }

    public async Task<WorkResult> AdvanceAsync(Guid id, WorkAction action, bool offline, CancellationToken ct)
    {
        if (product.Slug == "climatizacao") RequireWorkPermission(ClimatePermissions.OrdersEdit);
        if (offline || product.Slug is "agua-e-gas" or "energia-solar" or "locacao" or "climatizacao" or "seguranca" || product.Slug == "extintores" &&
            (ExtinguisherRouting.IsStage(action.Stage) || action.Stage is WorkshopQuotes.Stage or "cobranca")
            || product.Slug == "dedetizacao" && (action.Stage is PestInventory.ApplicationStage or "visitas" or "retornos"))
        {
            access.Require(Permission.Operations);
            if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        }
        if (product.Slug == "sst" && action.Stage == "clinica")
        {
            if (offline) throw new AccessDenied();
            await SstEncounters.LockClinicalWriteAsync(db, access, ct);
        }
        if (product.Slug == "sst" && action.Stage == "exames")
        {
            access.Require(Permission.Operations);
            if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        }
        var order = await Visible().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (offline && order.AssignedId != access.User.Id) throw new AccessDenied();
        if (action.OperationId == Guid.Empty) throw new InvalidData("Identifique a operação.");
        var climateExecution = product.Slug == "climatizacao" && action.Stage == "ordens";
        var fieldReport = ValidateFieldReport(action, offline, climateExecution);
        var solarInstallation = product.Slug == "energia-solar" && action.Stage == SolarEngineering.Installation;
        var solarConnection = product.Slug == "energia-solar" && action.Stage == SolarEngineering.ConnectionStage;
        var solarHandover = product.Slug == "energia-solar" && action.Stage == SolarEngineering.DeliveryStage;
        if (action.InstallationTasks is { Length: > 0 } && (!solarInstallation || fieldReport?.Status != FieldReportInput.Completed))
            throw new InvalidData("Confirme tarefas apenas ao concluir a instalação pelo modo de campo.");
        var rules = ReadRules(await SettingsAsync(order.WorkflowVersion, ct));
        var layout = WorkflowStages.Layout(product, rules);
        var requestedStage = layout.FirstOrDefault(item => item.Key == action.Stage);
        if (requestedStage is not null) RequireStage(requestedStage);
        var stampedPhoto = ValidateSecurityPhotoLocation(action, requestedStage, rules);
        var stampPolicy = product.Slug == "seguranca" && requestedStage?.FieldWork == true && SecurityPhotoLocationEnabled(rules);
        var pestApplication = order.UsesPestStock && action.Stage == PestInventory.ApplicationStage;
        var waterOrder = product.Slug == "agua-e-gas" && action.Stage == "pedidos";
        var waterReceipt = product.Slug == "agua-e-gas" && action.Stage == "receber";
        var rentalHandoff = product.Slug == "locacao" && action.Stage == RentalDeliveries.StageKey;
        var rentalReturn = product.Slug == "locacao" && action.Stage == RentalReturnStage;
        var rentalMovement = rentalHandoff || rentalReturn;
        var securityTiming = product.Slug == "seguranca" && action.Stage == SecurityVisitTiming.Stage
            && rules.GetValueOrDefault(SecurityVisitTiming.Stage)?.VisitTiming is { } timing && timing != SecurityVisitTiming.Off;
        var replay = await Events(id, layout: layout).FirstOrDefaultAsync(item => item.OperationId == action.OperationId && item.ActorId == access.User.Id, ct);
        if (replay is not null)
        {
            var recorded = FieldReportInput.Read(replay.Evidence);
            if (replay.Stage != action.Stage || recorded != fieldReport) throw new ConcurrentEdit("Identificador de operação já usado.");
            RequireMatchingFieldSubmission(replay.Evidence, action, fieldReport);
            if (stampPolicy) CheckPhotoReplay(replay.Evidence, stampedPhoto);
            if (pestApplication && recorded?.IsProgress != true) PestInventory.CheckReplayedApplication(Parse(replay.Values), action.Values);
            if (waterOrder) CheckWaterReplay(Parse(replay.Values), action);
            if (waterReceipt) CheckWaterReceiptReplay(Parse(replay.Values), action);
            if (solarInstallation) CheckSolarInstallationReplay(Parse(replay.Values), action.InstallationTasks);
            if (solarHandover) CheckHandoverReplay(Parse(replay.Values), action.Values);
            if (rentalHandoff && recorded?.IsProgress != true) CheckReplayedRentalHandoff(replay, action);
            if (rentalMovement && recorded?.IsProgress != true) CheckRentalLocationReplay(Parse(replay.Values), action);
            if (securityTiming && recorded?.IsProgress != true) SecurityVisitTiming.CheckReplay(Parse(replay.Values), action.Values);
            return new WorkResult(id, replay.ResultVersion, replay.ResultStep ?? order.Step, replay.ResultCompleted ?? order.Closed.HasValue, true,
                Held: replay.Held, FieldStatus: recorded?.Status);
        }
        var request = await ApprovalRows(id).AsNoTracking().FirstOrDefaultAsync(item => item.OperationId == action.OperationId && item.RequesterId == access.User.Id, ct);
        if (request is not null)
        {
            if ((offline || pestApplication || waterOrder || waterReceipt || solarInstallation || solarConnection || solarHandover || rentalMovement || securityTiming || stampPolicy)
                && request.Stage == action.Stage && request.Approved.HasValue)
            {
                if (!request.Approved.Value) throw new ConcurrentEdit(pestApplication
                    ? "A aplicação foi devolvida. Revise a etapa e envie um novo registro."
                    : waterReceipt ? "O recebimento foi devolvido. Revise os valores e envie um novo registro."
                    : solarInstallation ? "A instalação foi devolvida. Revise as tarefas e envie um novo registro."
                    : solarConnection ? "A etapa de homologação foi devolvida. Confira a decisão e envie um novo registro."
                    : solarHandover ? "A entrega foi devolvida. Revise a ficha e envie um novo registro."
                    : rentalMovement || securityTiming || stampPolicy ? "O registro foi devolvido para revisão. Confira os dados e envie uma nova operação."
                    : waterOrder ? "O pedido foi devolvido. Revise a cotação e envie um novo registro."
                    : "A conclusão foi devolvida. Confira a decisão e envie um novo registro.");
                var applied = await Events(id, layout: layout).AsNoTracking().SingleAsync(item => item.OperationId == request.Id, ct);
                var recorded = FieldReportInput.Read(applied.Evidence);
                if (recorded != fieldReport) throw new ConcurrentEdit("Identificador de operação já usado.");
                RequireMatchingFieldSubmission(applied.Evidence, action, fieldReport);
                if (stampPolicy) CheckPhotoReplay(applied.Evidence, stampedPhoto);
                if (pestApplication) PestInventory.CheckReplayedApplication(Parse(applied.Values), action.Values);
                else if (waterOrder) CheckWaterReplay(Parse(applied.Values), action);
                else if (waterReceipt) CheckWaterReceiptReplay(Parse(applied.Values), action);
                else if (solarInstallation) CheckSolarInstallationReplay(Parse(applied.Values), action.InstallationTasks);
                else if (solarHandover) CheckHandoverReplay(Parse(applied.Values), action.Values);
                else if (rentalMovement)
                {
                    if (rentalHandoff) CheckReplayedRentalHandoff(applied, action);
                    CheckRentalLocationReplay(Parse(applied.Values), action);
                }
                else if (securityTiming) SecurityVisitTiming.CheckReplay(Parse(applied.Values), action.Values);
                return new WorkResult(id, applied.ResultVersion, applied.ResultStep ?? order.Step, applied.ResultCompleted ?? order.Closed.HasValue,
                    true, Held: applied.Held, FieldStatus: recorded?.Status);
            }
            if (request.Stage != action.Stage || FieldReportInput.Read(request.Evidence) != fieldReport) throw new ConcurrentEdit("Identificador de operação já usado.");
            RequireMatchingFieldSubmission(request.Evidence, action, fieldReport);
            if (stampPolicy) CheckPhotoReplay(request.Evidence, stampedPhoto);
            if (pestApplication) PestInventory.CheckReplayedApplication(Parse(request.Values), action.Values);
            if (waterOrder) CheckWaterReplay(Parse(request.Values), action);
            if (waterReceipt) CheckWaterReceiptReplay(Parse(request.Values), action);
            if (solarInstallation) CheckSolarInstallationReplay(Parse(request.Values), action.InstallationTasks);
            if (solarHandover) CheckHandoverReplay(Parse(request.Values), action.Values);
            if (rentalMovement)
            {
                if (rentalHandoff) CheckReplayedRentalHandoff(Parse(request.Values), action);
                CheckRentalLocationReplay(Parse(request.Values), action);
            }
            if (securityTiming) SecurityVisitTiming.CheckReplay(Parse(request.Values), action.Values);
            return new WorkResult(id, request.RequestVersion, request.StageIndex, false, true, true, FieldStatus: fieldReport?.Status);
        }
        if (order.Archived) throw new InvalidData("Restaure a operação antes de registrar etapas.");
        if (order.Version != action.Version) throw new ConcurrentEdit();
        if (order.Step >= layout.Length) throw new ConcurrentEdit("Esta operação já foi concluída.");
        var stage = EffectiveStage(RequestedStage(layout, order.Step, action.Stage), rules);
        stage = await DescribeCurrentSecurityEquipmentStageAsync(stage, order, rules, ct);
        stage = PestInventory.DescribeApplication(stage, order);
        if (stage.Key != action.Stage) throw new ConcurrentEdit();
        if (!MayAdvance(order, stage, rules) || (offline && (!stage.FieldWork || stage.Clinical || IsFinancial(stage)))) throw new AccessDenied();
        if (await HasPendingApprovalAsync(id, ct)) throw new ConcurrentEdit("A etapa aguarda uma decisão de aprovação.");
        await RequireSolarOpportunityAsync(order, ct);
        WaterDispatchBinding? waterDispatch = null;
        if (product.Slug == "agua-e-gas" && stage.Key is "rotas" or "entregas")
        {
            waterDispatch = await ActiveWaterDispatchAsync(order, ct);
            var hasFailure = await FailedWaterStops().AnyAsync(row => row.OrderId == order.Id, ct);
            if (WaterDispatchBlock(stage.Key, waterDispatch, hasFailure) is { } block) throw new InvalidData(block);
        }
        if (fieldReport?.IsProgress == true) return await RegisterFieldProgressAsync(order, stage, action.OperationId, fieldReport, ct);
        if (stage.Key == "checklists" && product.Slug == "seguranca")
            stage = SecurityOrderContent.Read(order).Apply(WithChecklist(stage, (await VisitDetailsAsync(order, ct)).Checklist)!);
        var supplied = new Dictionary<string, string?>(action.Values ?? []);
        await FillSolarSourceAsync(order, stage, supplied, ct);
        await SupplyRentalQuoteAsync(order, stage.Key, supplied, ct);
        if (product.Slug == "locacao") await SupplyRentalBookingAsync(order, stage.Key, supplied, ct);
        if (rentalHandoff) await BindRentalHandoffAsync(order, supplied, ct);
        if (rentalReturn) await BindRentalIntakeAsync(order, supplied, ct);
        var site = rentalMovement ? await ReadRentalLocationAsync(order, supplied, rentalReturn,
            rentalReturn || supplied.GetValueOrDefault("tipo") == RentalDeliveries.StorePickup, ct) : null;
        var connection = solarConnection ? await FillSolarConnectionAsync(order, supplied, ct) : null;
        var handover = solarHandover ? await BindSolarHandoverAsync(order, supplied, ct) : null;
        var workshopQuote = await SupplyWorkshopQuoteAsync(order, stage.Key, supplied, ct);
        if (product.Slug == "agua-e-gas" && stage.Key == "produtos" && supplied.ContainsKey(WaterVessels.TypeLabel))
            throw new InvalidData("O tipo de vasilhame vem do vínculo configurado no produto.");
        if (product.Slug == "agua-e-gas" && stage.Key == "rotas")
        {
            if (waterDispatch is not null)
            {
                if (!string.IsNullOrWhiteSpace(supplied.GetValueOrDefault("parada"))
                    && supplied["parada"] != WaterQuantityInput(waterDispatch.Position))
                    throw new InvalidData("A sequência da parada vem da rota despachada.");
                supplied["parada"] = WaterQuantityInput(waterDispatch.Position);
            }
            var address = waterDispatch?.Address ?? await WaterRouteAddressAsync(order.Id, ct);
            if (address is not null)
            {
                if (!string.IsNullOrWhiteSpace(supplied.GetValueOrDefault("endereco")) && supplied["endereco"] != address)
                    throw new InvalidData("O endereço da rota deve ser o endereço confirmado no pedido.");
                supplied["endereco"] = address;
            }
        }
        if (product.Slug == "dedetizacao" && stage.Key is "visitas" or "retornos")
            await PestVisits.UseScheduleAsync(db, order, stage.Key, supplied, ct);
        if (product.Slug == "dedetizacao" && stage.Key is "oportunidades" or "orcamentos" or "contratos")
            await PestCommercial.UseQuoteAsync(db, order, stage, supplied, ct);
        if (product.Slug == "sst" && stage.Key is "empregadores" or "ghe")
        {
            foreach (var (key, value) in SstStructure.StageFields(stage.Key, await SstStructure.ForOrderAsync(db, order, ct)))
            {
                if (supplied.TryGetValue(key, out var entered) && !string.IsNullOrWhiteSpace(entered) && entered != value)
                    throw new InvalidData("O trabalhador e o grupo vêm dos vínculos preservados na ordem.");
                supplied[key] = value;
            }
        }
        if (product.Slug == "sst" && stage.Key == "inventario-riscos") await SstPrevention.UseOrderRiskAsync(db, order, supplied, ct);
        if (product.Slug == "sst" && stage.Key == "exames"
            && await SstExams.ForOrderAsync(db, order.CompanyId, order.BranchId, order.Id, ct) is { } exam)
        {
            if (exam.Status != SstExams.Performed) throw new InvalidData("Registre a realização do exame vinculado antes de avançar.");
            foreach (var (key, value) in SstExams.StageFields(exam))
            {
                if (supplied.TryGetValue(key, out var entered) && !string.IsNullOrWhiteSpace(entered) && entered != value)
                    throw new InvalidData("O tipo e a data vêm do exame vinculado.");
                supplied[key] = value;
            }
        }
        if (product.Slug == "sst" && stage.Key == "clinica"
            && await SstEncounters.ForOrderAsync(db, order.CompanyId, order.BranchId, order.Id, ct) is { } encounter)
        {
            if (encounter.Status != SstEncounters.Final) throw new InvalidData("Finalize o atendimento vinculado antes de registrar a etapa clínica.");
            foreach (var (key, value) in SstEncounters.StageFields(encounter))
            {
                if (supplied.TryGetValue(key, out var entered) && !string.IsNullOrWhiteSpace(entered) && entered != value)
                    throw new InvalidData("A referência do prontuário e o profissional vêm do atendimento vinculado.");
                supplied[key] = value;
            }
        }
        List<WorkshopItem> workshopItems = [];
        if (product.Slug == "extintores") await PrepareWorkshopAsync(order, stage.Key, supplied, ct);
        if (product.Slug == "climatizacao" && stage.Key is "locais" or "equipamentos" or "contratos" or "pmoc" or "agenda" or "ordens" or "historico")
        {
            if (stage.Key == "ordens") await ClimateServiceVisits.RequireArrivalAsync(db, order, ct);
            var procedure = stage.Key is "pmoc" or "ordens" ? await ClimateProcedures.ForOrderAsync(db, order, ct) : null;
            if (procedure is not null) stage = procedure.Apply(stage);
            var equipment = stage.Key is "locais" or "equipamentos"
                ? await ClimateAssets.OrderEquipmentAsync(db, order.CompanyId, order.BranchId, order.Id, ct) : null;
            stage = DescribeClimateEquipmentStage(stage, equipment);
            var routine = stage.Key is "contratos" or "pmoc" ? await ClimatePlans.ForOrderAsync(db, order, ct) : null;
            var climateVisit = stage.Key is "agenda" or "locais" ? await ClimateAgenda.ForOrderAsync(db, order, ct) : null;
            var record = stage.Key is "agenda" or "ordens" or "historico" ? await ClimateVisitRegistration.ForOrderAsync(db, order, ct) : null;
            var location = stage.Key != "locais" ? null : (await ClimateOrderIntake.DescribeAsync(db, order, ct))?.Location
                ?? (equipment is null ? await ClimateCommercial.QuoteLocationForOrderAsync(db, order, ct) : null);
            foreach (var (key, value) in ClimateFields(stage.Key, equipment, routine, climateVisit, record, procedure, location))
            {
                if (supplied.TryGetValue(key, out var entered) && !string.IsNullOrEmpty(entered) &&
                    entered.ReplaceLineEndings("\n") != value.ReplaceLineEndings("\n"))
                    throw new InvalidData("Os dados da etapa vêm dos registros vinculados à ordem.");
                supplied[key] = value;
            }
            foreach (var (key, value) in RecordedVisitDefaults(stage.Key, record))
                if (string.IsNullOrWhiteSpace(supplied.GetValueOrDefault(key))) supplied[key] = value;
            if (stage.Key == "ordens" && record?.Repair is { } repair)
                ClimateInventory.BindRepairUsage(supplied, repair);
            if (stage.Key == "ordens" && !string.IsNullOrWhiteSpace(supplied.GetValueOrDefault(ClimateInventory.UsageField)))
                ClimatePermissions.RequireStockConsumption(access.Unit);
            if (stage.Key == "ordens" && procedure is not null && string.IsNullOrWhiteSpace(supplied.GetValueOrDefault("servico")))
                supplied["servico"] = procedure.Service;
        }
        if (product.Slug == "climatizacao" && stage.Key == "recebimentos")
        {
            var mode = supplied.GetValueOrDefault(ClimateBillingMode.Field);
            if (string.IsNullOrWhiteSpace(mode)) supplied[ClimateBillingMode.Field] = ClimateBillingMode.Individual;
            if (mode == ClimateBillingMode.Deferred && rules.GetValueOrDefault(stage.Key)?.Required.Contains("vencimento") != true)
                stage = stage with { Fields = stage.Fields.Select(ClimateBillingMode.ConditionalDue).ToArray() };
        }
        if (product.Slug == "climatizacao" && stage.Key == "recebimentos"
            && await ClimateCommercial.ForOrderAsync(db, order, true, ct) is { Amount: decimal approved })
        {
            var entered = supplied.GetValueOrDefault("valor");
            if (!string.IsNullOrWhiteSpace(entered) && (!decimal.TryParse(entered.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var value) || value != approved))
                throw new InvalidData("O valor da cobrança vem do orçamento aprovado.");
            supplied["valor"] = approved.ToString("0.00", CultureInfo.InvariantCulture);
        }
        if (product.Slug == "extintores" && stage.Key is "inspecoes" or "recargas" or "selos")
        {
            workshopItems = await WorkshopItemListAsync(order, ct);
            if (workshopItems.Count > 0)
            {
                if (stage.Key == "inspecoes")
                {
                    stage = WithWorkshopInspection(stage, workshopItems);
                    SummarizeWorkshopInspections(supplied, workshopItems);
                }
                else if (stage.Key == "recargas")
                {
                    workshopItems = await ApprovedWorkshopServicesAsync(order, workshopItems, ct);
                    stage = WithWorkshopService(stage, workshopItems);
                    SummarizeWorkshopService(supplied, workshopItems);
                }
                else
                {
                    stage = WithWorkshopSeals(stage, workshopItems);
                    SummarizeWorkshopSeals(supplied, workshopItems);
                }
            }
        }
        var files = await VerifyStageFilesAsync(stage, supplied, action.Files, ct);
        var values = waterOrder ? await PrepareWaterOrderAsync(order, stage, supplied, action.PricingQuote, ct) : ValidateFields(stage, supplied);
        if (product.Slug == "climatizacao" && stage.Key == "recebimentos"
            && values.GetValueOrDefault(ClimateBillingMode.Field) == ClimateBillingMode.Deferred
            && decimal.Parse(values["valor"], CultureInfo.InvariantCulture) <= 0)
            throw new InvalidData("Informe um valor positivo para incluir a ordem no fechamento do mês.");
        if (securityTiming) SecurityVisitTiming.Normalize(values);
        CaptureRentalLocation(values, site);
        if (product.Slug == "sst" && stage.Key == "aso") SstAsoValidity.Validate(values);
        if (product.Slug == "locacao" && stage.Key == RentalInspectionStage) await PrepareRentalInspectionAsync(order, values, ct);
        if (product.Slug == "locacao" && stage.Key == "receber")
        {
            values.Remove("total_acerto");
            await RentalSettlementAsync(order, values, ct, requireConfirmation: true);
        }
        if (solarInstallation) await PrepareSolarInstallationAsync(order, values, action.InstallationTasks, fieldReport, ct);
        if (connection is not null)
        {
            values[ConnectionRecord] = JsonSerializer.Serialize(connection.Receipt);
            values[SolarDocumentRecord] = connection.Documents;
        }
        else if (handover is not null)
        {
            values[HandoverRecord] = JsonSerializer.Serialize(handover.Record);
            values[SolarDocumentRecord] = handover.Documents;
        }
        else if (product.Slug == "energia-solar" && stage.Key is SolarEngineering.ConnectionStage or SolarEngineering.DeliveryStage)
            await CaptureSolarTechnicalDocumentsAsync(order, values, ct);
        if (workshopQuote.HasValue) values[QuoteStamp] = workshopQuote.Value.ToString("D");
        if (product.Slug == "extintores" && ExtinguisherRouting.IsStage(stage.Key))
            await BindExtinguisherStopAsync(order, stage.Key, values, ct);
        if (waterReceipt)
        {
            _ = await PrepareWaterReceiptAsync(order, values, ct);
            values["__recebimento_solicitado"] = WaterInputsStamp(action.Values ?? []);
        }
        if (order.UsesPestStock && stage.Key == PestInventory.ApplicationStage)
            await PestInventory.PrepareApplicationAsync(db, order, access.User.Id, values, ct);
        if (workshopItems.Count > 0)
        {
            if (stage.Key == "inspecoes") await ValidateWorkshopInspectionsAsync(order, workshopItems, values, ct);
            else if (stage.Key == "recargas") await ValidateWorkshopServicesAsync(order, workshopItems, values, ct);
            else await PrepareWorkshopSealsAsync(order, workshopItems, values, null, ct);
        }
        if (climateExecution)
        {
            var recorded = stage.PhotoRequired || order.ClimateRequireAttendancePhoto || order.ClimateRequireCustomerSignature
                ? await ClimateRecordedEvidenceAsync(order, ct) : default;
            stage = ClimateEvidenceStage(stage, order, recorded);
            RequireClimateEvidence(stage, action, fieldReport);
        }
        else
        {
            if (stage.PhotoRequired && string.IsNullOrEmpty(action.Evidence)) throw new InvalidData("Anexe a foto exigida pelo modelo de checklist.");
            if (stage.SignatureRequired && string.IsNullOrEmpty(action.Signature)) throw new InvalidData("Colete a assinatura exigida pelo modelo de checklist.");
        }
        var evidence = ValidateEvidence(action.Evidence, action.Signature, stage.FieldWork, files, fieldReport, stampedPhoto,
            offline ? FieldSubmissionHash(action, fieldReport) : null);
        if (stampedPhoto is not null) security.Log(order.Id, "seguranca.evidencia_localizacao_registrar");
        var rule = rules.GetValueOrDefault(stage.Key);
        if (product.Slug == "climatizacao" && !climateExecution &&
            (order.ClimateRequireAttendancePhoto || order.ClimateRequireCustomerSignature))
        {
            var execution = Array.FindIndex(layout, step => step.Key == "ordens");
            if (order.Step < execution && StageTransitions.NextIndex(layout, order.Step, rule?.Transition, values) > execution)
                throw new InvalidData("A transição precisa passar pela execução para registrar as evidências exigidas pela ordem.");
        }
        var activeRules = rule?.Reviews ?? [];
        var matched = activeRules.Where(rule => ApprovalPolicies.Applies(rule, stage, order.Created, values)).ToArray();
        if (matched.Length > 0)
        {
            var approval = await RequestApprovalAsync(order, stage, action.OperationId, values, evidence, matched, ct);
            return approval with { FieldStatus = fieldReport?.Status };
        }
        var held = await ApplyStageAsync(order, layout, stage, rule?.Transition, action.OperationId, access.User.Id, values, evidence, ct);
        await SaveOperationAsync(ct);
        return new WorkResult(id, order.Version, order.Step, order.Closed.HasValue, false, Held: held, FieldStatus: fieldReport?.Status);
    }

    private async Task<bool> ApplyStageAsync(WorkOrder order, Stage[] layout, Stage stage, StageTransition? transition, Guid operation, Guid actor,
        Dictionary<string, string> values, string? evidence, CancellationToken ct, HistoricalClimateStage? historical = null)
    {
        if (FinancialStepReadOnly(stage)) throw new AccessDenied();
        var id = order.Id;
        var eventId = Guid.NewGuid();
        var earlyInspection = EarlyRentalInspection(layout, order.Step, stage.Key);
        var stagePosition = earlyInspection ? Array.FindIndex(layout, item => item.Key == stage.Key) : order.Step;
        var next = StageTransitions.NextIndex(layout, stagePosition, transition, values);
        var target = historical is { CloseOrder: true } ? layout.Length : earlyInspection ? order.Step : next;
        var held = next == stagePosition;
        var stockUsage = product.Slug == "climatizacao" && stage.Key == "ordens"
            ? values.GetValueOrDefault(ClimateInventory.UsageField) : null;
        var consumesClimateStock = !held && !string.IsNullOrWhiteSpace(stockUsage);
        if (consumesClimateStock) ClimatePermissions.RequireStockConsumption(access.Unit);
        if (!held && product.Slug == "climatizacao" && ClimateOrderParts.Blocks(stage.Key, target, layout.Length)
            && await ClimateOrderParts.PendingAsync(db, order, ct) > 0)
            throw new InvalidData(ClimateOrderParts.Block);
        var solarOpportunity = await RequireSolarOpportunityAsync(order, ct);
        if (!held)
        {
            if (product.Slug == "extintores")
            {
                await RequireWorkshopProgressAsync(order, layout, stage, target, values, ct);
                await VerifyWorkshopQuoteTransitionAsync(order, layout, stage.Key, target, values, ct);
            }
            var prior = await Events(id, includeInternalFinancialInputs: true).AsNoTracking().Where(item => !item.Held)
                .OrderBy(item => item.ResultVersion).ToListAsync(ct);
            if (product.Slug == "locacao") await ValidateRentalQuoteStepAsync(order, layout, stage, target, values, prior, ct);
            var booking = product.Slug == "locacao" ? await ValidateRentalBookingStepAsync(order, layout, stage, target, values, ct) : null;
            if (await ApplyRulesAsync(order, stage, values, prior, eventId, actor, booking, earlyInspection, ct)) order.Step = target;
        }
        var now = DateTimeOffset.UtcNow;
        if (!held && order.Step > stagePosition && historical is null && stage.Key == "ordens" && order.ClimateTimingPriority is not null)
            order.ClimateResolvedAt ??= now;
        order.Version++;
        if (order.Step == layout.Length)
        {
            order.Closed = historical?.Performed ?? now;
            if (product.Slug == "agua-e-gas")
                order.WaterBrandVersion = await WaterDocumentBrand.CurrentVersionAsync(db, order.CompanyId, ct);
        }
        var entry = new WorkEvent { Id = eventId, CompanyId = order.CompanyId, BranchId = order.BranchId, OrderId = id,
            ActorId = actor, OperationId = operation, ResultVersion = order.Version,
            ResultStep = order.Step, ResultCompleted = order.Closed.HasValue, Held = held,
            Created = historical?.Performed ?? now, Stage = stage.Key, Clinical = stage.Clinical, Values = JsonSerializer.Serialize(values), Evidence = evidence ?? "{}" };
        db.WorkEvents.Add(entry);
        if (!held && product.Slug == "locacao" && stage.Key == RentalDeliveries.StageKey) await RecordRentalDeliveryAsync(order, entry, ct);
        if (!held) await RecordSolarProposalStageAsync(order, stage, entry, values, ct);
        if (!held) await RecordSolarProjectStageAsync(order, stage, entry, values, ct);
        if (!held && product.Slug == "energia-solar" && stage.Key == SolarEngineering.Installation)
            await RecordSolarInstallationAsync(order, entry, values, ct);
        if (!held && product.Slug == "energia-solar" && stage.Key == SolarEngineering.ConnectionStage)
            await RecordSolarConnectionAsync(order, entry, values, ct);
        if (!held && product.Slug == "energia-solar" && stage.Key == SolarEngineering.DeliveryStage)
            await RegisterSolarHandoverAsync(order, entry, values, ct);
        if (!held) await ApplySolarCommercialStateAsync(solarOpportunity, stage, entry, ct);
        if (!held && product.Slug == "extintores" && stage.Key == WorkshopQuotes.Stage)
            await RecordAppliedWorkshopQuoteAsync(order, entry, values, ct);
        if (!held && product.Slug == "extintores" && ExtinguisherRouting.IsStage(stage.Key))
            await ConfirmExtinguisherStopAsync(order, entry, values, ct);
        if (consumesClimateStock)
        {
            await ClimateInventory.ConsumeAsync(db, order, entry, stockUsage, ct);
            security.Log(id, "clima.peca_baixa_ordem");
        }
        if (!held && order.UsesPestStock && stage.Key == PestInventory.ApplicationStage)
            await PestInventory.ConsumeAsync(db, order, entry, values, ct);
        if (!held && product.Slug == "extintores" && stage.Key == "inspecoes") await StoreWorkshopInspectionsAsync(order, entry, values, ct);
        if (!held && product.Slug == "extintores" && stage.Key == "recargas") await StoreWorkshopServicesAsync(order, entry, values, ct);
        if (!held && product.Slug == "extintores" && stage.Key == "selos") await StoreWorkshopSealsAsync(order, entry, values, ct);
        if (!held && ((product.Slug == "extintores" && stage.Key == "cobranca")
            || (product.Slug == "dedetizacao" && stage.Key == PestBilling.OrderStage)) && order.Amount > 0)
        {
            var receivable = await WorkshopReceivables.AddFromBillingAsync(db, order, entry, values, ct);
            security.Log(receivable, product.Slug == "dedetizacao" ? "dedet.recebivel_da_ordem" : "oficina.recebivel_da_ordem", branch: order.BranchId);
        }
        Guid? climateCharge = null;
        if (!held && product.Slug == "climatizacao" && stage.Key == "recebimentos" && order.Amount > 0
            && values.GetValueOrDefault(ClimateBillingMode.Field) != ClimateBillingMode.Deferred)
        {
            var bill = await ClimateBilling.AddOrderAsync(db, order, entry, values, ct);
            climateCharge = bill;
            security.Log(bill, "clima.financeiro_ordem", branch: order.BranchId);
        }
        if (!held && order.Closed.HasValue && product.Slug == "climatizacao")
        {
            if (climateFeedback is not null) await climateFeedback.QueueAsync(order, ct, historical is null ? null : now);
            if (climateReportDelivery is not null) await climateReportDelivery.QueueAsync(order, entry, ct);
            await new ClimateCosts(db, access, security, product).AccrueCommissionAsync(order, entry, climateCharge, ct);
            var aftercare = new ClimateAftercare(db, access, security, product);
            if (await aftercare.PrepareAutomaticAsync(order, entry, ct) is { } warranty)
            {
                await SaveOperationAsync(ct);
                await aftercare.FinishAutomaticAsync(warranty, ct);
            }
        }
        if (!held && order.Closed.HasValue && product.Slug == "seguranca" && securityReportDeliveries is not null)
            await QueueSecurityReportAsync(order, securityReportDeliveries, ct);
        if (!held && product.Slug == "agua-e-gas" && stage.Key == "receber" && order.Amount > 0)
        {
            var receivable = await WorkshopReceivables.AddWaterFromOrderAsync(db, access.Unit, order, entry, values, ct);
            security.Log(receivable, "agua.recebivel_da_ordem", branch: order.BranchId);
        }
        if (!held && product.Slug == "locacao" && stage.Key == "receber" && order.Amount > 0)
        {
            var receivable = await WorkshopReceivables.AddFromRentalAsync(db, order, entry, values, ct);
            security.Log(receivable, "locacao.recebivel_da_ordem", branch: order.BranchId);
        }
        security.Log(id, held ? "ordem.etapa_retida" : stage.Clinical ? "sst.registro_clinico" : "ordem.etapa." + stage.Key);
        return held;
    }

    private async Task QueueSecurityReportAsync(WorkOrder order, SecurityReportDeliveries deliveries, CancellationToken ct)
    {
        var policy = await deliveries.PrepareAutomaticAsync(order, ct);
        if (policy is null) return;
        await SaveOperationAsync(ct);
        var documents = new StageDocuments(db, this, new(db, access, security, product), access, security, product);
        var overview = await documents.ReadAsync(order.Id, SecurityReportDeliveries.Kind, ct);
        if (overview.Options.FirstOrDefault()?.Source is not Guid source)
        {
            security.Log(order.Id, "seguranca.relatorio_envio_automatico_ignorar", result: "ignorado");
            return;
        }
        var result = await documents.IssueAsync(order.Id, new(SecurityReportDeliveries.Kind, source), ct);
        await deliveries.QueueAutomaticAsync(order.Id, result.Id, policy, ct);
    }

    private async Task SaveOperationAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ConcurrentEdit(); }
        catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number: 1062 or 1205 or 1213 })
        { throw new ConcurrentEdit(); }
    }

    public Task<WorkflowSettings?> CurrentSettingsAsync(CancellationToken ct) => CurrentCompanySettingsAsync(db, access.CompanyId, ct);

    internal static Task<WorkflowSettings?> CurrentCompanySettingsAsync(TonniDb db, Guid company, CancellationToken ct) => db.Workflows.AsNoTracking()
        .Where(item => item.CompanyId == company).OrderByDescending(item => item.Version).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<WorkflowSettings>> WorkflowVersionsAsync(CancellationToken ct)
    {
        access.RequireSettings(product.Slug);
        return await db.Workflows.AsNoTracking().Where(item => item.CompanyId == access.CompanyId)
            .OrderByDescending(item => item.Version).ToListAsync(ct);
    }

    public async Task RestoreSettingsAsync(int version, int expectedVersion, CancellationToken ct)
    {
        access.RequireSettings(product.Slug, manage: true);
        var settings = version == 1 ? null : await SettingsAsync(version, ct) ?? throw new MissingRecord();
        await ConfigureVersionAsync(new ConfigInput(ReadRules(settings), settings?.DocumentTitle ?? product.CaseName, settings?.DocumentRevisionId),
            ct, expectedVersion, historical: true);
    }

    public Task ConfigureAsync(ConfigInput config, CancellationToken ct, int? expectedVersion = null) =>
        ConfigureVersionAsync(config, ct, expectedVersion, historical: false);

    private async Task ConfigureVersionAsync(ConfigInput config, CancellationToken ct, int? expectedVersion, bool historical)
    {
        access.RequireSettings(product.Slug, manage: true);
        WorkflowStages.Validate(product, config.Stages);
        var layout = WorkflowStages.Layout(product, config.Stages);
        var knownStages = WorkflowStages.Layout(product, config.Stages, includeArchived: true).ToDictionary(stage => stage.Key);
        foreach (var (key, rule) in config.Stages)
        {
            var stage = knownStages.GetValueOrDefault(key) ?? throw new InvalidData("Etapa desconhecida.");
            rule.VisitTiming?.Check(product.Slug, key);
            if (rule.StampSecurityPhotos.HasValue && (product.Slug != "seguranca" || key != SecurityVisitTiming.Stage))
                throw new InvalidData("A configuração de localização das fotos pertence às visitas de Segurança Eletrônica.");
            if ((rule.AllowTechnicianAssetChanges.HasValue || rule.AllowServicesWithoutEquipment.HasValue)
                && (product.Slug != "seguranca" || key != SecurityEquipmentStage))
                throw new InvalidData("A configuração de equipamentos pertence à etapa de Segurança Eletrônica.");
            if (rule.RequiredSecurityAssetFields is { } assetFields)
            {
                if (product.Slug != "seguranca" || key != SecurityAssetFields.Stage)
                    throw new InvalidData("A configuração dos campos pertence ao equipamento de Segurança Eletrônica.");
                SecurityAssetFields.Validate(assetFields);
            }
            if (rule.Required.Except(stage.Fields.Select(item => item.Key)).Any()) throw new InvalidData("Campo de etapa desconhecido.");
            CompanyService.Text(rule.Title, "Título da etapa", 100, required: false);
            WorkflowFields.Check(stage, rule.Fields ?? []);
            if (rule.Transition is { } transition) StageTransitions.Check(layout, stage, transition, config.Stages);
        }
        var fieldIds = config.Stages.Values.SelectMany(rule => rule.Fields ?? []).Select(field => field.Id).ToArray();
        if (fieldIds.Contains(Guid.Empty) || fieldIds.Distinct().Count() != fieldIds.Length) throw new InvalidData("Identificador de campo inválido ou repetido.");
        var previous = await CurrentSettingsAsync(ct);
        var current = previous?.Version ?? 1;
        if (expectedVersion.HasValue && expectedVersion != current) throw new ConcurrentEdit();
        var priorRules = ReadRules(previous);
        var keys = priorRules.Keys.Union(config.Stages.Keys).ToArray();
        if (keys.Any(key => priorRules.GetValueOrDefault(key)?.VisitTiming != config.Stages.GetValueOrDefault(key)?.VisitTiming
            || priorRules.GetValueOrDefault(key)?.StampSecurityPhotos != config.Stages.GetValueOrDefault(key)?.StampSecurityPhotos
            || priorRules.GetValueOrDefault(key)?.AllowTechnicianAssetChanges != config.Stages.GetValueOrDefault(key)?.AllowTechnicianAssetChanges
            || priorRules.GetValueOrDefault(key)?.AllowServicesWithoutEquipment != config.Stages.GetValueOrDefault(key)?.AllowServicesWithoutEquipment
            || !(priorRules.GetValueOrDefault(key)?.RequiredSecurityAssetFields ?? []).SequenceEqual(config.Stages.GetValueOrDefault(key)?.RequiredSecurityAssetFields ?? [])))
            RequireSecurityWorkflowConfiguration();
        if (!access.CanManageSettings(product.Slug, companyOnly: true) && keys.Any(key => priorRules.GetValueOrDefault(key)?.Custom != config.Stages.GetValueOrDefault(key)?.Custom))
            throw new AccessDenied();
        if (!access.CanManageSettings(product.Slug, companyOnly: true) && !priorRules.Values.SelectMany(rule => rule.Reviews ?? []).OrderBy(rule => rule.Id)
            .SequenceEqual(config.Stages.Values.SelectMany(rule => rule.Reviews ?? []).OrderBy(rule => rule.Id))) throw new AccessDenied();
        if (!access.CanManageSettings(product.Slug, companyOnly: true) && keys.Any(key => priorRules.GetValueOrDefault(key)?.Transition
            != config.Stages.GetValueOrDefault(key)?.Transition)) throw new AccessDenied();
        if (!access.CanManageSettings(product.Slug, companyOnly: true) && keys.Any(key => JsonSerializer.Serialize(priorRules.GetValueOrDefault(key)?.Fields ?? [], Json)
            != JsonSerializer.Serialize(config.Stages.GetValueOrDefault(key)?.Fields ?? [], Json))) throw new AccessDenied();
        foreach (var key in keys)
        {
            var revision = config.Stages.GetValueOrDefault(key)?.StageDocumentRevisionId;
            if (revision == priorRules.GetValueOrDefault(key)?.StageDocumentRevisionId) continue;
            access.RequireSettings(product.Slug, manage: true, companyOnly: true);
            if (revision is not Guid selected) continue;
            var definition = StageDocumentCatalog.For(product).SingleOrDefault(document => document.Stage == key)
                ?? throw new InvalidData("Esta etapa não tem um documento configurável.");
            if (!historical && !await CurrentDocumentRevisionAsync(selected, definition.Kind, ct))
                throw new InvalidData("Selecione a revisão publicada de um modelo ativo e compatível nesta empresa.");
        }
        if (config.DocumentRevisionId != previous?.DocumentRevisionId)
        {
            access.RequireSettings(product.Slug, manage: true, companyOnly: true);
            if (!historical && config.DocumentRevisionId is Guid revisionId)
            {
                var eligible = await CurrentDocumentRevisionAsync(revisionId, null, ct);
                if (!eligible) throw new InvalidData("Selecione a revisão atual de um modelo publicado nesta empresa.");
            }
        }
        var item = new WorkflowSettings { CompanyId = access.CompanyId, Version = current + 1,
            Created = DateTimeOffset.UtcNow, DocumentTitle = CompanyService.Text(config.DocumentTitle, "Título do documento", 120),
            Rules = JsonSerializer.Serialize(config.Stages, Json), DocumentRevisionId = config.DocumentRevisionId };
        db.Workflows.Add(item);
        security.Log(item.Id, "fluxo.configurar");
        await SaveOperationAsync(ct);
        cachedLayouts = null;
    }

    private Task<bool> CurrentDocumentRevisionAsync(Guid selected, string? kind, CancellationToken ct) =>
        (from revision in db.DocumentRevisions join template in db.DocumentTemplates on revision.TemplateId equals template.Id
         where revision.CompanyId == access.CompanyId && revision.Id == selected && template.Active && revision.Number == template.Published
             && (kind == null || kind == template.Kind) select revision.Id).AnyAsync(ct);

    public static Dictionary<string,FlowRule> ReadRules(WorkflowSettings? settings) => settings is null
        ? [] : JsonSerializer.Deserialize<Dictionary<string,FlowRule>>(settings.Rules, Json) ?? [];

    private bool MayAdvance(WorkOrder order, Stage? stage, Dictionary<string,FlowRule> rules)
    {
        if (stage is null || !CanViewStage(access.Unit, stage) || FinancialStepReadOnly(stage)
            || product.Slug == "climatizacao" && !ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersEdit)) return false;
        var rule = rules.GetValueOrDefault(stage.Key);
        if (rule?.Approval == true && !access.Unit.Administrator) return false;
        return rule?.Transition?.Executor switch
        {
            StageTransitions.Assigned => order.AssignedId == access.User.Id,
            StageTransitions.Administrator => access.Unit.Administrator,
            _ => true
        };
    }

    private bool FinancialStepReadOnly(Stage stage) =>
        product.Slug == "climatizacao" && IsFinancial(stage) && access.Unit.Can(ClimatePermissions.FinanceReadOnly);

    private static Stage EffectiveStage(Stage stage, IReadOnlyDictionary<string, FlowRule> rules) =>
        rules.TryGetValue(stage.Key, out var rule)
            ? stage with { Title = string.IsNullOrWhiteSpace(rule.Title) ? stage.Title : rule.Title, Fields =
                [.. stage.Fields.Select(field => field with { Required = field.Required || rule.Required.Contains(field.Key) }),
                 .. (rule.Fields ?? []).Where(field => field.Active).Select(field => WorkflowFields.Descriptor(stage, field)),
                 .. (rule.VisitTiming?.Fields() ?? [])] }
            : stage;

    private Task<WorkflowSettings?> SettingsAsync(int version, CancellationToken ct) => db.Workflows.AsNoTracking()
        .SingleOrDefaultAsync(item => item.CompanyId == access.CompanyId && item.Version == version, ct);

    private IQueryable<WorkEvent> Events(Guid id, bool includeInternalFinancialInputs = false, Stage[]? layout = null)
    {
        var query = db.WorkEvents.Where(item => item.OrderId == id && item.CompanyId == access.CompanyId
            && item.BranchId == access.BranchId && (!item.Clinical || access.Unit.Can(Permission.Clinical)));
        if (includeInternalFinancialInputs || access.Unit.Can(Permission.Finance)) return query;
        var codes = (layout ?? product.Stages).Where(IsFinancial).Select(stage => stage.Key).ToArray();
        return query.Where(item => !codes.Contains(item.Stage));
    }

    private static bool IsFinancial(Stage stage) => stage.Financial || stage.Key is "orcamentos" or "propostas" or "consumo" or "receber"
        or "cobranca" or "recebiveis" or "produtos" or "pedidos"
        || (stage.Key == "recebimentos" && stage.Fields.Any(item => item.Kind == "money"));

    private static Stage DescribeClimateEquipmentStage(Stage stage, ClimateEquipmentSnapshot? equipment) =>
        stage.Key == "equipamentos" && equipment is { Capacity: null } ? stage with { Fields = stage.Fields.Where(field => field.Key != "capacidade").ToArray() } : stage;

    public static (string Key, string Value)[] ClimateFields(string stage, ClimateEquipmentSnapshot? equipment, ClimatePlannedWork? routine,
        ClimateVisitSummary? visit = null, RecordedVisitSummary? record = null, ClimateProcedureSpec? procedure = null,
        ClimateOrderLocation? opening = null) => stage switch
    {
        "locais" when opening is { Room: string room } => [("local", opening.Place), ("ambiente", room)],
        "locais" when opening is not null => [("local", opening.Place)],
        "locais" when equipment is not null => [("local", equipment.Place), ("ambiente", equipment.Room)],
        "locais" when visit is { Place: { } place, Room: { } visitRoom } => [("local", place), ("ambiente", visitRoom)],
        "equipamentos" when equipment is { Capacity: int capacity } => [("equipamento", equipment.Code), ("capacidade", capacity.ToString(CultureInfo.InvariantCulture))],
        "equipamentos" when equipment is not null => [("equipamento", equipment.Code)],
        "contratos" when routine is not null => [("contrato", routine.Contract ?? "Sem contrato"), ("frequencia", (routine.UsageIntervalHours ?? routine.IntervalDays).ToString(CultureInfo.InvariantCulture))],
        "pmoc" when procedure is not null => [("atividade", procedure.Summary + (string.IsNullOrWhiteSpace(routine?.Procedure) ? "" : "\n" + routine.Procedure))],
        "pmoc" when routine is not null => [("atividade", routine.Procedure)],
        "agenda" when record is not null => [("visita", record.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("janela", record.TimeLabel)],
        "agenda" when visit is not null => [("visita", visit.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("janela", visit.Window)],
        _ => []
    };

    public static (string Key, string Value)[] RecordedVisitDefaults(string stage, RecordedVisitSummary? record) => stage switch
    {
        "ordens" when record?.Repair is { } repair => [("servico", record.Service), ("temperatura", record.Temperature ?? ""), (ClimateInventory.UsageField, repair.StockUsage)],
        "ordens" when record?.Temperature is string value => [("servico", record.Service), ("temperatura", value)],
        "ordens" when record is not null => [("servico", record.Service)],
        "historico" when record is not null && record.Note.Length > 0 => [("conclusao", record.Note)],
        "historico" when record?.Repair is not null => [("conclusao", record.Service)],
        _ => []
    };

    public static Dictionary<string,string> ValidateFields(Stage stage, IReadOnlyDictionary<string,string?> input)
    {
        if (input.Keys.Except(stage.Fields.Select(item => item.Key)).Any()) throw new InvalidData("A etapa contém um campo desconhecido.");
        var values = new Dictionary<string,string>();
        foreach (var field in stage.Fields)
        {
            input.TryGetValue(field.Key, out var raw);
            var label = field.DisplayLabel;
            var value = CompanyService.Text(raw, label, field.Kind == "textarea" ? 3000 : 300, field.Required && field.Kind != "flag");
            if (field.Kind == "flag") value = value is "true" or "on" ? "true" : "false";
            if (value.Length == 0 && !field.Required) continue;
            switch (field.Kind)
            {
                case "check" when value is not ("true" or "on"):
                    throw new InvalidData($"Confirme {label}.");
                case "answer" when value is not ("Sim" or "Não" or "Não se aplica"):
                    throw new InvalidData($"Selecione uma resposta para {label}.");
                case "select" when field.Options?.Contains(value, StringComparer.Ordinal) != true:
                    throw new InvalidData($"Selecione uma opção válida para {label}.");
                case "date" when !DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _):
                    throw new InvalidData($"{label}: data inválida.");
                case "integer" when !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _):
                    throw new InvalidData($"{label}: informe um inteiro não negativo.");
                case "money":
                case "decimal":
                    if (!decimal.TryParse(value.Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                        CultureInfo.InvariantCulture, out var number) || Math.Abs(number) > 999999999999m || (field.Kind == "money" && (number < 0 || number != decimal.Round(number, 2))))
                        throw new InvalidData($"{label}: número inválido.");
                    value = number.ToString(CultureInfo.InvariantCulture);
                    break;
                case "event" when value is not ("S-2210" or "S-2220" or "S-2240"):
                    throw new InvalidData("Escolha um evento de SST disponível.");
            }
            values[field.Key] = value;
        }
        foreach (var field in stage.Fields)
        {
            if (field.Requirement is { } requirement && !values.ContainsKey(field.Key)
                && FieldConditions.Matches(stage, requirement.Condition, requirement.Field, requirement.Value, values))
                throw new InvalidData($"Preencha {field.Label} para a condição informada.");
        }
        return values;
    }

    private async Task<bool> ApplyRulesAsync(WorkOrder order, Stage stage, Dictionary<string,string> values, IReadOnlyList<WorkEvent> prior,
        Guid eventId, Guid actor, RentalBooking? booking, bool earlyInspection, CancellationToken ct)
    {
        Dictionary<string,string> Previous(string key) => prior.LastOrDefault(item => item.Stage == key) is { } e ? Parse(e.Values) : [];
        int ReadInt(IReadOnlyDictionary<string,string> dict, string key) => int.Parse(dict[key], CultureInfo.InvariantCulture);
        decimal ReadMoney(IReadOnlyDictionary<string,string> dict, string key) => decimal.Parse(dict[key], CultureInfo.InvariantCulture);

        if (product.Slug == "extintores") await ApplyWorkshopAsync(order, stage.Key, values, ct);
        if (values.ContainsKey("valor")
            && stage.Key is "cobranca" or "recebimentos" or "recebiveis")
            order.Amount = ReadMoney(values, "valor");
        if (product.Slug == "locacao")
        {
            if (stage.Key == "receber")
            {
                if (prior.Any(entry => entry.Stage == stage.Key)) throw new InvalidData("O acerto já foi registrado nesta locação.");
                var settlement = await RentalSettlementAsync(order, values, ct, requireConfirmation: true);
                order.Amount = settlement.Total;
                values["total_acerto"] = settlement.Total.ToString("0.00", CultureInfo.InvariantCulture);
                values["vencimento"] = settlement.DueOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                values["indenizacao_avaria"] = settlement.Damage.ToString("0.00", CultureInfo.InvariantCulture);
                values["indenizacao_limpeza"] = settlement.Cleaning.ToString("0.00", CultureInfo.InvariantCulture);
            }
            if (stage.Key == "reservas")
            {
                var start = DateOnly.ParseExact(values["inicio"], "yyyy-MM-dd", CultureInfo.InvariantCulture);
                var end = DateOnly.ParseExact(values["fim"], "yyyy-MM-dd", CultureInfo.InvariantCulture);
                var assets = RentalQuotes.AssetCodes(Previous("acervo").GetValueOrDefault("equipamento"));
                if (start >= end || assets.Length == 0 || assets.Length != ReadInt(values, "quantidade"))
                    throw new InvalidData("Informe um período válido e a quantidade correspondente aos códigos do acervo. Separe códigos múltiplos por vírgula.");
                await DbScope.LockReservationBranchAsync(db, order.CompanyId, order.BranchId, ct);
                foreach (var asset in assets)
                {
                    if (await DbScope.ArchivedAssetAsync(db, order.CompanyId, order.BranchId, asset, ct))
                        throw new InvalidData("Restaure o equipamento no acervo antes de reservar.");
                    await RentalAvailability.CheckReservationAsync(db, order, asset, start, end, ct, booking?.Id);
                }
                await RecordRentalBookingAsync(order, booking, start, end, assets, actor, ct);
                db.Reservations.AddRange(assets.Select(asset => new Reservation { CompanyId = order.CompanyId, BranchId = order.BranchId,
                    OrderId = order.Id, Asset = asset, Starts = start, Ends = end }));
            }
            if (stage.Key == "contratos" && prior.All(entry => entry.Stage != stage.Key))
                await RentalIndemnities.CaptureAsync(db, order, ct);
            if (stage.Key == RentalDeliveries.StageKey)
            {
                await CheckRentalLocationAsync(order, values, returns: false, ct);
                await CheckRentalHandoffAsync(order, booking, values, prior, ct);
            }
            if (stage.Key == RentalReturnStage)
            {
                await CheckRentalLocationAsync(order, values, returns: true, ct);
                return await ApplyRentalIntakeAsync(order, prior, eventId, values, ct);
            }
            if (stage.Key == RentalInspectionStage) return await ApplyRentalInspectionAsync(order, prior, eventId, actor, values, earlyInspection, ct);
        }
        if (product.Slug == "agua-e-gas")
        {
            if (stage.Key == "produtos")
            {
                var code = values["produto"].ToUpperInvariant();
                values["produto"] = code;
                var stock = await StockAsync(order, code, ct);
                var supply = await WaterSupplyForOrderAsync(order, ct);
                if (supply is not null && stock?.Id != supply.Contract.ProductId)
                    throw new InvalidData("Selecione o produto definido no contrato de fornecimento.");
                if (await WaterPublicSourceAsync(order, ct) is { } request && stock?.Id != request.ProductId)
                    throw new InvalidData("Selecione o produto confirmado no pedido pelo link.");
                if (stock is { Active: false }) throw new InvalidData("Restaure o produto no estoque antes de usá-lo em um novo pedido.");
                if (stock is null)
                {
                    stock = new StockItem { CompanyId = order.CompanyId, BranchId = order.BranchId, Code = code, Price = ReadMoney(values, "preco") };
                    var opening = ReadInt(values, "disponivel");
                    db.Stock.Add(stock);
                    WaterInventory.Apply(db, stock, WaterInventory.Opening, opening, opening, actor, "Saldo informado no pedido",
                        order: order.Id, step: eventId);
                }
                else
                {
                    values["disponivel"] = stock.Balance.ToString(CultureInfo.InvariantCulture);
                    values["preco"] = stock.Price.ToString(CultureInfo.InvariantCulture);
                    await WaterVessels.PreserveTypeAsync(db, stock, values, ct);
                }
            }
            if (stage.Key == "pedidos" && ReadInt(values, "quantidade") is 0)
                throw new InvalidData("Informe pelo menos uma unidade no pedido.");
            if (stage.Key == "separacao")
            {
                var quantity = ReadInt(values, "quantidade");
                var stock = await StockAsync(order, Previous("produtos")["produto"], ct) ?? throw new InvalidData("Cadastre o produto no estoque.");
                if (!stock.Active) throw new InvalidData("Restaure o produto antes de separar o pedido.");
                CheckWaterSeparation(quantity, ReadInt(Previous("pedidos"), "quantidade"), stock.Balance);
                WaterInventory.Apply(db, stock, WaterInventory.Separation, quantity, -quantity, actor,
                    order: order.Id, step: eventId);
            }
            if (stage.Key == "entregas")
            {
                var delivered = ReadInt(values, "entregue");
                var separated = ReadInt(Previous("separacao"), "quantidade");
                if (delivered == 0 || delivered > separated) throw new InvalidData("A entrega deve caber na quantidade separada.");
                var stock = await StockAsync(order, Previous("produtos")["produto"], ct) ?? throw new InvalidData("Produto indisponível no estoque.");
                WaterInventory.Apply(db, stock, WaterInventory.Delivery, delivered, 0, actor, order: order.Id, step: eventId);
                if (delivered < separated)
                    WaterInventory.Apply(db, stock, WaterInventory.Return, separated - delivered, separated - delivered, actor,
                        "Saldo não entregue", order: order.Id, step: eventId);
                var request = Previous("pedidos");
                WaterVessels.RegisterDelivery(db, order, eventId, actor, Previous("produtos"), request, delivered, ReadInt(values, "cascos"));
                var unit = request.ContainsKey("preco_unitario") ? ReadMoney(request, "preco_unitario") : ReadMoney(Previous("produtos"), "preco");
                order.Amount = delivered * unit + ReadMoney(request, "taxa");
            }
            if (stage.Key == "receber")
            {
                if (!prior.Any(row => row.Stage == "entregas")) throw new InvalidData("Confirme a entrega antes de registrar o recebimento.");
                var terms = WorkshopReceivables.WaterTerms(order.Amount, values, WaterPricing.Today);
                values["vencimento"] = terms.DueOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
        }
        return true;
    }

    private Task<StockItem?> StockAsync(WorkOrder order, string code, CancellationToken ct) => db.Stock.SingleOrDefaultAsync(
        item => item.CompanyId == order.CompanyId && item.BranchId == order.BranchId && item.Code == code, ct);

    public static Dictionary<string,string> Parse(string json) => JsonSerializer.Deserialize<Dictionary<string,string>>(json) ?? [];

    private static string ValidateEvidence(string? evidence, string? signature, bool allowed, Dictionary<string, StageUpload>? files,
        FieldReportInput? field, SecurityStampedPhoto? stampedPhoto, string? fieldSubmission)
    {
        var hasFieldEvidence = !string.IsNullOrEmpty(evidence) || !string.IsNullOrEmpty(signature);
        if (!hasFieldEvidence && files is null && field is null && fieldSubmission is null) return "";
        if (hasFieldEvidence && (!allowed || !ValidImage(evidence, 3_000_000) || !ValidImage(signature, 300_000)))
            throw new InvalidData("Use evidências JPEG ou PNG compatíveis com o modo de campo.");
        var payload = new Dictionary<string, object?> { ["photo"] = evidence, ["signature"] = signature };
        if (files is not null) payload["files"] = files;
        if (field is not null) payload["field"] = field;
        if (fieldSubmission is not null) payload[FieldSubmissionKey] = fieldSubmission;
        if (stampedPhoto is not null)
        {
            payload["photo"] = StampSecurityPhoto(evidence!, stampedPhoto);
            payload[PhotoStampKey] = stampedPhoto;
        }
        return JsonSerializer.Serialize(payload, Json);
    }

    private static bool ValidImage(string? value, int max)
    {
        if (string.IsNullOrEmpty(value)) return true;
        var comma = value.IndexOf(',');
        if (value.Length > max || comma < 0 || (value[..comma] is not ("data:image/png;base64" or "data:image/jpeg;base64")))
            return false;
        var prefix = value.AsSpan(comma + 1);
        var buffer = new byte[max];
        return Convert.TryFromBase64Chars(prefix, buffer, out var count) && count > 8 &&
            (buffer.AsSpan(0, 8).SequenceEqual(new byte[] {137,80,78,71,13,10,26,10}) || (buffer[0] == 255 && buffer[1] == 216 && buffer[2] == 255));
    }
}
