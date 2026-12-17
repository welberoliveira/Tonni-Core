using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class OperationStageModel(WorkService work, CatalogService catalog, StageDocuments documents, Product product, ExtinguisherSchedule schedule,
    Access access, WorkshopReceivables receivables, ClimateInventory inventory, SstPrevention prevention, PestInventory pestStock,
    PestVisits pestVisits, PestRouting pestRouting, PestCommercial pestCommercial, WorkshopQuotes workshopQuotes,
    RentalDeliveries rentalDeliveries, LocalFormDrafts? drafts = null) : PageModel
{
    public Stage Stage { get; private set; } = null!;
    public Stage FormStage => Detail?.Next?.Key == Stage.Key ? Detail.Next : Stage;
    public WorkView? Detail { get; private set; }
    public IReadOnlyList<WorkSummary> Orders { get; private set; } = [];
    public IReadOnlyList<CatalogRow> Suggestions { get; private set; } = [];
    public string SuggestionField => catalog.Definition.Field;
    public string? Search { get; private set; }
    public bool Done { get; private set; }
    public int PageNumber { get; private set; }
    public const int PageSize = 25;
    public bool MayRegister => (Detail?.Next?.Key == Stage.Key && Detail.CanAdvance || IsRentalInspection && Detail?.RentalCustody?.CanInspect == true)
        && ExtinguisherRoute?.Status != ExtinguisherRouting.Planned && !WaitingWorkshopQuote
        && (RentalQuoteSource is null || RentalQuoteSource.Confirmed)
        && !(Stage.Key == "aceite" && Detail.SolarSource?.Proposal is { Registered: true })
        && !(IsSolarInstallation && Detail.SolarInstallation is { } tasks && (tasks.Count == 0 || tasks.Any(task => !task.Completed)))
        && (SolarConnection is null || SolarConnection.CanRegister)
        && (SolarHandover is null || SolarHandover.CanRegister)
        && !(Stage.Key == "projetos" && Detail.SolarSource is { Project: null, Acceptance.Confirmed: true });
    public bool IsSolarInstallation => product.Slug == "energia-solar" && Stage.Key == SolarEngineering.Installation;
    public bool ShowRentalAvailability => product.Slug == "locacao" && Stage.Key is "acervo" or "orcamentos" or "reservas" or "vistorias";
    public bool ShowRentalReminders => access.RentalModuleEnabled(RentalModules.Reminders);
    public bool IsRentalQuoteStage => product.Slug == "locacao" && Stage.Key == "orcamentos" && access.Unit.Can(Permission.Finance);
    public RentalStageSource? RentalQuoteSource { get; private set; }
    public RentalBookingStage? BookingSource { get; private set; }
    public bool IsRentalContract => product.Slug == "locacao" && Stage.Key == "contratos";
    public bool IsRentalHandoff => product.Slug == "locacao" && Stage.Key == RentalDeliveries.StageKey;
    public bool IsRentalReturn => product.Slug == "locacao" && Stage.Key == WorkService.RentalReturnStage;
    public bool IsRentalInspection => product.Slug == "locacao" && Stage.Key == WorkService.RentalInspectionStage;
    public bool IsRentalSettlement => product.Slug == "locacao" && Stage.Key == "receber";
    public bool ShowRentalCustody => product.Slug == "locacao" && (IsRentalReturn || IsRentalInspection || Stage.Key == "receber");
    public RentalIntakePreview? IntakePreview { get; private set; }
    public RentalInspectionPreview? InspectionPreview { get; private set; }
    public RentalHandoffPreview? HandoffPreview { get; private set; }
    public RentalSettlementPreview? RentalSettlement { get; private set; }
    public Guid? RentalDelivery { get; private set; }
    public bool MayScheduleRentalDelivery => RentalDelivery is null && HasRentalContract && rentalDeliveries.CanManage
        && Detail?.Next?.Key == RentalDeliveries.StageKey && Detail.RentalHandoff?.ReportedDay is null;
    public bool HasRentalContract => BookingSource is not null && Detail?.History.Any(row => row.Stage == "contratos" && !row.Held) == true;
    public bool ShowRentalDue => BookingSource is not null && Stage.Key is "contratos" or "saidas" or "devolucoes" or "vistorias" or "receber";
    public bool MayChangeRentalContract => HasRentalContract && access.Unit.Administrator && Detail is { Order.Archived: false, Order.Closed: null };
    public bool IsRentalReservation => product.Slug == "locacao" && Stage.Key == "reservas";
    public bool IsSolarTechnicalStage => product.Slug == "energia-solar" && Stage.Key is "homologacao" or "entrega";
    public bool IsSolarConnection => product.Slug == "energia-solar" && Stage.Key == SolarEngineering.ConnectionStage;
    public SolarConnectionStageContext? SolarConnection { get; private set; }
    public SolarHandoverStageContext? SolarHandover { get; private set; }
    public SolarTechnicalStageContext? SolarDocumentation { get; private set; }
    public bool MayViewDocuments => documents.HasStage(Stage.Key);
    public bool MayCompareSolar => access.Unit.Can(Permission.Finance) && access.SolarModuleEnabled(SolarPlanModules.Comparison);
    public string? Error { get; private set; }
    public Guid Operation { get; private set; } = Guid.NewGuid();
    public Dictionary<string, string?> Fields { get; private set; } = [];
    public bool IsWaterOrder => product.Slug == "agua-e-gas" && Stage.Key == "pedidos";
    public bool IsWaterSeparation => product.Slug == "agua-e-gas" && Stage.Key == "separacao";
    public bool IsWaterRouteStage => product.Slug == "agua-e-gas" && Stage.Key == "rotas";
    public bool MayScheduleWaterRetry => access.Unit.Administrator && Detail is { WaterDeliveryRoute: null, LastWaterFailure: not null, WaterDispatchBlock: not null };
    public bool MayOpenWaterDispatch => Detail?.WaterDeliveryRoute is { } route && (access.Unit.Administrator || route.Status != WaterDeliveryRouting.Planned);
    public WaterDispatchOrder? WaterSeparationOrder { get; private set; }
    public WaterSeparationPreview? SeparationPreview { get; private set; }
    public bool MayManageWaterPublicOrders => product.Slug == "agua-e-gas" && WaterPublicOrders.CanManage(access.Unit);
    public bool MaySimulateWaterRoute => (Stage.Key is "rotas" or "fechamento") && WaterRouteCosts.CanAccess(product, access.Unit);
    public bool MayOpenWaterSettlement => Stage.Key == "fechamento" && Detail?.WaterDeliveryRoute?.Status == WaterDeliveryRouting.Completed
        && WaterRouteSettlements.CanRead(product, access.Unit);
    public bool HasWaterOrderForSimulation => Detail?.History.Any(row => !row.Held && (row.Stage is "pedidos" or "entregas")) == true;
    public bool IsWaterReceipt => product.Slug == "agua-e-gas" && Stage.Key == "receber";
    public WaterReceiptPreview? WaterReceipt { get; private set; }
    public bool MayAddWaterAddress => WaterOrder?.HasPrices == true && Detail?.WaterPublicOrder is null && access.Unit.Can(Permission.Clients);
    [BindProperty(SupportsGet = true, Name = "rascunho")] public Guid? WaterDraft { get; set; }
    public IReadOnlyDictionary<string, StageUpload> DraftFiles { get; private set; } = new Dictionary<string, StageUpload>();
    public WaterOrderContext? WaterOrder { get; private set; }
    public WaterOrderPreview? WaterPreview { get; private set; }
    public string? WaterRouteAddress { get; private set; }
    public WorkshopReceipt? Workshop { get; private set; }
    public ExtinguisherRouteBinding? ExtinguisherRoute { get; private set; }
    public IReadOnlyList<WorkshopStockPreview>? StockPreview { get; private set; }
    public IReadOnlyList<ClimateConsumptionPreview>? ClimatePreview { get; private set; }
    public PestApplicationPreview? PestPreview { get; private set; }
    public PestVisit? ScheduledPestVisit { get; private set; }
    public PestRoutePosition? ScheduledPestRoute { get; private set; }
    public PestQuote? CommercialSource { get; private set; }
    public bool MayViewPestOpportunity => product.Slug == "dedetizacao" && Stage.Key == "oportunidades" && pestCommercial.MayManageOrders;
    public bool MayViewPestQuote => product.Slug == "dedetizacao" && Stage.Key is "oportunidades" or "orcamentos" or "contratos"
        && pestCommercial.MayReadQuotes;
    private IReadOnlyDictionary<string, string> CommercialFields => CommercialSource is { } quote
        ? PestCommercial.StageFields(Stage.Key, quote) : new Dictionary<string, string>();
    public bool ClimateExecution => product.Slug == "climatizacao" && Stage.Key == "ordens";
    public bool MayConsumeClimateStock => ClimateExecution && ClimatePermissions.CanConsumeStock(access.Unit);
    public string? ScheduledSerials { get; private set; }
    public decimal? ScheduledPrice { get; private set; }
    public WorkshopQuoteRow? WorkshopBudget { get; private set; }
    public bool IsWorkshopBudget => product.Slug == "extintores" && Stage.Key == WorkshopQuotes.Stage;
    public bool CanCreateWorkshopQuote => IsWorkshopBudget && workshopQuotes.MayManage && Detail?.Next?.Key == WorkshopQuotes.Stage;
    public bool WaitingWorkshopQuote => IsWorkshopBudget && (Detail?.Order.RequiresWorkshopQuote == true || WorkshopBudget is not null)
        && WorkshopBudget?.Status != WorkshopQuotes.Approved;
    private bool UsesWorkshopAmount => WorkshopBudget?.Status == WorkshopQuotes.Approved && Stage.Key is WorkshopQuotes.Stage or "cobranca";
    public bool WorkshopIntake => product.Slug == "extintores" && Stage.Key == "recebimentos";
    public bool DerivedBatch => Workshop is not null && Stage.Key == "lotes";
    public bool WorkshopService => Workshop is not null && Stage.Key == "recargas";
    public bool WorkshopSealStage => Workshop is not null && Stage.Key == "selos";
    public bool IsExtinguisherSealStage => product.Slug == "extintores" && Stage.Key == "selos";
    public bool MayViewReceivables => receivables.IsAvailable && Stage.Key == receivables.BillingStage && access.Unit.Can(Permission.Finance);
    public Guid? ReceivableId { get; private set; }
    public bool MayRegisterLegacy => MayViewReceivables && receivables.MayManage && receivables.MayReadOrders && ReceivableId is null
        && Detail?.Order is { Closed: not null, Amount: > 0 } && Detail.History.Any(entry => entry.Stage == receivables.BillingStage && !entry.Held);
    public decimal? PestApprovedAmount { get; private set; }
    public bool MayPlanRecharge => WorkshopService && access.Unit.Administrator && access.Unit.Can(Permission.Operations);
    public bool IsClimateAgenda => product.Slug == "climatizacao" && Stage.Key == "agenda";
    public bool MayViewPestMonitoring => product.Slug == "dedetizacao" && Stage.Key is "ordens" or "aplicacoes" or "retornos";
    public bool MayViewPestEquipment => product.Slug == "dedetizacao" && Stage.Key is "ordens" or "aplicacoes";
    public bool IsPestApplication => product.Slug == "dedetizacao" && Stage.Key == PestInventory.ApplicationStage;
    public bool UsesPestStock => IsPestApplication && Detail?.Order.UsesPestStock == true;
    public bool IsPestSchedule => product.Slug == "dedetizacao" && Stage.Key is "visitas" or "retornos";
    public bool MayOpenPestVisit => ScheduledPestVisit is { } visit && pestVisits.MayOpenVisit(visit);
    public bool MayBookPestVisit => IsPestSchedule && MayRegister && pestVisits.MayManage && ScheduledPestVisit is null;
    public bool IsClimateBilling => product.Slug == "climatizacao" && Stage.Key == "recebimentos" && access.Unit.Can(Permission.Finance);
    public bool MayScheduleClimateVisit => IsClimateAgenda && MayRegister && access.Unit.Administrator && Detail?.ClimateVisit is null && Detail?.ClimateRecord is null;
    public bool MayViewClimateReport => product.Slug == "climatizacao" && Stage.Key == "pmoc" && access.Unit.Can(Permission.Reports);
    public bool IsSstRiskStage => product.Slug == "sst" && Stage.Key == "inventario-riscos";
    public bool IsSstActionStage => product.Slug == "sst" && Stage.Key == "acoes";
    public bool IsSstClinicalStage => product.Slug == "sst" && Stage.Key == "clinica";
    public bool IsSstExamStage => product.Slug == "sst" && Stage.Key == "exames";
    public bool MayLinkExam => product.Slug == "sst" && Stage.Key is "exames" or "clinica" or "aso" && access.Unit.Can(Permission.Operations);
    public bool MayLinkEncounter => product.Slug == "sst" && Stage.Key is "clinica" or "aso" or "exames" && access.Unit.Can(Permission.Clinical);
    public bool MaySeeAccidentDrafts => product.Slug == "sst" && Stage.Key == "eventos-esocial" && access.Unit.Can(Permission.Clinical);
    public bool MaySeeEnvironmentalReports => product.Slug == "sst" && Stage.Key == "eventos-esocial" && SstArchive.CanUse(access.Unit);
    public IReadOnlyList<SstPreventionRow> RiskChoices { get; private set; } = [];
    private (string Key, string Value)[] ClimateFields => WorkService.ClimateFields(Stage.Key, Detail?.ClimateEquipment, Detail?.ClimateRoutine,
        Detail?.ClimateVisit, Detail?.ClimateRecord, Detail?.ClimateProcedure,
        Detail?.ClimateOpening?.Location ?? (Detail?.ClimateEquipment is null ? Detail?.ClimateQuote?.Location : null));
    private decimal? ClimateQuoteAmount => Stage.Key == "recebimentos" ? Detail?.ClimateQuote?.Amount : null;
    private (string Key, string Value)[] ExposureFields => SstStructure.StageFields(Stage.Key, Detail?.SstExposure);
    private (string Key, string Value)[] ClinicalFields => IsSstClinicalStage ? SstEncounters.StageFields(Detail?.SstEncounter) : [];
    private (string Key, string Value)[] ExamFields => IsSstExamStage ? SstExams.StageFields(Detail?.SstExam) : [];
    public bool HasSourceFields => ClimateFields.Length > 0 || ExposureFields.Length > 0 || ClinicalFields.Length > 0 || ExamFields.Length > 0
        || ScheduledPestVisit is not null || CommercialFields.Count > 0 || WaterRouteAddress is not null || WaterSeparationOrder is not null || ClimateQuoteAmount.HasValue;
    public bool IsSourceField(string key) => WorkService.SolarOriginField(Detail?.SolarSource, Stage.Key, key) is not null
        || RentalQuoteSource?.Fields.ContainsKey(key) == true
        || BookingSource?.Fields.ContainsKey(key) == true
        || IsRentalHandoff && Detail?.RentalHandoff is { } handoff
            && (key == "tipo" || handoff.ReportedDay.HasValue && key is "data" or "recebedor")
        || SolarConnection is { CanRegister: true } && key is "protocolo" or "resultado"
        || SolarHandover is { CanRegister: true } && key is "data" or "recebedor"
        || ClimateFields.Any(field => field.Key == key) || ExposureFields.Any(field => field.Key == key)
        || UsesWorkshopAmount && (key == "valor" || IsWorkshopBudget && key == "aceito")
        || ClimateQuoteAmount.HasValue && key == "valor"
        || WorkshopIntake && ExtinguisherRoute is { ConfirmedOn: null } && key == "ponto"
        || ClinicalFields.Any(field => field.Key == key) || ExamFields.Any(field => field.Key == key)
        || ScheduledPestVisit is not null && PestVisits.DateField(Stage.Key) == key
        || ScheduledPestRoute is not null && Stage.Key == "visitas" && key == "parada" || CommercialFields.ContainsKey(key)
        || WaterRouteAddress is not null && key == "endereco"
        || IsWaterRouteStage && Detail?.WaterDeliveryRoute is not null && key == "parada"
        || WaterSeparationOrder?.Quantity > 0 && key == "quantidade";
    public IEnumerable<Field> VisibleFields => (IsClimateBilling ? FormStage.Fields.Select(ClimateBillingMode.ConditionalDue) : FormStage.Fields)
        .Where(item => !item.Calculated && !(WorkshopIntake && item.Key == "extintor")
        && !(ClimateExecution && !MayConsumeClimateStock && item.Key == ClimateInventory.UsageField)
        && !(IsWaterOrder && item.Key is "endereco_pedido" or "modalidade" or "canal" or "pagamento_previsto")
        && !(WaterOrder?.HasPrices == true && item.Key == "taxa")
        && !(IsRentalReturn && Detail?.RentalCustody is not null && item.Key is "equipamentos_devolvidos" or "quantidade")
        && !(IsRentalInspection && item.Key is "equipamento" or "condicao" or "manutencao" or "liberado" or WorkService.RentalReturnOrigin)
        && !(IsRentalSettlement && item.Key == "acrescimo" && BookingSource?.Fields.ContainsKey("acrescimo") != true)
        && !(IsRentalSettlement && item.Key == RentalIndemnities.Confirmed)
        && !(DerivedBatch && (item.Key is "lote" or "quantidade")) && !(RiskChoices.Count > 0 && item.Key is "risco" or "controle"))
        .Select(item => (WorkshopIntake && item.Key is "equipamentos" or "origem" or "responsavel_entrada")
            || (IsRentalInspection && item.Key is "estado" or "destino") ? item with { Required = true }
            : BookingSource?.Fields.ContainsKey("acrescimo") == true ? item.Key switch
            {
                "valor" => item with { Label = "Valor original da locação" },
                "acrescimo" => item with { Label = "Prorrogações confirmadas" },
                _ => item
            } : item);

    public string? FieldValue(string key)
    {
        if (IsRentalHandoff && Detail?.RentalHandoff is { } handoff)
        {
            if (key == "tipo") return handoff.Type;
            if (handoff.ReportedDay is DateOnly day && key == "data") return day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            if (handoff.ReportedDay.HasValue && key == "recebedor") return handoff.ReportedReceiver;
        }
        if (RentalQuoteSource?.Fields.TryGetValue(key, out var bound) == true) return bound;
        if (BookingSource?.Fields.TryGetValue(key, out var booked) == true) return booked;
        if (SolarConnection is { CanRegister: true } connection)
        {
            if (key == "protocolo") return connection.Protocol;
            if (key == "resultado") return "Aprovado pela distribuidora";
        }
        if (SolarHandover is { CanRegister: true, Draft: { } handover })
        {
            if (key == "data") return handover.Day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            if (key == "recebedor") return handover.Recipient;
        }
        if (WorkService.SolarOriginField(Detail?.SolarSource, Stage.Key, key) is { } solar) return solar;
        if (ClimateQuoteAmount is decimal approved && key == "valor") return approved.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        if (UsesWorkshopAmount && key == "valor") return WorkshopBudget!.Total.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        if (UsesWorkshopAmount && IsWorkshopBudget && key == "aceito") return "true";
        if (WorkshopIntake && ExtinguisherRoute is { ConfirmedOn: null } workshopRoute)
        {
            if (key == "ponto") return workshopRoute.Address;
            if (key == "origem") return "Coleta externa";
        }
        if (CommercialFields.TryGetValue(key, out var commercial)) return commercial;
        if (WaterRouteAddress is not null && key == "endereco") return WaterRouteAddress;
        if (IsWaterRouteStage && key == "parada" && Detail?.WaterDeliveryRoute is { } waterRoute) return WorkService.WaterQuantityInput(waterRoute.Position);
        if (WaterSeparationOrder?.Quantity is > 0 && key == "quantidade") return WorkService.WaterQuantityInput(WaterSeparationOrder.Quantity);
        if (ScheduledPestVisit is { } visit && PestVisits.DateField(Stage.Key) == key)
            return PestVisitPageModel.Iso(ClimateAgenda.LocalDay(visit.Starts));
        if (ScheduledPestRoute is { } route && Stage.Key == "visitas" && key == "parada")
            return route.Position.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var climate = ClimateFields.FirstOrDefault(field => field.Key == key).Value;
        if (climate is not null) return climate;
        var exposure = ExposureFields.FirstOrDefault(field => field.Key == key).Value;
        if (exposure is not null) return exposure;
        var clinical = ClinicalFields.FirstOrDefault(field => field.Key == key).Value;
        if (clinical is not null) return clinical;
        var exam = ExamFields.FirstOrDefault(field => field.Key == key).Value;
        if (exam is not null) return exam;
        if (Fields.TryGetValue(key, out var supplied)) return supplied;
        if (IsClimateBilling && key == ClimateBillingMode.Field) return ClimateBillingMode.Individual;
        if (WorkService.SolarProposalEstimate(Detail?.SolarSource, Stage.Key, key) is { } estimate) return estimate;
        if (Detail?.SecurityQuote is { } quote)
        {
            if (Stage.Key == "unidades" && key == "local") return quote.Site;
            if (Stage.Key == "unidades" && key == "ponto") return string.IsNullOrWhiteSpace(quote.Reference) ? quote.Address : quote.Reference;
            if (Stage.Key == "equipamentos" && quote.Equipment.Count == 1)
            {
                if (key == "equipamento") return quote.Equipment[0].Name;
                if (key == "tipo") return quote.Equipment[0].Kind;
            }
        }
        if (Detail?.WaterPublicOrder is { } request)
        {
            if (Stage.Key == "produtos" && key == "produto") return request.ProductCode;
            if (IsWaterOrder)
            {
                var confirmed = key switch
                {
                    "quantidade" => request.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "endereco_pedido" => request.Address.ToString("D"), "modalidade" => request.Mode,
                    "canal" => WaterPublicOrders.Channel, "pagamento_previsto" => request.Payment, _ => null
                };
                if (confirmed is not null) return confirmed;
            }
        }
        var recorded = WorkService.RecordedVisitDefaults(Stage.Key, Detail?.ClimateRecord).FirstOrDefault(field => field.Key == key).Value;
        return recorded ?? (key switch
    {
        "data" when WorkshopIntake => Ui.DateOnlyLocal(DateTimeOffset.UtcNow),
        "equipamentos" when WorkshopIntake => ScheduledSerials,
        "valor" when ScheduledPrice.HasValue => ScheduledPrice.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
        "valor" when PestApprovedAmount.HasValue => PestApprovedAmount.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
        PestInventory.ApplicationDay when UsesPestStock => PestInspectionPageModel.Iso(PestMonitoring.Today),
        "entrada_lote" when DerivedBatch => Workshop!.ReceivedOn.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        "responsavel_lote" when DerivedBatch => Workshop!.Receiver,
        "visita" when Stage.Key == "agenda" && Detail?.ClimateRoutine is { } routine => routine.PlannedDay.ToString("yyyy-MM-dd"),
        "produto" when Stage.Key == "produtos" && Detail?.WaterSupply is { } contract => contract.ProductCode,
        "quantidade" when IsWaterOrder && Detail?.WaterSupply is { } contract => contract.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture),
        "separador" when IsWaterSeparation => access.User.Name,
        _ => null
        });
    }

    public async Task OnGetAsync(string etapa, Guid? id, string? q, bool registradas, int? p, Guid? endereco, CancellationToken ct)
    {
        Stage = await work.FindStageAsync(etapa, ct);
        Search = q;
        Done = registradas;
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        if (id.HasValue)
        {
            await LoadAsync(id.Value, ct);
            if (IsWaterOrder && MayRegister)
            {
                if (WaterDraft.HasValue)
                {
                    var draft = ReadWaterDraft(id.Value, Detail!.Order.Version);
                    if (draft is not null)
                    {
                        Fields = new(draft.Values);
                        DraftFiles = draft.Files;
                        Operation = draft.Operation;
                    }
                    else
                    {
                        WaterDraft = null;
                        Error = "O rascunho expirou ou a ordem mudou. Confira os dados antes de registrar.";
                    }
                }
                if (endereco.HasValue)
                {
                    if (!MayAddWaterAddress || WaterOrder!.Addresses.All(row => row.Id != endereco.Value))
                        throw new MissingRecord();
                    Fields["endereco_pedido"] = endereco.Value.ToString("D");
                }
            }
        }
        else Orders = await work.StageOrdersAsync(Stage, Done, Search, (PageNumber - 1) * PageSize, PageSize, ct);
    }

    public async Task<IActionResult> OnPostNovoEnderecoAsync([FromRoute] string etapa, [FromRoute] Guid id, int version, Guid operation, CancellationToken ct)
    {
        if (product.Slug != "agua-e-gas" || etapa != "pedidos") throw new MissingRecord();
        Stage = await work.FindStageAsync(etapa, ct);
        await LoadAsync(id, ct, false);
        if (!MayRegister || !MayAddWaterAddress) throw new AccessDenied();
        var form = await Request.ReadFormAsync(ct);
        Fields = StageForm.Values(form);
        Operation = operation;
        try
        {
            if (Detail!.Order.Version != version) throw new ConcurrentEdit();
            var client = await work.WaterAddressClientAsync(id, false, ct);
            await CaptureWaterDraftAsync(id, version, form, ct);
            return LocalRedirect(QueryHelpers.AddQueryString($"{Request.PathBase}/enderecos/novo", new Dictionary<string, string?>
            {
                ["cliente"] = client.ToString("D"), ["ordem"] = id.ToString("D"), ["rascunho"] = WaterDraft?.ToString("D")
            }));
        }
        catch (Tonni.Application.InvalidData error) { return await ReviewAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ReviewAsync(id, error.Message, 409, ct); }
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] string etapa, [FromRoute] Guid id, int version, Guid operation, string? cotacao, CancellationToken ct)
    {
        Stage = await work.FindStageAsync(etapa, ct);
        var form = await Request.ReadFormAsync(ct);
        Fields = StageForm.Values(form);
        Operation = operation;
        try
        {
            if (WorkshopIntake && string.IsNullOrWhiteSpace(Fields.GetValueOrDefault("equipamentos")))
                throw new Tonni.Application.InvalidData("Informe os números de série recebidos, um por linha.");
            var securityPhoto = product.Slug == "seguranca" && Stage.FieldWork;
            var photo = securityPhoto ? await StageForm.SecurityPhotoAsync(form, ct) : (null, null);
            var evidence = ClimateExecution ? await StageForm.OrderPhotoAsync(form, ct) : photo.Item1;
            var signature = ClimateExecution ? form[StageForm.CustomerSignature].ToString() : null;
            var signing = ClimateExecution ? StageForm.ClimateSigner(form) : null;
            var files = IsWaterOrder
                ? await WaterUploadsAsync(id, version, form, ct)
                : await StageForm.FilesAsync(form.Files, ct, product.Slug == "extintores" && Stage.Key == "inspecoes" ? 65 : 15,
                    securityPhoto || ClimateExecution ? StageForm.OrderPhoto : null);
            var result = await work.AdvanceAsync(id, new WorkAction(Operation, version, Stage.Key, Fields, evidence, signature, files,
                FieldReport: signing, PricingQuote: cotacao, PhotoLocation: photo.Item2), false, ct);
            TempData["RegistroSalvo"] = result.Held ? "A condição da transição manteve a ordem nesta etapa."
                : result.AwaitingApproval ? "Etapa encaminhada para aprovação." : "Etapa registrada.";
            return RedirectToPage(new { etapa, id });
        }
        catch (Tonni.Application.InvalidData error) { return await ReviewAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ReviewAsync(id, error.Message, 409, ct); }
    }

    public async Task<IActionResult> OnPostPreverAsync([FromRoute] string etapa, [FromRoute] Guid id, Guid operation, int version, CancellationToken ct)
    {
        Stage = await work.FindStageAsync(etapa, ct);
        var workshop = product.Slug == "extintores" && Stage.Key == "recargas";
        if (!workshop && !ClimateExecution && !IsPestApplication && !IsWaterOrder && !IsWaterReceipt && !IsWaterSeparation && !IsRentalHandoff
            && !IsRentalReturn && !IsRentalInspection && !IsRentalSettlement)
            return NotFound();
        var form = await Request.ReadFormAsync(ct);
        Fields = StageForm.Values(form);
        Operation = operation;
        try
        {
            await LoadAsync(id, ct, false);
            if (!MayRegister) throw new AccessDenied();
            if (IsRentalHandoff) HandoffPreview = await work.PreviewRentalHandoffAsync(id, version, Fields, ct);
            else if (IsRentalReturn) IntakePreview = await work.PreviewRentalIntakeAsync(id, version, Fields, ct);
            else if (IsRentalInspection) InspectionPreview = await work.PreviewRentalInspectionAsync(id, version, Fields, ct);
            else if (IsRentalSettlement) RentalSettlement = await work.PreviewRentalSettlementAsync(id, version, Fields, ct);
            else if (IsWaterOrder)
            {
                if (Detail!.Order.Version != version) throw new ConcurrentEdit();
                if (form.Files.Count > 0 || form["descartar_anexo"].Count > 0)
                    await CaptureWaterDraftAsync(id, version, form, ct);
                else if (WaterDraft.HasValue) await WaterUploadsAsync(id, version, form, ct);
                WaterPreview = await work.PreviewWaterOrderAsync(id, version, Fields, ct);
            }
            else if (IsWaterReceipt) WaterReceipt = await work.PreviewWaterReceiptAsync(id, version, Fields, ct);
            else if (IsWaterSeparation) SeparationPreview = await work.PreviewWaterSeparationAsync(id, version,
                int.TryParse(Fields.GetValueOrDefault("quantidade"), out var quantity) ? quantity : 0, Fields.GetValueOrDefault("separador"), ct);
            else if (ClimateExecution) ClimatePreview = await inventory.PreviewAsync(id, Fields.GetValueOrDefault(ClimateInventory.UsageField), ct);
            else if (IsPestApplication) PestPreview = await pestStock.PreviewApplicationAsync(id, Fields.GetValueOrDefault("lote"),
                Fields.GetValueOrDefault(PestInventory.PointCode), Fields.GetValueOrDefault("quantidade"), Fields.GetValueOrDefault(PestInventory.ApplicationDay), ct);
            else StockPreview = await work.PreviewWorkshopUsageAsync(id, Fields, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return await ReviewAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ReviewAsync(id, error.Message, 409, ct); }
    }

    private async Task CaptureWaterDraftAsync(Guid id, int version, IFormCollection form, CancellationToken ct)
    {
        var files = await WaterUploadsAsync(id, version, form, ct);
        var size = 1024L + 2L * (Fields.Sum(row => row.Key.Length + (row.Value?.Length ?? 0))
            + files.Sum(row => row.Key.Length + row.Value.Name.Length + row.Value.Content.Length));
        WaterDraft = drafts!.Save(access, new WaterOrderDraft(id, version, Operation, new(Fields), files), size);
        DraftFiles = files;
    }

    private WaterOrderDraft? ReadWaterDraft(Guid id, int version) =>
        drafts!.Read<WaterOrderDraft>(access, WaterDraft) is { } draft && draft.Order == id && draft.Version == version ? draft : null;

    private async Task<Dictionary<string, StageUpload>> WaterUploadsAsync(Guid id, int version, IFormCollection form, CancellationToken ct)
    {
        var prior = ReadWaterDraft(id, version);
        if (WaterDraft.HasValue && prior is null)
        {
            WaterDraft = null;
            throw new Tonni.Application.InvalidData("O rascunho expirou ou a ordem mudou. Confira os dados e anexe novamente os arquivos.");
        }
        var files = prior is not null ? new Dictionary<string, StageUpload>(prior.Files) : new();
        foreach (var name in form["descartar_anexo"]) if (name is not null) files.Remove(name);
        if (await StageForm.FilesAsync(form.Files, ct) is { } uploaded)
            foreach (var (name, file) in uploaded) files[name] = file;
        if (files.Count > 15 || files.Values.Sum(row => row.Content.Length / 4L * 3 - (row.Content.EndsWith("==") ? 2 : row.Content.EndsWith('=') ? 1 : 0))
            > WorkService.StageUploadLimit)
            throw new Tonni.Application.InvalidData("Envie até 3 MB de arquivos por etapa.");
        DraftFiles = files;
        return files;
    }

    private async Task LoadAsync(Guid id, CancellationToken ct, bool audit = true)
    {
        Detail = await work.GetAsync(id, audit, ct);
        Stage = Detail.StageDefinitions?.GetValueOrDefault(Stage.Key) ?? throw new MissingRecord();
        if (product.Slug == "locacao")
        {
            RentalQuoteSource = await work.RentalStageAsync(id, Stage.Key, ct);
            BookingSource = await work.BookingStageAsync(id, Stage.Key, ct);
            if (Stage.Key is "contratos" or RentalDeliveries.StageKey or "devolucoes")
                RentalDelivery = await rentalDeliveries.FindForOrderAsync(id, ct);
        }
        if (IsSolarTechnicalStage) SolarDocumentation = await work.SolarTechnicalStageAsync(id, ct);
        if (IsSolarConnection) SolarConnection = await work.SolarConnectionStageAsync(id, ct);
        if (product.Slug == "energia-solar" && Stage.Key == SolarEngineering.DeliveryStage)
            SolarHandover = await work.SolarHandoverStageAsync(id, ct);
        if (product.Slug == "extintores" && Stage.Key is WorkshopQuotes.Stage or "cobranca" && WorkshopQuotes.CanRead(access.Unit))
            WorkshopBudget = await workshopQuotes.ForOrderAsync(id, ct);
        ExtinguisherRoute = await work.ExtinguisherRouteForStageAsync(id, Stage.Key, ct);
        if (MayRegister && IsWaterOrder) WaterOrder = await work.WaterOrderContextAsync(id, ct);
        if (IsWaterSeparation) WaterSeparationOrder = await work.WaterDispatchOrderAsync(id, ct);
        if (MayRegister && IsWaterRouteStage) WaterRouteAddress = Detail.WaterDeliveryRoute?.Address ?? await work.WaterRouteAddressAsync(id, ct);
        if (product.Slug == "dedetizacao" && Stage.Key is "oportunidades" or "orcamentos" or "contratos")
            CommercialSource = await pestCommercial.SourceAsync(id, ct);
        if (MayViewReceivables) ReceivableId = await receivables.FindByOrderAsync(id, ct);
        if (product.Slug == "dedetizacao" && MayViewReceivables && MayRegister)
            PestApprovedAmount = (await pestCommercial.SourceAsync(id, ct))?.Amount;
        if (IsPestSchedule) ScheduledPestVisit = await pestVisits.ScheduleForAsync(Detail.Order, Stage.Key, ct);
        if (ScheduledPestVisit is { } scheduledVisit && MayOpenPestVisit)
            ScheduledPestRoute = await pestRouting.ForVisitAsync(scheduledVisit, ct);
        if (MayRegister && IsSstRiskStage && Detail.SstExposure is { } exposure)
            RiskChoices = await prevention.OrderRisksAsync(exposure.GroupId, ct);
        if (product.Slug == "extintores" && (Stage.Key is "recebimentos" or "lotes" or "inspecoes" or "recargas" or "selos" or "certificados" or "expedicao"))
            Workshop = await work.WorkshopAsync(id, ct);
        if (MayRegister && WorkshopIntake)
            ScheduledSerials = string.Join('\n', (await schedule.ForOrderAsync(id, ct)).Select(row => row.Serial).OfType<string>().Distinct());
        if (MayRegister && IsWorkshopBudget && WorkshopBudget is null)
            ScheduledPrice = await work.ScheduledRechargePriceAsync(id, ct);
        if (MayRegister && Stage.Key == catalog.Definition.Stage && !WorkshopIntake && !UsesPestStock && ExposureFields.Length == 0 && Detail.SolarSource is null
            && (product.Slug != "climatizacao" || ClimatePermissions.CanReadAssets(access.Unit)))
            Suggestions = await catalog.ListAsync(null, false, 0, 100, ct);
    }

    public async Task<IActionResult> OnPostReceberOrdemAsync([FromRoute] string etapa, [FromRoute] Guid id, CancellationToken ct)
    {
        if (product.Slug is not ("extintores" or "dedetizacao" or "locacao") || etapa != receivables.BillingStage) return NotFound();
        Stage = await work.FindStageAsync(etapa, ct);
        try
        {
            var saved = await receivables.RegisterLegacyOrderAsync(id, ct);
            TempData["RegistroSalvo"] = "Cobrança vinculada à ordem.";
            return LocalRedirect($"{Request.PathBase}/contas-a-receber/{saved:D}");
        }
        catch (Tonni.Application.InvalidData error) { return await ReviewAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ReviewAsync(id, error.Message, 409, ct); }
    }

    private async Task<IActionResult> ReviewAsync(Guid id, string message, int status, CancellationToken ct)
    {
        await LoadAsync(id, ct, false);
        Error = message;
        Response.StatusCode = status;
        return Page();
    }
}
