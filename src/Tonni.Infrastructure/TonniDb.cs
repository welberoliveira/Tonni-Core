using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using System.Text.Json;
using Tonni.Modules;

namespace Tonni.Infrastructure;

public sealed class TonniDb(DbContextOptions<TonniDb> options, Product product) : DbContext(options)
{
    public string Prefix => product.TablePrefix;
    public string ProductSlug => product.Slug;
    internal Guid ActorId { get; set; }
    internal Guid CompanyId { get; set; }
    internal Guid? ClinicalBranch { get; set; }
    internal Guid[] BranchIds { get; set; } = [];
    internal bool SupportAgent { get; set; }
    internal string VerifiedEmail { get; set; } = "";
    internal string Issuer { get; set; } = "";
    internal string Subject { get; set; } = "";
    internal string InvitationHash { get; set; } = "";

    public string Table(string name) => Prefix + name;

    public static DbContextOptionsBuilder UseTonniMySql(DbContextOptionsBuilder options, string connection) =>
        options.UseMySQL(connection).ReplaceService<IModelCacheKeyFactory, ProductModelCacheKey>();

    protected override void ConfigureConventions(ModelConfigurationBuilder conventions)
        => conventions.Properties<DateTimeOffset>().HaveConversion<UtcDateTime>().HaveColumnType("datetime(6)");

    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<ExpansionRecord> ExpansionRecords => Set<ExpansionRecord>();
    public DbSet<ExpansionEvent> ExpansionEvents => Set<ExpansionEvent>();
    public DbSet<ExpansionFile> ExpansionFiles => Set<ExpansionFile>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<CompanyAppearance> CompanyAppearances => Set<CompanyAppearance>();
    public DbSet<WorkshopDocumentIdentity> WorkshopDocumentIdentities => Set<WorkshopDocumentIdentity>();
    public DbSet<WaterDocumentBrandRevision> WaterDocumentBrandRevisions => Set<WaterDocumentBrandRevision>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<InvitationUnit> InvitationUnits => Set<InvitationUnit>();
    public DbSet<PermissionProfile> PermissionProfiles => Set<PermissionProfile>();
    public DbSet<TeamAccessModel> TeamAccessModels => Set<TeamAccessModel>();
    public DbSet<TeamInvitationModel> TeamInvitationModels => Set<TeamInvitationModel>();
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<ClientUnit> ClientUnits => Set<ClientUnit>();
    public DbSet<ClientContact> ClientContacts => Set<ClientContact>();
    public DbSet<ClientAddress> ClientAddresses => Set<ClientAddress>();
    public DbSet<WorkOrder> Orders => Set<WorkOrder>();
    public DbSet<WorkEvent> WorkEvents => Set<WorkEvent>();
    public DbSet<WorkApproval> WorkApprovals => Set<WorkApproval>();
    public DbSet<WorkflowSettings> Workflows => Set<WorkflowSettings>();
    public DbSet<DocumentTemplate> DocumentTemplates => Set<DocumentTemplate>();
    public DbSet<DocumentRevision> DocumentRevisions => Set<DocumentRevision>();
    public DbSet<IssuedStageDocument> IssuedStageDocuments => Set<IssuedStageDocument>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<RentalMaintenance> RentalMaintenance => Set<RentalMaintenance>();
    public DbSet<RentalAssetProfile> RentalAssetProfiles => Set<RentalAssetProfile>();
    public DbSet<RentalAssetCategory> RentalAssetCategories => Set<RentalAssetCategory>();
    public DbSet<RentalLocation> RentalLocations => Set<RentalLocation>();
    public DbSet<DirectoryImportBatch> DirectoryImportBatches => Set<DirectoryImportBatch>();
    public DbSet<RentalReportSchedule> RentalReportSchedules => Set<RentalReportSchedule>();
    public DbSet<RentalReportFavorite> RentalReportFavorites => Set<RentalReportFavorite>();
    public DbSet<RentalModuleSetting> RentalModuleSettings => Set<RentalModuleSetting>();
    public DbSet<RentalCalendarSettings> RentalCalendars => Set<RentalCalendarSettings>();
    public DbSet<RentalCalendarItem> RentalCalendarItems => Set<RentalCalendarItem>();
    public DbSet<RentalPlan> RentalPlans => Set<RentalPlan>();
    public DbSet<RentalPlanInvoice> RentalPlanInvoices => Set<RentalPlanInvoice>();
    public DbSet<RentalPlanPayment> RentalPlanPayments => Set<RentalPlanPayment>();
    public DbSet<RentalReportOccurrence> RentalReportOccurrences => Set<RentalReportOccurrence>();
    public DbSet<RentalRate> RentalRates => Set<RentalRate>();
    public DbSet<RentalQuote> RentalQuotes => Set<RentalQuote>();
    public DbSet<RentalBooking> RentalBookings => Set<RentalBooking>();
    public DbSet<RentalBookingItem> RentalBookingItems => Set<RentalBookingItem>();
    public DbSet<RentalAmendment> RentalAmendments => Set<RentalAmendment>();
    public DbSet<RentalDelivery> RentalDeliveries => Set<RentalDelivery>();
    public DbSet<RentalReturnedUnit> RentalReturnedUnits => Set<RentalReturnedUnit>();
    public DbSet<RentalPurchase> RentalPurchases => Set<RentalPurchase>();
    public DbSet<RentalPurchaseLine> RentalPurchaseLines => Set<RentalPurchaseLine>();
    public DbSet<RentalPurchaseReceipt> RentalPurchaseReceipts => Set<RentalPurchaseReceipt>();
    public DbSet<RentalPurchasedAsset> RentalPurchasedAssets => Set<RentalPurchasedAsset>();
    public DbSet<RentalClientDocument> RentalClientDocuments => Set<RentalClientDocument>();
    public DbSet<RentalReminder> RentalReminders => Set<RentalReminder>();
    public DbSet<RentalDailyReminderSettings> RentalDailyReminderSettings => Set<RentalDailyReminderSettings>();
    public DbSet<RentalClosureRequest> RentalClosureRequests => Set<RentalClosureRequest>();
    public DbSet<RentalPublication> RentalPublications => Set<RentalPublication>();
    public DbSet<RentalStorefront> RentalStorefronts => Set<RentalStorefront>();
    public DbSet<RentalPublishedEquipment> RentalPublishedEquipment => Set<RentalPublishedEquipment>();
    public DbSet<RentalPublicRequest> RentalPublicRequests => Set<RentalPublicRequest>();
    public DbSet<StockItem> Stock => Set<StockItem>();
    public DbSet<WaterProductProfile> WaterProductProfiles => Set<WaterProductProfile>();
    public DbSet<ReceivablePixSettings> ReceivablePixSettings => Set<ReceivablePixSettings>();
    public DbSet<ReceivablePixCharge> ReceivablePixCharges => Set<ReceivablePixCharge>();
    public DbSet<WaterPrice> WaterPrices => Set<WaterPrice>();
    public DbSet<WaterStockMovement> WaterMovements => Set<WaterStockMovement>();
    public DbSet<WaterStockCost> WaterStockCosts => Set<WaterStockCost>();
    public DbSet<WaterSupplier> WaterSuppliers => Set<WaterSupplier>();
    public DbSet<WaterPurchase> WaterPurchases => Set<WaterPurchase>();
    public DbSet<WaterVesselType> WaterVesselTypes => Set<WaterVesselType>();
    public DbSet<WaterVesselProduct> WaterVesselProducts => Set<WaterVesselProduct>();
    public DbSet<WaterVesselMovement> WaterVesselMovements => Set<WaterVesselMovement>();
    public DbSet<WaterVesselLoan> WaterVesselLoans => Set<WaterVesselLoan>();
    public DbSet<WaterSupplyContract> WaterSupplyContracts => Set<WaterSupplyContract>();
    public DbSet<WaterSupplyQuote> WaterSupplyQuotes => Set<WaterSupplyQuote>();
    public DbSet<WaterDocumentDelivery> WaterDocumentDeliveries => Set<WaterDocumentDelivery>();
    public DbSet<WaterSupplyOrder> WaterSupplyOrders => Set<WaterSupplyOrder>();
    public DbSet<WaterSupplyCharge> WaterSupplyCharges => Set<WaterSupplyCharge>();
    public DbSet<FiscalDraft> FiscalDrafts => Set<FiscalDraft>();
    public DbSet<FiscalAttempt> FiscalAttempts => Set<FiscalAttempt>();
    public DbSet<WaterCounterSale> WaterCounterSales => Set<WaterCounterSale>();
    public DbSet<WaterPublicLink> WaterPublicLinks => Set<WaterPublicLink>();
    public DbSet<WaterPublicLinkProduct> WaterPublicLinkProducts => Set<WaterPublicLinkProduct>();
    public DbSet<WaterPublicRequest> WaterPublicRequests => Set<WaterPublicRequest>();
    public DbSet<WaterDeliveryRoute> WaterDeliveryRoutes => Set<WaterDeliveryRoute>();
    public DbSet<WaterDeliveryStop> WaterDeliveryStops => Set<WaterDeliveryStop>();
    public DbSet<WaterRouteSettlement> WaterRouteSettlements => Set<WaterRouteSettlement>();
    public DbSet<CatalogItem> Catalog => Set<CatalogItem>();
    public DbSet<ClimatePlace> ClimatePlaces => Set<ClimatePlace>();
    public DbSet<ClimateRoom> ClimateRooms => Set<ClimateRoom>();
    public DbSet<ClimateModel> ClimateModels => Set<ClimateModel>();
    public DbSet<ClimateModelFavorite> ClimateModelFavorites => Set<ClimateModelFavorite>();
    public DbSet<ClimateReference> ClimateReferences => Set<ClimateReference>();
    public DbSet<ClimateEquipment> ClimateEquipment => Set<ClimateEquipment>();
    public DbSet<ClimateAssetImport> ClimateAssetImports => Set<ClimateAssetImport>();
    public DbSet<ClimateOrderEquipment> ClimateOrderEquipment => Set<ClimateOrderEquipment>();
    public DbSet<ClimateContract> ClimateContracts => Set<ClimateContract>();
    public DbSet<ClimateContractRenewal> ClimateContractRenewals => Set<ClimateContractRenewal>();
    public DbSet<ClimateRenewalSignature> ClimateRenewalSignatures => Set<ClimateRenewalSignature>();
    public DbSet<ClimateContractAsset> ClimateContractAssets => Set<ClimateContractAsset>();
    public DbSet<ClimateMaintenancePlan> ClimateMaintenancePlans => Set<ClimateMaintenancePlan>();
    public DbSet<ClimateMaintenancePlanRevision> ClimateMaintenancePlanRevisions => Set<ClimateMaintenancePlanRevision>();
    public DbSet<ClimateMaintenanceApplication> ClimateMaintenanceApplications => Set<ClimateMaintenanceApplication>();
    public DbSet<ClimateMeterReading> ClimateMeterReadings => Set<ClimateMeterReading>();
    public DbSet<ClimateSiteMaintenanceEdition> ClimateSiteMaintenanceEditions => Set<ClimateSiteMaintenanceEdition>();
    public DbSet<ClimateSitePmoc> ClimateSitePmocs => Set<ClimateSitePmoc>();
    public DbSet<ClimateSitePmocEdition> ClimateSitePmocEditions => Set<ClimateSitePmocEdition>();
    public DbSet<ClimateRoutine> ClimateRoutines => Set<ClimateRoutine>();
    public DbSet<ClimateProcedure> ClimateProcedures => Set<ClimateProcedure>();
    public DbSet<ClimateOpportunity> ClimateOpportunities => Set<ClimateOpportunity>();
    public DbSet<ClimateQuote> ClimateQuotes => Set<ClimateQuote>();
    public DbSet<ClimateQuotePaymentSettings> ClimateQuotePayments => Set<ClimateQuotePaymentSettings>();
    public DbSet<ClimateQuotePaymentAudit> ClimateQuotePaymentAudits => Set<ClimateQuotePaymentAudit>();
    public DbSet<ClimateQuoteEvent> ClimateQuoteEvents => Set<ClimateQuoteEvent>();
    public DbSet<ClimatePortalLink> ClimatePortalLinks => Set<ClimatePortalLink>();
    public DbSet<ClimateCustomerAccess> ClimateCustomerAccesses => Set<ClimateCustomerAccess>();
    public DbSet<ClimateCustomerSession> ClimateCustomerSessions => Set<ClimateCustomerSession>();
    public DbSet<ClimateFeedbackSettings> ClimateFeedbackSettings => Set<ClimateFeedbackSettings>();
    public DbSet<ClimateFeedbackInvitation> ClimateFeedbackInvitations => Set<ClimateFeedbackInvitation>();
    public DbSet<ClimateFeedbackWindow> ClimateFeedbackWindows => Set<ClimateFeedbackWindow>();
    public DbSet<ClimateQrLink> ClimateQrLinks => Set<ClimateQrLink>();
    public DbSet<ClimateQrRequest> ClimateQrRequests => Set<ClimateQrRequest>();
    public DbSet<ClimateBoard> ClimateBoards => Set<ClimateBoard>();
    public DbSet<ClimateMonitoringSubscription> ClimateMonitoringSubscriptions => Set<ClimateMonitoringSubscription>();
    public DbSet<ClimateMonitoringSubscriptionPoint> ClimateMonitoringSubscriptionPoints => Set<ClimateMonitoringSubscriptionPoint>();
    public DbSet<ClimateMonitoringInvoice> ClimateMonitoringInvoices => Set<ClimateMonitoringInvoice>();
    public DbSet<ClimateSensor> ClimateSensors => Set<ClimateSensor>();
    public DbSet<ClimateSitradConnection> ClimateSitradConnections => Set<ClimateSitradConnection>();
    public DbSet<ClimateSitradPoint> ClimateSitradPoints => Set<ClimateSitradPoint>();
    public DbSet<ClimateReading> ClimateReadings => Set<ClimateReading>();
    public DbSet<ClimateAlarmRule> ClimateAlarmRules => Set<ClimateAlarmRule>();
    public DbSet<ClimateAlarm> ClimateAlarms => Set<ClimateAlarm>();
    public DbSet<FiscalIssuer> FiscalIssuers => Set<FiscalIssuer>();
    public DbSet<ClimateFiscalRules> ClimateFiscalRules => Set<ClimateFiscalRules>();
    public DbSet<ClimateDpsSeries> ClimateDpsSeries => Set<ClimateDpsSeries>();
    public DbSet<NfseSubmission> NfseSubmissions => Set<NfseSubmission>();
    public DbSet<NfeSubmission> NfeSubmissions => Set<NfeSubmission>();
    public DbSet<NfeInvalidation> NfeInvalidations => Set<NfeInvalidation>();
    public DbSet<ClimateProcedureRevision> ClimateProcedureRevisions => Set<ClimateProcedureRevision>();
    public DbSet<ClimateOrderProcedure> ClimateOrderProcedures => Set<ClimateOrderProcedure>();
    public DbSet<ClimateRoutineRun> ClimateRoutineRuns => Set<ClimateRoutineRun>();
    public DbSet<ClimateVisit> ClimateVisits => Set<ClimateVisit>();
    public DbSet<ClimateServiceVisit> ClimateServiceVisits => Set<ClimateServiceVisit>();
    public DbSet<ClimateServiceVisitOrder> ClimateServiceVisitOrders => Set<ClimateServiceVisitOrder>();
    public DbSet<ClimateBill> ClimateBills => Set<ClimateBill>();
    public DbSet<ClimateClosing> ClimateClosings => Set<ClimateClosing>();
    public DbSet<ClimateClosingOrder> ClimateClosingOrders => Set<ClimateClosingOrder>();
    public DbSet<ClimateBillRecurrence> ClimateBillRecurrences => Set<ClimateBillRecurrence>();
    public DbSet<ClimateSettlement> ClimateSettlements => Set<ClimateSettlement>();
    public DbSet<ClimateCashAccount> ClimateCashAccounts => Set<ClimateCashAccount>();
    public DbSet<ClimateFinancialCategory> ClimateFinancialCategories => Set<ClimateFinancialCategory>();
    public DbSet<ClimateSupplier> ClimateSuppliers => Set<ClimateSupplier>();
    public DbSet<ClimateCostCenter> ClimateCostCenters => Set<ClimateCostCenter>();
    public DbSet<ClimateCompanyProfile> ClimateCompanyProfiles => Set<ClimateCompanyProfile>();
    public DbSet<ClimateOwnAccount> ClimateOwnAccounts => Set<ClimateOwnAccount>();
    public DbSet<ClimateHardwareOffer> ClimateHardwareOffers => Set<ClimateHardwareOffer>();
    public DbSet<ClimateHardwareOfferRevision> ClimateHardwareOfferRevisions => Set<ClimateHardwareOfferRevision>();
    public DbSet<ClimateHardwareOrder> ClimateHardwareOrders => Set<ClimateHardwareOrder>();
    public DbSet<ClimateHardwareLine> ClimateHardwareLines => Set<ClimateHardwareLine>();
    public DbSet<ClimateHardwareEvent> ClimateHardwareEvents => Set<ClimateHardwareEvent>();
    public DbSet<ClimateTechnician> ClimateTechnicians => Set<ClimateTechnician>();
    public DbSet<ClimateCatalogService> ClimateCatalogServices => Set<ClimateCatalogService>();
    public DbSet<ClimatePeriodReport> ClimatePeriodReports => Set<ClimatePeriodReport>();
    public DbSet<ClimatePeriodReportOrder> ClimatePeriodReportOrders => Set<ClimatePeriodReportOrder>();
    public DbSet<ClimateWarranty> ClimateWarranties => Set<ClimateWarranty>();
    public DbSet<ClimateWarrantyPolicy> ClimateWarrantyPolicies => Set<ClimateWarrantyPolicy>();
    public DbSet<ClimateRecordedVisit> ClimateRecordedVisits => Set<ClimateRecordedVisit>();
    public DbSet<ClimateRecordedVisitBatch> ClimateRecordedVisitBatches => Set<ClimateRecordedVisitBatch>();
    public DbSet<ClimateRecordedVisitBatchOrder> ClimateRecordedVisitBatchOrders => Set<ClimateRecordedVisitBatchOrder>();
    public DbSet<ClimateVisitEvidence> ClimateVisitEvidence => Set<ClimateVisitEvidence>();
    public DbSet<ClimateOrderPartNeed> ClimateOrderPartNeeds => Set<ClimateOrderPartNeed>();
    public DbSet<ClimateOrderOpening> ClimateOrderOpenings => Set<ClimateOrderOpening>();
    public DbSet<ClimateOrderDraft> ClimateOrderDrafts => Set<ClimateOrderDraft>();
    public DbSet<ClimatePart> ClimateParts => Set<ClimatePart>();
    public DbSet<ClimateStockMovement> ClimateStockMovements => Set<ClimateStockMovement>();
    public DbSet<ClimateCostEntry> ClimateCostEntries => Set<ClimateCostEntry>();
    public DbSet<ClimateCommissionRule> ClimateCommissionRules => Set<ClimateCommissionRule>();
    public DbSet<ClimateCostRates> ClimateRates => Set<ClimateCostRates>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<TicketMessage> Messages => Set<TicketMessage>();
    public DbSet<TicketFile> Files => Set<TicketFile>();
    public DbSet<TicketHistory> TicketHistory => Set<TicketHistory>();
    public DbSet<Audit> Audit => Set<Audit>();
    public DbSet<QueuedJob> Jobs => Set<QueuedJob>();
    public DbSet<SolarConsumer> SolarConsumers => Set<SolarConsumer>();
    public DbSet<SolarReferenceBill> SolarReferenceBills => Set<SolarReferenceBill>();
    public DbSet<SolarPremise> SolarPremises => Set<SolarPremise>();
    public DbSet<SolarOpportunity> SolarOpportunities => Set<SolarOpportunity>();
    public DbSet<SolarCommercialAsset> SolarCommercialAssets => Set<SolarCommercialAsset>();
    public DbSet<SolarCommercialRevision> SolarCommercialRevisions => Set<SolarCommercialRevision>();
    public DbSet<SolarOpportunityEvent> SolarOpportunityEvents => Set<SolarOpportunityEvent>();
    public DbSet<SolarOrderIntake> SolarOrderIntakes => Set<SolarOrderIntake>();
    public DbSet<SolarCatalogItem> SolarCatalogItems => Set<SolarCatalogItem>();
    public DbSet<SolarGenerationReference> SolarGenerationReferences => Set<SolarGenerationReference>();
    public DbSet<SolarSizingScenario> SolarSizingScenarios => Set<SolarSizingScenario>();
    public DbSet<SolarLayout> SolarLayouts => Set<SolarLayout>();
    public DbSet<SolarComparison> SolarComparisons => Set<SolarComparison>();
    public DbSet<SolarProposal> SolarProposals => Set<SolarProposal>();
    public DbSet<SolarProposalRevision> SolarProposalRevisions => Set<SolarProposalRevision>();
    public DbSet<SolarAcceptance> SolarAcceptances => Set<SolarAcceptance>();
    public DbSet<SolarProject> SolarProjects => Set<SolarProject>();
    public DbSet<SolarInstallationTask> SolarInstallationTasks => Set<SolarInstallationTask>();
    public DbSet<SolarInstallationPhoto> SolarInstallationPhotos => Set<SolarInstallationPhoto>();
    public DbSet<SolarTechnicalDocument> SolarTechnicalDocuments => Set<SolarTechnicalDocument>();
    public DbSet<SolarTechnicalRevision> SolarTechnicalRevisions => Set<SolarTechnicalRevision>();
    public DbSet<SolarConnection> SolarConnections => Set<SolarConnection>();
    public DbSet<SolarConnectionEntry> SolarConnectionEntries => Set<SolarConnectionEntry>();
    public DbSet<SolarHandover> SolarHandovers => Set<SolarHandover>();
    public DbSet<SolarTermSignature> SolarTermSignatures => Set<SolarTermSignature>();
    public DbSet<SolarMetaConnection> SolarMetaConnections => Set<SolarMetaConnection>();
    public DbSet<SolarMetaLead> SolarMetaLeads => Set<SolarMetaLead>();
    public DbSet<SolarProposalMeasurement> SolarProposalMeasurements => Set<SolarProposalMeasurement>();
    public DbSet<SolarCompanyPurgeReceipt> SolarCompanyPurgeReceipts => Set<SolarCompanyPurgeReceipt>();
    public DbSet<SolarCompanyExport> SolarCompanyExports => Set<SolarCompanyExport>();
    public DbSet<SolarPlanOffer> SolarPlanOffers => Set<SolarPlanOffer>();
    public DbSet<SolarPlanInvoice> SolarPlanInvoices => Set<SolarPlanInvoice>();
    public DbSet<SolarPlanCoupon> SolarPlanCoupons => Set<SolarPlanCoupon>();
    public DbSet<SolarCouponRedemption> SolarCouponRedemptions => Set<SolarCouponRedemption>();
    public DbSet<SolarCompanyExportPart> SolarCompanyExportParts => Set<SolarCompanyExportPart>();
    public DbSet<CompanyIntegration> Integrations => Set<CompanyIntegration>();
    public DbSet<IntegrationCheck> IntegrationChecks => Set<IntegrationCheck>();
    public DbSet<IntegrationAttempt> IntegrationAttempts => Set<IntegrationAttempt>();
    public DbSet<Credential> Credentials => Set<Credential>();
    public DbSet<LoginSession> Sessions => Set<LoginSession>();
    public DbSet<AccountPreference> AccountPreferences => Set<AccountPreference>();
    public DbSet<NoticeRead> NoticeReads => Set<NoticeRead>();
    public DbSet<IdentityToken> IdentityTokens => Set<IdentityToken>();
    public DbSet<LoginLimit> LoginLimits => Set<LoginLimit>();
    public DbSet<IdentityAudit> IdentityAudits => Set<IdentityAudit>();
    public DbSet<IdentityMail> IdentityMails => Set<IdentityMail>();
    public DbSet<SecurityPmocDraft> SecurityPmocDrafts => Set<SecurityPmocDraft>();
    public DbSet<SecurityPmocEdition> SecurityPmocEditions => Set<SecurityPmocEdition>();
    public DbSet<SecurityFleetVehicle> SecurityFleetVehicles => Set<SecurityFleetVehicle>();
    public DbSet<SecurityFleetUse> SecurityFleetUses => Set<SecurityFleetUse>();
    public DbSet<SecurityFleetServiceRecord> SecurityFleetServices => Set<SecurityFleetServiceRecord>();
    public DbSet<SecuritySubscriptionTerms> SecuritySubscriptionTerms => Set<SecuritySubscriptionTerms>();
    public DbSet<SecuritySubscriptionRequest> SecuritySubscriptionRequests => Set<SecuritySubscriptionRequest>();
    public DbSet<SecuritySite> SecuritySites => Set<SecuritySite>();
    public DbSet<SecurityService> SecurityServices => Set<SecurityService>();
    public DbSet<SecurityOrderAsset> SecurityOrderAssets => Set<SecurityOrderAsset>();
    public DbSet<SecurityQuote> SecurityQuotes => Set<SecurityQuote>();
    public DbSet<SecurityQuoteEquipment> SecurityQuoteEquipment => Set<SecurityQuoteEquipment>();
    public DbSet<SecurityQuoteEvent> SecurityQuoteEvents => Set<SecurityQuoteEvent>();
    public DbSet<SecurityContract> SecurityContracts => Set<SecurityContract>();
    public DbSet<SecurityContractEvent> SecurityContractEvents => Set<SecurityContractEvent>();
    public DbSet<SecurityContractPlan> SecurityContractPlans => Set<SecurityContractPlan>();
    public DbSet<SecurityReceivableOrigin> SecurityReceivableOrigins => Set<SecurityReceivableOrigin>();
    public DbSet<InstalledSecuritySystem> SecuritySystems => Set<InstalledSecuritySystem>();
    public DbSet<InstalledSecurityAsset> SecurityAssets => Set<InstalledSecurityAsset>();
    public DbSet<SecurityReportDelivery> SecurityReportDeliveries => Set<SecurityReportDelivery>();
    public DbSet<SecurityReportDeliverySettings> SecurityReportDeliveryPolicies => Set<SecurityReportDeliverySettings>();
    public DbSet<SecurityOccurrence> SecurityOccurrences => Set<SecurityOccurrence>();
    public DbSet<SecurityOccurrenceAction> SecurityActions => Set<SecurityOccurrenceAction>();
    public DbSet<SecurityOccurrenceReopening> SecurityReopenings => Set<SecurityOccurrenceReopening>();
    public DbSet<SecurityPart> SecurityParts => Set<SecurityPart>();
    public DbSet<SecurityPartMovement> SecurityPartMovements => Set<SecurityPartMovement>();
    public DbSet<SecurityChecklist> SecurityChecklists => Set<SecurityChecklist>();
    public DbSet<SecurityChecklistRevision> SecurityChecklistRevisions => Set<SecurityChecklistRevision>();
    public DbSet<SecurityMaintenancePlan> SecurityPlans => Set<SecurityMaintenancePlan>();
    public DbSet<SecurityVisit> SecurityVisits => Set<SecurityVisit>();
    public DbSet<ExtinguisherReceipt> ExtinguisherReceipts => Set<ExtinguisherReceipt>();
    public DbSet<ExtinguisherAssetProfile> ExtinguisherAssetProfiles => Set<ExtinguisherAssetProfile>();
    public DbSet<ExtinguisherReceiptItem> ExtinguisherReceiptItems => Set<ExtinguisherReceiptItem>();
    public DbSet<ExtinguisherInspection> ExtinguisherInspections => Set<ExtinguisherInspection>();
    public DbSet<ExtinguisherOrderOpening> ExtinguisherOrderOpenings => Set<ExtinguisherOrderOpening>();
    public DbSet<ExtinguisherAppointment> ExtinguisherAppointments => Set<ExtinguisherAppointment>();
    public DbSet<ExtinguisherVisitGroup> ExtinguisherVisitGroups => Set<ExtinguisherVisitGroup>();
    public DbSet<ExtinguisherVisitState> ExtinguisherVisitStates => Set<ExtinguisherVisitState>();
    public DbSet<ExtinguisherRechargeDelivery> ExtinguisherRechargeDeliveries => Set<ExtinguisherRechargeDelivery>();
    public DbSet<ExtinguisherAgendaDelivery> ExtinguisherAgendaDeliveries => Set<ExtinguisherAgendaDelivery>();
    public DbSet<ExtinguisherBookingAttempt> ExtinguisherBookingAttempts => Set<ExtinguisherBookingAttempt>();
    public DbSet<ExtinguisherRoute> ExtinguisherRoutes => Set<ExtinguisherRoute>();
    public DbSet<ExtinguisherRouteStop> ExtinguisherRouteStops => Set<ExtinguisherRouteStop>();
    public DbSet<WorkshopCounterSale> WorkshopCounterSales => Set<WorkshopCounterSale>();
    public DbSet<WorkshopCounterItem> WorkshopCounterItems => Set<WorkshopCounterItem>();
    public DbSet<WorkshopQuote> WorkshopQuotes => Set<WorkshopQuote>();
    public DbSet<WorkshopCatalogService> WorkshopCatalogServices => Set<WorkshopCatalogService>();
    public DbSet<WorkshopQuoteLine> WorkshopQuoteLines => Set<WorkshopQuoteLine>();
    public DbSet<ExtinguisherRechargePlan> ExtinguisherRechargePlans => Set<ExtinguisherRechargePlan>();
    public DbSet<ExtinguisherRechargeOccurrence> ExtinguisherRechargeOccurrences => Set<ExtinguisherRechargeOccurrence>();
    public DbSet<WorkshopMaterial> WorkshopMaterials => Set<WorkshopMaterial>();
    public DbSet<WorkshopServiceItem> WorkshopServices => Set<WorkshopServiceItem>();
    public DbSet<WorkshopMaterialMovement> WorkshopMaterialMovements => Set<WorkshopMaterialMovement>();
    public DbSet<WorkshopCount> WorkshopCounts => Set<WorkshopCount>();
    public DbSet<WorkshopCountItem> WorkshopCountItems => Set<WorkshopCountItem>();
    public DbSet<WorkshopSeal> WorkshopSeals => Set<WorkshopSeal>();
    public DbSet<WorkshopCertificateLink> WorkshopCertificateLinks => Set<WorkshopCertificateLink>();
    public DbSet<WorkshopCertificateDelivery> WorkshopCertificateDeliveries => Set<WorkshopCertificateDelivery>();
    public DbSet<WorkshopSupplier> WorkshopSuppliers => Set<WorkshopSupplier>();
    public DbSet<WorkshopPurchase> WorkshopPurchases => Set<WorkshopPurchase>();
    public DbSet<WorkshopPurchaseLine> WorkshopPurchaseLines => Set<WorkshopPurchaseLine>();
    public DbSet<WorkshopPurchaseReceipt> WorkshopPurchaseReceipts => Set<WorkshopPurchaseReceipt>();
    public DbSet<WorkshopInboundInvoice> WorkshopInboundInvoices => Set<WorkshopInboundInvoice>();
    public DbSet<WorkshopCarrier> WorkshopCarriers => Set<WorkshopCarrier>();
    public DbSet<WorkshopEmployee> WorkshopEmployees => Set<WorkshopEmployee>();
    public DbSet<WorkshopAuxiliary> WorkshopAuxiliaries => Set<WorkshopAuxiliary>();
    public DbSet<WorkshopAttachment> OrderAttachments => Set<WorkshopAttachment>();
    public DbSet<WorkshopExpensePlan> WorkshopExpensePlans => Set<WorkshopExpensePlan>();
    public DbSet<WorkshopPayable> WorkshopPayables => Set<WorkshopPayable>();
    public DbSet<WorkshopPayablePart> WorkshopPayableParts => Set<WorkshopPayablePart>();
    public DbSet<WorkshopPayablePayment> WorkshopPayablePayments => Set<WorkshopPayablePayment>();
    public DbSet<WorkshopReceivable> WorkshopReceivables => Set<WorkshopReceivable>();
    public DbSet<WorkshopReceivablePart> WorkshopReceivableParts => Set<WorkshopReceivablePart>();
    public DbSet<ReceivableReminderPolicy> ReceivableReminderPolicies => Set<ReceivableReminderPolicy>();
    public DbSet<ReceivableReminderNotice> ReceivableReminderNotices => Set<ReceivableReminderNotice>();
    public DbSet<WorkshopReceiptPayment> WorkshopReceiptPayments => Set<WorkshopReceiptPayment>();
    public DbSet<RentalLateChargePolicy> RentalLateChargePolicies => Set<RentalLateChargePolicy>();
    public DbSet<WorkshopCashEntry> WorkshopCashEntries => Set<WorkshopCashEntry>();
    public DbSet<RentalFinancialCategory> RentalFinancialCategories => Set<RentalFinancialCategory>();
    public DbSet<RentalDreAdjustment> RentalDreAdjustments => Set<RentalDreAdjustment>();
    public DbSet<RentalCashAccount> RentalCashAccounts => Set<RentalCashAccount>();
    public DbSet<WorkshopCashClosing> WorkshopCashClosings => Set<WorkshopCashClosing>();
    public DbSet<SstEstablishment> SstEstablishments => Set<SstEstablishment>();
    public DbSet<SstRole> SstRoles => Set<SstRole>();
    public DbSet<SstWorker> SstWorkers => Set<SstWorker>();
    public DbSet<SstWorkSchedule> SstWorkSchedules => Set<SstWorkSchedule>();
    public DbSet<SstThirdParty> SstThirdParties => Set<SstThirdParty>();
    public DbSet<SstWorkerCpfKey> SstWorkerCpfKeys => Set<SstWorkerCpfKey>();
    public DbSet<SstGroup> SstGroups => Set<SstGroup>();
    public DbSet<SstGroupImport> SstGroupImports => Set<SstGroupImport>();
    public DbSet<SstExternalEnvironment> SstExternalEnvironments => Set<SstExternalEnvironment>();
    public DbSet<SstGroupRole> SstGroupRoles => Set<SstGroupRole>();
    public DbSet<SstGroupWorker> SstGroupWorkers => Set<SstGroupWorker>();
    public DbSet<SstOrderExposure> SstOrderExposures => Set<SstOrderExposure>();
    public DbSet<SstWorkerImport> SstWorkerImports => Set<SstWorkerImport>();
    public DbSet<SstWorkerTransfer> SstWorkerTransfers => Set<SstWorkerTransfer>();
    public DbSet<SstWorkerTransferItem> SstWorkerTransferItems => Set<SstWorkerTransferItem>();
    public DbSet<SstRisk> SstRisks => Set<SstRisk>();
    public DbSet<SstRiskMatrix> SstRiskMatrices => Set<SstRiskMatrix>();
    public DbSet<SstRiskMatrixRevision> SstRiskMatrixRevisions => Set<SstRiskMatrixRevision>();
    public DbSet<SstPreventionAction> SstPreventionActions => Set<SstPreventionAction>();
    public DbSet<SstActionEvidence> SstActionEvidence => Set<SstActionEvidence>();
    public DbSet<SstRiskProgram> SstRiskPrograms => Set<SstRiskProgram>();
    public DbSet<SstProgramRevision> SstProgramRevisions => Set<SstProgramRevision>();
    public DbSet<SstPgrReviewOccurrence> SstPgrReviewOccurrences => Set<SstPgrReviewOccurrence>();
    public DbSet<SstFapRevision> SstFapRevisions => Set<SstFapRevision>();
    public DbSet<SstExposureRevision> SstExposureRevisions => Set<SstExposureRevision>();
    public DbSet<SstInssBenefit> SstInssBenefits => Set<SstInssBenefit>();
    public DbSet<SstInssBenefitRevision> SstInssBenefitRevisions => Set<SstInssBenefitRevision>();
    public DbSet<SstChecklist> SstChecklists => Set<SstChecklist>();
    public DbSet<SstChecklistRevision> SstChecklistRevisions => Set<SstChecklistRevision>();
    public DbSet<SstInspection> SstInspections => Set<SstInspection>();
    public DbSet<SstDeviationCategory> SstDeviationCategories => Set<SstDeviationCategory>();
    public DbSet<SstDeviationGoal> SstDeviationGoals => Set<SstDeviationGoal>();
    public DbSet<SstRiskObservation> SstRiskObservations => Set<SstRiskObservation>();
    public DbSet<SstInspectionEvidence> SstInspectionEvidence => Set<SstInspectionEvidence>();
    public DbSet<SstAccident> SstAccidents => Set<SstAccident>();
    public DbSet<SstAccidentEvidence> SstAccidentEvidence => Set<SstAccidentEvidence>();
    public DbSet<SstAccidentDraft> SstAccidentDrafts => Set<SstAccidentDraft>();
    public DbSet<SstPpeLot> SstPpeLots => Set<SstPpeLot>();
    public DbSet<SstPpeDelivery> SstPpeDeliveries => Set<SstPpeDelivery>();
    public DbSet<SstPpeMovement> SstPpeMovements => Set<SstPpeMovement>();
    public DbSet<SstPpeKit> SstPpeKits => Set<SstPpeKit>();
    public DbSet<SstPpeKitItem> SstPpeKitItems => Set<SstPpeKitItem>();
    public DbSet<SstPpeKitIssue> SstPpeKitIssues => Set<SstPpeKitIssue>();
    public DbSet<SstPpePurchase> SstPpePurchases => Set<SstPpePurchase>();
    public DbSet<SstPpePurchaseItem> SstPpePurchaseItems => Set<SstPpePurchaseItem>();
    public DbSet<SstPpePurchaseReceipt> SstPpePurchaseReceipts => Set<SstPpePurchaseReceipt>();
    public DbSet<SstPpePurchaseReceiptItem> SstPpePurchaseReceiptItems => Set<SstPpePurchaseReceiptItem>();
    public DbSet<SstPpeSignature> SstPpeSignatures => Set<SstPpeSignature>();
    public DbSet<SstTrainingGroup> SstTrainingGroups => Set<SstTrainingGroup>();
    public DbSet<SstTrainingCourse> SstTrainingCourses => Set<SstTrainingCourse>();
    public DbSet<SstTraining> SstTrainings => Set<SstTraining>();
    public DbSet<SstTrainingParticipant> SstTrainingParticipants => Set<SstTrainingParticipant>();
    public DbSet<SstTrainingFile> SstTrainingFiles => Set<SstTrainingFile>();
    public DbSet<SstTrainingRequestPass> SstTrainingRequestPasses => Set<SstTrainingRequestPass>();
    public DbSet<SstPortalCourse> SstPortalCourses => Set<SstPortalCourse>();
    public DbSet<SstPortalRevision> SstPortalRevisions => Set<SstPortalRevision>();
    public DbSet<SstPortalEnrollment> SstPortalEnrollments => Set<SstPortalEnrollment>();
    public DbSet<SstAgendaActivity> SstAgendaActivities => Set<SstAgendaActivity>();
    public DbSet<SstObligationDismissal> SstObligationDismissals => Set<SstObligationDismissal>();
    public DbSet<SstProfessional> SstProfessionals => Set<SstProfessional>();
    public DbSet<SstInstructorState> SstInstructorStates => Set<SstInstructorState>();
    public DbSet<SstInstructorCourse> SstInstructorCourses => Set<SstInstructorCourse>();
    public DbSet<SstProject> SstProjects => Set<SstProject>();
    public DbSet<SstProjectMonth> SstProjectMonths => Set<SstProjectMonth>();
    public DbSet<SstProjectFile> SstProjectFiles => Set<SstProjectFile>();
    public DbSet<SstProjectNegotiation> SstProjectNegotiations => Set<SstProjectNegotiation>();
    public DbSet<SstArchiveDocument> SstArchiveDocuments => Set<SstArchiveDocument>();
    public DbSet<SstArchiveRevision> SstArchiveRevisions => Set<SstArchiveRevision>();
    public DbSet<SstArchiveRule> SstArchiveRules => Set<SstArchiveRule>();
    public DbSet<SstArchiveAppliedRule> SstArchiveAppliedRules => Set<SstArchiveAppliedRule>();
    public DbSet<SstArchiveRuleRecipient> SstArchiveRuleRecipients => Set<SstArchiveRuleRecipient>();
    public DbSet<SstArchiveMail> SstArchiveMails => Set<SstArchiveMail>();
    public DbSet<SstTechnicalReport> SstTechnicalReports => Set<SstTechnicalReport>();
    public DbSet<SstTechnicalRevision> SstTechnicalRevisions => Set<SstTechnicalRevision>();
    public DbSet<SstEsocialProfile> SstEsocialProfiles => Set<SstEsocialProfile>();
    public DbSet<SstEsocialEvent> SstEsocialEvents => Set<SstEsocialEvent>();
    public DbSet<SstEsocialEventRevision> SstEsocialEventRevisions => Set<SstEsocialEventRevision>();
    public DbSet<SstEsocialEventJob> SstEsocialEventJobs => Set<SstEsocialEventJob>();
    public DbSet<SstErgonomicAssessment> SstErgonomicAssessments => Set<SstErgonomicAssessment>();
    public DbSet<SstErgonomicRevision> SstErgonomicRevisions => Set<SstErgonomicRevision>();
    public DbSet<SstErgonomicArchiveLink> SstErgonomicArchiveLinks => Set<SstErgonomicArchiveLink>();
    public DbSet<SstErgonomicRiskLink> SstErgonomicRiskLinks => Set<SstErgonomicRiskLink>();
    public DbSet<SstQuestionnaire> SstQuestionnaires => Set<SstQuestionnaire>();
    public DbSet<SstQuestionnairePass> SstQuestionnairePasses => Set<SstQuestionnairePass>();
    public DbSet<SstQuestionnaireText> SstQuestionnaireTexts => Set<SstQuestionnaireText>();
    public DbSet<SstSmtpProfile> SstSmtpProfiles => Set<SstSmtpProfile>();
    public DbSet<SstSmtpTest> SstSmtpTests => Set<SstSmtpTest>();
    public DbSet<SstCipaCycle> SstCipaCycles => Set<SstCipaCycle>();
    public DbSet<SstCipaCandidate> SstCipaCandidates => Set<SstCipaCandidate>();
    public DbSet<SstCipaElector> SstCipaElectors => Set<SstCipaElector>();
    public DbSet<SstCipaBallot> SstCipaBallots => Set<SstCipaBallot>();
    public DbSet<SstCipaHistory> SstCipaHistory => Set<SstCipaHistory>();
    public DbSet<SstCipaFile> SstCipaFiles => Set<SstCipaFile>();
    public DbSet<SstCriticalActivity> SstCriticalActivities => Set<SstCriticalActivity>();
    public DbSet<SstWorkPermit> SstWorkPermits => Set<SstWorkPermit>();
    public DbSet<SstWorkPermitEvent> SstWorkPermitEvents => Set<SstWorkPermitEvent>();
    public DbSet<SstComplaintChannel> SstComplaintChannels => Set<SstComplaintChannel>();
    public DbSet<SstComplaintReviewer> SstComplaintReviewers => Set<SstComplaintReviewer>();
    public DbSet<SstComplaint> SstComplaints => Set<SstComplaint>();
    public DbSet<SstComplaintEvent> SstComplaintEvents => Set<SstComplaintEvent>();
    public DbSet<SstComplaintEvidence> SstComplaintEvidence => Set<SstComplaintEvidence>();
    public DbSet<SstEsocialCheck> SstEsocialChecks => Set<SstEsocialCheck>();
    public DbSet<SstTrainingInstructor> SstTrainingInstructors => Set<SstTrainingInstructor>();
    public DbSet<SstClinicalGrant> SstClinicalGrants => Set<SstClinicalGrant>();
    public DbSet<SstEncounter> SstEncounters => Set<SstEncounter>();
    public DbSet<SstEncounterBill> SstEncounterBills => Set<SstEncounterBill>();
    public DbSet<SstEncounterFile> SstEncounterFiles => Set<SstEncounterFile>();
    public DbSet<SstExam> SstExams => Set<SstExam>();
    public DbSet<SstExamValueRevision> SstExamValueRevisions => Set<SstExamValueRevision>();
    public DbSet<SstExamContact> SstExamContacts => Set<SstExamContact>();
    public DbSet<SstExamNotice> SstExamNotices => Set<SstExamNotice>();
    public DbSet<SstAudiometry> SstAudiometries => Set<SstAudiometry>();
    public DbSet<SstExamClassification> SstExamClassifications => Set<SstExamClassification>();
    public DbSet<SstPcmsoProgram> SstPcmsoPrograms => Set<SstPcmsoProgram>();
    public DbSet<SstPcmsoCat> SstPcmsoCats => Set<SstPcmsoCat>();
    public DbSet<SstPcmsoFollowup> SstPcmsoFollowups => Set<SstPcmsoFollowup>();
    public DbSet<SstPcmsoDisease> SstPcmsoDiseases => Set<SstPcmsoDisease>();
    public DbSet<SstPcmsoAnnualIssue> SstPcmsoAnnualIssues => Set<SstPcmsoAnnualIssue>();
    public DbSet<SstPcmsoRevision> SstPcmsoRevisions => Set<SstPcmsoRevision>();
    public DbSet<SstPcmsoExam> SstPcmsoExams => Set<SstPcmsoExam>();
    public DbSet<SstPcmsoNoticeSetting> SstPcmsoNoticeSettings => Set<SstPcmsoNoticeSetting>();
    public DbSet<SstPcmsoEmployerNotice> SstPcmsoEmployerNotices => Set<SstPcmsoEmployerNotice>();
    public DbSet<SstCertificate> SstCertificates => Set<SstCertificate>();
    public DbSet<SstCertificateFile> SstCertificateFiles => Set<SstCertificateFile>();
    public DbSet<PestAsset> PestAssets => Set<PestAsset>();
    public DbSet<PestInspection> PestInspections => Set<PestInspection>();
    public DbSet<PestStockLot> PestStockLots => Set<PestStockLot>();
    public DbSet<PestStockMovement> PestStockMovements => Set<PestStockMovement>();
    public DbSet<PestProductPurchase> PestProductPurchases => Set<PestProductPurchase>();
    public DbSet<PestServiceCost> PestServiceCosts => Set<PestServiceCost>();
    public DbSet<PestLotFile> PestLotFiles => Set<PestLotFile>();
    public DbSet<PestVisit> PestVisits => Set<PestVisit>();
    public DbSet<PestFieldResource> PestFieldResources => Set<PestFieldResource>();
    public DbSet<PestResourceMember> PestResourceMembers => Set<PestResourceMember>();
    public DbSet<PestRoute> PestRoutes => Set<PestRoute>();
    public DbSet<PestRouteStop> PestRouteStops => Set<PestRouteStop>();
    public DbSet<PestOpportunity> PestOpportunities => Set<PestOpportunity>();
    public DbSet<PestIntakeForm> PestIntakeForms => Set<PestIntakeForm>();
    public DbSet<PestIntakeRequest> PestIntakeRequests => Set<PestIntakeRequest>();
    public DbSet<PestConversation> PestConversations => Set<PestConversation>();
    public DbSet<PestServicePlace> PestServicePlaces => Set<PestServicePlace>();
    public DbSet<PestQuote> PestQuotes => Set<PestQuote>();
    public DbSet<PestReceivableOrigin> PestReceivableOrigins => Set<PestReceivableOrigin>();
    public DbSet<PestRecurringClosure> PestRecurringClosures => Set<PestRecurringClosure>();
    public DbSet<PestEquipment> PestEquipment => Set<PestEquipment>();
    public DbSet<PestEquipmentReview> PestEquipmentReviews => Set<PestEquipmentReview>();
    public DbSet<PestEquipmentUse> PestEquipmentUses => Set<PestEquipmentUse>();
    public DbSet<PestDocument> PestDocuments => Set<PestDocument>();
    public DbSet<PestDocumentFile> PestDocumentFiles => Set<PestDocumentFile>();
    public DbSet<PestCashPosition> PestCashPositions => Set<PestCashPosition>();
    public DbSet<PestExpenseSupplier> PestExpenseSuppliers => Set<PestExpenseSupplier>();
    public DbSet<PestExpenseCategory> PestExpenseCategories => Set<PestExpenseCategory>();
    public DbSet<PestExpense> PestExpenses => Set<PestExpense>();
    public DbSet<PestExpensePart> PestExpenseParts => Set<PestExpensePart>();
    public DbSet<PestExpensePayment> PestExpensePayments => Set<PestExpensePayment>();
    public DbSet<PestExpenseFile> PestExpenseFiles => Set<PestExpenseFile>();
    public DbSet<PestCommissionClosing> PestCommissionClosings => Set<PestCommissionClosing>();
    public DbSet<PestCommissionClosingItem> PestCommissionClosingItems => Set<PestCommissionClosingItem>();
    public DbSet<PestCommissionPayout> PestCommissionPayouts => Set<PestCommissionPayout>();

    public static int? JsonInteger(string json, string path) => throw new NotSupportedException();
    public static string? JsonText(string json, string path) => throw new NotSupportedException();
    public static string? JsonSearch(string json, string mode, string pattern, string escape, string firstPath, string secondPath) =>
        throw new NotSupportedException();
    public static DateTime? TextDate(string? value) => throw new NotSupportedException();
    public static bool MatchesPattern(string value, string pattern) => throw new NotSupportedException();
    public static string ReplacePattern(string value, string pattern, string replacement) => throw new NotSupportedException();

    protected override void OnModelCreating(ModelBuilder model)
    {
        if (ProductSlug == "locacao")
        {
            model.HasDbFunction(typeof(TonniDb).GetMethod(nameof(JsonInteger))!).HasName("JSON_VALUE").IsBuiltIn();
            model.HasDbFunction(typeof(TonniDb).GetMethod(nameof(JsonText))!).HasName("JSON_VALUE").IsBuiltIn();
            model.HasDbFunction(typeof(TonniDb).GetMethod(nameof(JsonSearch))!).HasName("JSON_SEARCH").IsBuiltIn();
            model.HasDbFunction(typeof(TonniDb).GetMethod(nameof(TextDate))!).HasName("DATE").HasStoreType("date").IsBuiltIn();
            model.HasDbFunction(typeof(TonniDb).GetMethod(nameof(MatchesPattern))!).HasName("REGEXP_LIKE").IsBuiltIn();
            model.HasDbFunction(typeof(TonniDb).GetMethod(nameof(ReplacePattern))!).HasName("REGEXP_REPLACE").IsBuiltIn();
        }
        IdentityModel.Configure(model, this);
        model.Entity<Account>().ToTable("usuario").HasIndex(item => new { item.Issuer, item.Subject }).IsUnique();
        model.Entity<Account>().Property(item => item.Email).HasMaxLength(254);
        model.Entity<AccountPreference>().HasQueryFilter(row => row.AccountId == ActorId);
        var accountPreferences = model.Entity<AccountPreference>();
        if (ProductSlug == "climatizacao")
        {
            accountPreferences.Property(row => row.ClimatePressureUnit).HasMaxLength(3);
            accountPreferences.Property(row => row.ClimateTemperatureUnit).HasMaxLength(1);
            accountPreferences.Property(row => row.ClimatePinnedScreens).HasColumnType("json");
            accountPreferences.Property(row => row.ClimateOrderDirectoryPreferences).HasColumnType("json");
        }
        else
        {
            accountPreferences.Ignore(row => row.ClimatePressureUnit);
            accountPreferences.Ignore(row => row.ClimateTemperatureUnit);
            accountPreferences.Ignore(row => row.ClimatePinnedScreens);
            accountPreferences.Ignore(row => row.ClimateOrderDirectoryPreferences);
        }
        model.Entity<NoticeRead>().HasQueryFilter(row => row.AccountId == ActorId && row.CompanyId == CompanyId && BranchIds.Contains(row.BranchId));
        model.Entity<Company>().ToTable("empresa").HasIndex(item => item.TaxId).IsUnique();
        model.Entity<Company>().Property(item => item.Version).IsConcurrencyToken();
        if (ProductSlug == "energia-solar")
        {
            model.Entity<Company>().HasIndex(item => item.SolarClosedAt).HasDatabaseName(Table("empresa_encerramento_idx"));
            model.Entity<Company>().Property(item => item.SolarLegacyModules).HasDefaultValue(false);
        }
        else
        {
            model.Entity<Company>().Ignore(item => item.SolarClosedAt);
            model.Entity<Company>().Ignore(item => item.SolarLegacyModules);
        }
        if (ProductSlug == "seguranca") model.Entity<Company>().Property(item => item.SecurityCompanyProfileJson).HasColumnType("json");
        else
        {
            model.Entity<Company>().Ignore(item => item.SecurityCompanyProfileJson);
            model.Entity<Company>().Ignore(item => item.SecurityFleetEnabled);
            model.Entity<Company>().Ignore(item => item.SecurityPmocEnabled);
        }
        model.Entity<Branch>().ToTable("unidade");
        model.Entity<Branch>().Property(item => item.Version).IsConcurrencyToken();
        if (ProductSlug == "dedetizacao") model.Entity<Branch>().Property(item => item.PestIssuerJson).HasColumnType("json");
        else model.Entity<Branch>().Ignore(item => item.PestIssuerJson);
        if (ProductSlug == "energia-solar")
        {
            model.Entity<Branch>().Property(item => item.SolarProposalDefaultsJson).HasColumnType("json");
            model.Entity<Branch>().Property(item => item.SolarHandoverTermJson).HasColumnType("json");
            model.Entity<Branch>().Property(item => item.SolarProposalTrackingJson).HasColumnType("json");
        }
        else model.Entity<Branch>().Ignore(item => item.SolarProposalDefaultsJson).Ignore(item => item.SolarHandoverTermJson)
            .Ignore(item => item.SolarProposalTrackingJson);
        var branch = model.Entity<Branch>();
        if (ProductSlug is "extintores" or "agua-e-gas")
        {
            branch.Property(item => item.WorkshopReceiptFooter).HasMaxLength(180);
            branch.Property(item => item.WorkshopBankDeposit).HasMaxLength(180);
            branch.Property(item => item.WorkshopNoticeWhatsApp).HasMaxLength(15);
            branch.Property(item => item.WorkshopQuoteEmail).HasMaxLength(254);
        }
        else branch.Ignore(item => item.WorkshopQuoteValidityDays).Ignore(item => item.WorkshopReceiptFooter)
            .Ignore(item => item.WorkshopBankDeposit).Ignore(item => item.WorkshopNoticeWhatsApp).Ignore(item => item.WorkshopQuoteEmail);
        model.Entity<Branch>().Property<Guid?>("HeadquartersCompany")
            .HasColumnType("char(36)").HasComputedColumnSql("CASE WHEN headquarters THEN company_id ELSE NULL END", stored: true);
        model.Entity<Branch>().HasIndex("HeadquartersCompany").IsUnique();
        model.Entity<Branch>().HasAlternateKey(item => new { item.CompanyId, item.Id });
        var membership = model.Entity<Membership>().ToTable("vinculo");
        if (ProductSlug is "climatizacao" or "extintores") membership.HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.AccountId });
        else membership.HasIndex(item => new { item.CompanyId, item.BranchId, item.AccountId }).IsUnique();
        membership.Property(item => item.Version).IsConcurrencyToken();
        if (ProductSlug == "climatizacao")
        {
            membership.HasOne<TeamAccessModel>().WithMany()
                .HasForeignKey(item => new { item.CompanyId, BranchId = item.AppliedAccessModelBranchId, Id = item.AppliedAccessModelId })
                .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id })
                .HasConstraintName(Table("vinculo_modelo_acesso_fk")).OnDelete(DeleteBehavior.Restrict);
            membership.ToTable(table => table.HasCheckConstraint(Table("vinculo_modelo_acesso_ck"), """
                (applied_access_model_id IS NULL AND applied_access_model_branch_id IS NULL AND applied_access_model_version IS NULL)
                OR (applied_access_model_id IS NOT NULL AND applied_access_model_branch_id IS NOT NULL AND applied_access_model_version > 0
                    AND applied_access_model_version IS NOT NULL)
                """));
            membership.HasIndex(item => new { item.CompanyId, item.BranchId, item.AppliedAccessModelId, item.Active })
                .HasDatabaseName(Table("vinculo_modelo_ativo_idx"));
        }
        else membership.Ignore(item => item.AppliedAccessModelId).Ignore(item => item.AppliedAccessModelBranchId)
            .Ignore(item => item.AppliedAccessModelVersion);
        if (ProductSlug == "seguranca")
        {
            model.Entity<Membership>().Property(item => item.SecurityTechnicianCpfProtected).HasMaxLength(512);
            model.Entity<Membership>().Property(item => item.SecurityTechnicianCpfEnding).HasMaxLength(4);
            model.Entity<Membership>().Property(item => item.SecurityTechnicianMobile).HasMaxLength(16);
        }
        else
        {
            model.Entity<Membership>().Ignore(item => item.SecurityTechnicianCpfProtected);
            model.Entity<Membership>().Ignore(item => item.SecurityTechnicianCpfEnding);
            model.Entity<Membership>().Ignore(item => item.SecurityTechnicianMobile);
        }
        model.Entity<Membership>().HasOne<Account>().WithMany().HasForeignKey(item => item.AccountId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Invitation>().ToTable("convite").HasIndex(item => item.TokenHash).IsUnique();
        model.Entity<Invitation>().Property(item => item.Accepted).IsConcurrencyToken();
        model.Entity<Invitation>().Property(item => item.Revoked).IsConcurrencyToken();
        model.Entity<Invitation>().HasAlternateKey(item => new { item.CompanyId, item.Id }).HasName(Table("convite_escopo_unico"));
        model.Entity<Invitation>().Property(item => item.InvitedName).HasMaxLength(150);
        model.Entity<Invitation>().Property(item => item.Message).HasMaxLength(1000);
        if (ProductSlug == "energia-solar")
        {
            model.Entity<Membership>().Property(item => item.SolarTeamName).HasMaxLength(150);
            model.Entity<Membership>().Property(item => item.SolarTeamProfile).HasColumnType("text");
            model.Entity<Membership>().Property(item => item.SolarTeamAvatar).HasColumnType("mediumblob");
            model.Entity<Invitation>().Property(item => item.SolarTeamProfile).HasColumnType("text");
            model.Entity<Invitation>().Property(item => item.SolarTeamAvatar).HasColumnType("mediumblob");
        }
        else
        {
            model.Entity<Membership>().Ignore(item => item.SolarTeamName).Ignore(item => item.SolarTeamOrigin)
                .Ignore(item => item.SolarTeamProfile).Ignore(item => item.SolarTeamAvatar);
            model.Entity<Invitation>().Ignore(item => item.SolarTeamStartsActive).Ignore(item => item.SolarTeamProfile)
                .Ignore(item => item.SolarTeamAvatar);
        }
        if (ProductSlug == "sst")
        {
            model.Entity<Membership>().HasOne<SstThirdParty>().WithMany()
                .HasForeignKey(item => new { item.CompanyId, item.BranchId, item.ThirdPartyId })
                .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id })
                .HasConstraintName(Table("vinculo_terceiro_fk")).OnDelete(DeleteBehavior.Restrict);
            model.Entity<Invitation>().HasOne<SstThirdParty>().WithMany()
                .HasForeignKey(item => new { item.CompanyId, item.BranchId, item.ThirdPartyId })
                .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id })
                .HasConstraintName(Table("convite_terceiro_fk")).OnDelete(DeleteBehavior.Restrict);
        }
        else
        {
            model.Entity<Membership>().Ignore(item => item.ThirdPartyId);
            model.Entity<Invitation>().Ignore(item => item.ThirdPartyId);
        }
        model.Entity<InvitationUnit>().ToTable("convite_unidade").HasKey(item => new { item.InvitationId, item.BranchId });
        model.Entity<InvitationUnit>().HasOne<Invitation>().WithMany().HasForeignKey(item => new { item.CompanyId, Id = item.InvitationId })
            .HasPrincipalKey(item => new { item.CompanyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        var profile = model.Entity<PermissionProfile>();
        profile.ToTable("perfil_permissao").HasKey(item => new { item.CompanyId, item.BranchId, item.Role });
        profile.Property(item => item.Role).HasMaxLength(24);
        profile.Property(item => item.Permissions).HasConversion<PermissionConverter, PermissionComparer>().HasColumnType("json");
        profile.Property(item => item.Version).IsConcurrencyToken();
        model.Entity<Audit>().Property(item => item.Detail).HasMaxLength(500);
        model.Entity<Client>().ToTable("cliente").HasIndex(item => new { item.CompanyId, item.TaxId }).IsUnique();
        model.Entity<Client>().Property(item => item.Version).IsConcurrencyToken();
        model.Entity<Client>().HasAlternateKey(item => new { item.CompanyId, item.Id });
        model.Entity<Client>().Property<string?>("UndocumentedName")
            .HasMaxLength(150).HasComputedColumnSql("CASE WHEN tax_id IS NULL THEN lower(name) ELSE NULL END", stored: true);
        model.Entity<Client>().HasIndex("CompanyId", "UndocumentedName").IsUnique();
        model.Entity<ClientUnit>().ToTable("cliente_unidade").HasIndex(item => new { item.CompanyId, item.BranchId, item.ClientId }).IsUnique();
        model.Entity<ClientUnit>().Property(item => item.Version).IsConcurrencyToken();
        if (ProductSlug != "dedetizacao") model.Entity<ClientUnit>().Ignore(item => item.PestRegisteredAt);
        if (ProductSlug != "locacao") model.Entity<ClientUnit>().Ignore(item => item.RentalRegisteredAt);
        if (ProductSlug == "sst") model.Entity<ClientUnit>().Property(item => item.EmployerGroup).HasMaxLength(100);
        else model.Entity<ClientUnit>().Ignore(item => item.EmployerGroup);
        if (ProductSlug == "seguranca")
        {
            model.Entity<Client>().Property(item => item.SecurityTradeName).HasMaxLength(150);
            model.Entity<Client>().Property(item => item.SecurityPersonType).HasMaxLength(12);
            model.Entity<ClientUnit>().Property(item => item.SecurityPhone).HasMaxLength(30);
            model.Entity<ClientUnit>().Property(item => item.SecurityWhatsapp).HasMaxLength(15);
            model.Entity<ClientUnit>().Property(item => item.SecurityNotes).HasMaxLength(2000);
        }
        else
        {
            model.Entity<Client>().Ignore(item => item.SecurityTradeName);
            model.Entity<Client>().Ignore(item => item.SecurityPersonType);
            model.Entity<ClientUnit>().Ignore(item => item.SecurityPhone);
            model.Entity<ClientUnit>().Ignore(item => item.SecurityWhatsapp);
            model.Entity<ClientUnit>().Ignore(item => item.SecurityNotes);
        }
        if (ProductSlug == "climatizacao")
        {
            model.Entity<Client>().Property(item => item.ClimatePersonType).HasMaxLength(12);
            var climateClientUnit = model.Entity<ClientUnit>();
            climateClientUnit.Property(item => item.ClimatePhone).HasMaxLength(30);
            climateClientUnit.Property(item => item.ClimateNotes).HasMaxLength(2000);
            climateClientUnit.HasOne<Membership>().WithMany()
                .HasForeignKey(item => new { item.CompanyId, item.BranchId, AccountId = item.ClimateAlarmOrderAssigneeId })
                .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.AccountId })
                .HasConstraintName(Table("cliente_alarme_responsavel_fk")).OnDelete(DeleteBehavior.Restrict);
            climateClientUnit.ToTable(table => table.HasCheckConstraint(Table("cliente_alarme_automatico_ck"), """
                ((climate_alarm_automatic_order IS NULL OR climate_alarm_automatic_order = 0) AND climate_alarm_order_assignee_id IS NULL)
                OR (climate_alarm_automatic_order IS NOT NULL AND climate_alarm_automatic_order = 1 AND climate_alarm_order_assignee_id IS NOT NULL)
                """));
        }
        else
        {
            model.Entity<Client>().Ignore(item => item.ClimatePersonType);
            model.Entity<ClientUnit>().Ignore(item => item.ClimatePhone).Ignore(item => item.ClimateNotes)
                .Ignore(item => item.ClimateAlarmAutomaticOrder).Ignore(item => item.ClimateAlarmOrderAssigneeId);
        }
        model.Entity<ClientUnit>().HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.Id });
        model.Entity<ClientUnit>().HasOne<Client>().WithMany().HasForeignKey(item => new { item.CompanyId, item.ClientId })
            .HasPrincipalKey(item => new { item.CompanyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<WorkOrder>().ToTable("ordem").HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.Id });
        model.Entity<WorkOrder>().HasAlternateKey(item => item.SequenceNumber).HasName(Table("ordem_numero_unico"));
        model.Entity<WorkOrder>().Property(item => item.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        model.Entity<WorkOrder>().Property(item => item.Version).IsConcurrencyToken();
        model.Entity<WorkOrder>().Property(item => item.Amount).HasPrecision(16, 2);
        model.Entity<WorkOrder>().HasOne<ClientUnit>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.ClientUnitId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<WorkOrder>().HasOne<Account>().WithMany().HasForeignKey(item => item.AssignedId).OnDelete(DeleteBehavior.Restrict);
        if (ProductSlug == "climatizacao")
        {
            var order = model.Entity<WorkOrder>();
            order.Property(item => item.ClimateDeadlineRules).HasColumnType("json");
            order.Property(item => item.ClimateTimingPriority).HasMaxLength(24);
        }
        else
        {
            var order = model.Entity<WorkOrder>();
            order.Ignore(item => item.ClimateEvidenceVersion);
            order.Ignore(item => item.ClimateRequireAttendancePhoto);
            order.Ignore(item => item.ClimateRequireCustomerSignature);
            order.Ignore(item => item.ClimateDeadlineRules);
            order.Ignore(item => item.ClimateTimingPriority);
            order.Ignore(item => item.ClimateArrivalDue);
            order.Ignore(item => item.ClimateResolutionDue);
            order.Ignore(item => item.ClimateArrivedAt);
            order.Ignore(item => item.ClimateResolvedAt);
        }
        if (ProductSlug == "seguranca")
        {
            var order = model.Entity<WorkOrder>();
            order.Property(item => item.SecurityKind).HasMaxLength(24);
            order.Property(item => item.SecurityInternalNotes).HasMaxLength(2000);
            order.Property(item => item.SecurityContent).HasColumnType("json");
            order.HasOne<InstalledSecurityAsset>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.SecurityAssetId })
                .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id })
                .HasConstraintName(Table("ordem_equipamento_seg_fk")).OnDelete(DeleteBehavior.Restrict);
        }
        else
        {
            model.Entity<WorkOrder>().Ignore(item => item.SecurityKind);
            model.Entity<WorkOrder>().Ignore(item => item.SecurityRequestedAt);
            model.Entity<WorkOrder>().Ignore(item => item.SecurityExecutionStartedAt);
            model.Entity<WorkOrder>().Ignore(item => item.SecurityEstimatedMinutes);
            model.Entity<WorkOrder>().Ignore(item => item.SecurityInternalNotes);
            model.Entity<WorkOrder>().Ignore(item => item.SecurityContent);
            model.Entity<WorkOrder>().Ignore(item => item.SecurityAssetId);
        }
        model.Entity<WorkEvent>().ToTable("ordem_evento").HasIndex(item => new { item.CompanyId, item.BranchId, item.OrderId, item.ActorId, item.OperationId }).IsUnique();
        model.Entity<WorkEvent>().Property(item => item.Values).HasColumnType("json");
        var approval = model.Entity<WorkApproval>();
        approval.ToTable("ordem_aprovacao").HasIndex(item => new { item.CompanyId, item.BranchId, item.OrderId, item.OperationId }).IsUnique();
        approval.HasIndex(item => new { item.CompanyId, item.BranchId, item.OrderId, item.Approved });
        approval.Property(item => item.Values).HasColumnType("json");
        approval.Property(item => item.Rules).HasColumnType("json");
        approval.Property(item => item.DecisionVersion).IsConcurrencyToken();
        approval.HasOne<WorkOrder>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.OrderId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<WorkEvent>().HasOne<WorkOrder>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.OrderId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        var appearance = model.Entity<CompanyAppearance>();
        appearance.ToTable("aparencia_empresa").HasKey(item => item.CompanyId);
        appearance.Property(item => item.DisplayName).HasMaxLength(80);
        appearance.Property(item => item.FieldName).HasMaxLength(60);
        appearance.Property(item => item.Color).HasMaxLength(7);
        appearance.Property(item => item.Description).HasMaxLength(800);
        appearance.Property(item => item.Logo).HasColumnType("mediumblob");
        appearance.Property(item => item.Version).IsConcurrencyToken();
        appearance.HasQueryFilter(item => item.CompanyId == CompanyId);
        model.Entity<WorkflowSettings>().ToTable("config_fluxo").HasIndex(item => new { item.CompanyId, item.Version }).IsUnique();
        model.Entity<WorkflowSettings>().Property(item => item.Rules).HasColumnType("json");
        DocumentModel.Configure(model, this);
        BranchFilter<IssuedStageDocument>(model);
        if (ProductSlug == "climatizacao")
            model.Entity<IssuedStageDocument>().Property(row => row.ClimateReportLayout).HasColumnType("json");
        else model.Entity<IssuedStageDocument>().Ignore(row => row.ClimateReportLayout);
        model.Entity<Reservation>().ToTable("reserva", table => table.HasCheckConstraint(Table("periodo_valido"), "ends > starts"));
        model.Entity<Reservation>().HasIndex(item => new { item.CompanyId, item.BranchId, item.Asset, item.Active, item.Starts, item.Ends });
        model.Entity<Reservation>().HasOne<WorkOrder>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.OrderId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<StockItem>().ToTable("estoque", table => table.HasCheckConstraint(Table("estoque_valido"), "balance >= 0"))
            .HasIndex(item => new { item.CompanyId, item.BranchId, item.Code }).IsUnique();
        model.Entity<StockItem>().Property(item => item.Version).IsConcurrencyToken();
        model.Entity<StockItem>().Property(item => item.Price).HasPrecision(16, 2);
        model.Entity<StockItem>().Property(item => item.Name).HasMaxLength(150);
        model.Entity<CatalogItem>().ToTable("cadastro_item").HasIndex(item => new { item.CompanyId, item.BranchId, item.Code }).IsUnique();
        model.Entity<CatalogItem>().Property(item => item.Code).HasMaxLength(150);
        model.Entity<CatalogItem>().Property(item => item.Name).HasMaxLength(150);
        model.Entity<CatalogItem>().Property(item => item.Detail).HasMaxLength(300);
        model.Entity<CatalogItem>().Property(item => item.Version).IsConcurrencyToken();
        model.Entity<Ticket>().ToTable("chamado").HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.Id });
        model.Entity<Ticket>().HasAlternateKey(item => item.SequenceNumber).HasName(Table("chamado_numero_unico"));
        model.Entity<Ticket>().Property(item => item.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        model.Entity<Ticket>().HasIndex(item => new { item.CompanyId, item.BranchId, item.Updated });
        model.Entity<Ticket>().HasIndex(item => new { item.CompanyId, item.BranchId, item.AuthorId, item.OpeningOperationId })
            .HasDatabaseName(Table("chamado_abertura_unica")).IsUnique();
        model.Entity<Ticket>().Property(item => item.OpeningHash).HasMaxLength(64);
        model.Entity<Ticket>().Property(item => item.Version).IsConcurrencyToken();
        model.Entity<Ticket>().HasOne<Account>().WithMany().HasForeignKey(item => item.AuthorId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<TicketMessage>().ToTable("mensagem_chamado").HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.Id });
        model.Entity<TicketMessage>().HasIndex(item => new { item.TicketId, item.Sequence }).IsUnique();
        model.Entity<TicketMessage>().HasOne<Ticket>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.TicketId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<TicketMessage>().HasOne<Account>().WithMany().HasForeignKey(item => item.AuthorId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<TicketFile>().ToTable("anexo_chamado").HasIndex(item => item.ObjectKey).IsUnique();
        model.Entity<TicketFile>().HasOne<TicketMessage>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.MessageId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<TicketHistory>().ToTable("historico_chamado");
        model.Entity<TicketHistory>().HasOne<Ticket>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.TicketId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Audit>().ToTable("auditoria").HasIndex(item => new { item.CompanyId, item.BranchId, item.Created });
        model.Entity<QueuedJob>().ToTable("fila").HasIndex(item => new { item.Done, item.Available });
        model.Entity<QueuedJob>().Property(item => item.Payload).HasColumnType("json");
        model.Entity<QueuedJob>().Property<string?>("OrderFromPayload").HasColumnType("varchar(36)")
            .HasComputedColumnSql("JSON_UNQUOTE(JSON_EXTRACT(payload, '$.order'))", stored: true);
        IntegrationModel.Configure(model, this);
        BranchFilter<CompanyIntegration>(model);
        BranchFilter<IntegrationCheck>(model);
        BranchFilter<IntegrationAttempt>(model);

        model.Entity<Account>().Property(item => item.Issuer).HasMaxLength(384).UseCollation("utf8mb4_bin");
        model.Entity<Account>().Property(item => item.Subject).HasMaxLength(150).UseCollation("utf8mb4_bin");
        model.Entity<Company>().Property(item => item.TaxId).HasMaxLength(20);
        model.Entity<Client>().Property(item => item.TaxId).HasMaxLength(20);
        model.Entity<Client>().Property(item => item.Name).HasMaxLength(150);
        model.Entity<Invitation>().Property(item => item.TokenHash).HasMaxLength(64).UseCollation("utf8mb4_bin");
        model.Entity<TicketFile>().Property(item => item.ObjectKey).HasMaxLength(255).UseCollation("utf8mb4_bin");
        model.Entity<StockItem>().Property(item => item.Code).HasMaxLength(300);
        model.Entity<Reservation>().Property(item => item.Asset).HasMaxLength(300);
        model.Entity<Membership>().Property(item => item.Permissions).HasConversion<PermissionConverter, PermissionComparer>().HasColumnType("json");
        model.Entity<Invitation>().Property(item => item.Permissions).HasConversion<PermissionConverter, PermissionComparer>().HasColumnType("json");

        model.Entity<Account>().HasQueryFilter(row => row.Id == ActorId || (Issuer != "" && row.Issuer == Issuer && row.Subject == Subject)
            || Memberships.Any(member => member.AccountId == row.Id));
        model.Entity<Company>().HasQueryFilter(row => Memberships.Any(member => member.CompanyId == row.Id && member.AccountId == ActorId && member.Active)
            || (SupportAgent && Tickets.Any(ticket => ticket.CompanyId == row.Id)));
        model.Entity<Branch>().HasQueryFilter(row => Memberships.Any(member => member.BranchId == row.Id && member.AccountId == ActorId && member.Active)
            || (SupportAgent && Tickets.Any(ticket => ticket.BranchId == row.Id)));
        model.Entity<Membership>().HasQueryFilter(row => row.AccountId == ActorId || (row.CompanyId == CompanyId && BranchIds.Contains(row.BranchId)));
        model.Entity<Invitation>().HasQueryFilter(row => (row.CompanyId == CompanyId && BranchIds.Contains(row.BranchId))
            || (InvitationHash != "" && VerifiedEmail != "" && row.TokenHash == InvitationHash && row.Email == VerifiedEmail));
        model.Entity<Client>().HasQueryFilter(row => row.CompanyId == CompanyId);
        model.Entity<WorkflowSettings>().HasQueryFilter(row => row.CompanyId == CompanyId);
        model.Entity<DocumentTemplate>().HasQueryFilter(row => row.CompanyId == CompanyId);
        model.Entity<DocumentRevision>().HasQueryFilter(row => row.CompanyId == CompanyId);
        model.Entity<WorkEvent>().HasQueryFilter(row => row.CompanyId == CompanyId && BranchIds.Contains(row.BranchId) && (!row.Clinical || row.BranchId == ClinicalBranch));
        model.Entity<QueuedJob>().HasQueryFilter(row => row.CompanyId == CompanyId && BranchIds.Contains(row.BranchId)
            && (!row.Kind.StartsWith("esocial.") || row.BranchId == ClinicalBranch));
        BranchFilter<ClientUnit>(model);
        ClientDirectoryModel.Configure(model, product.Slug == "sst", product.Slug is "seguranca" or "climatizacao");
        BranchFilter<ClientContact>(model);
        BranchFilter<ClientAddress>(model);
        BranchFilter<WorkOrder>(model);
        BranchFilter<WorkApproval>(model);
        BranchFilter<Reservation>(model);
        if (product.Slug == "locacao")
        {
            var day = new ValueConverter<DateOnly, DateTime>(value => value.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
            model.Entity<Reservation>().Property(row => row.Starts).HasConversion(day).HasColumnType("date");
            model.Entity<Reservation>().Property(row => row.Ends).HasConversion(day).HasColumnType("date");
            model.Entity<Reservation>().Property(row => row.DamageFee).HasPrecision(14, 2).HasDefaultValue(0m);
            model.Entity<Reservation>().Property(row => row.CleaningFee).HasPrecision(14, 2).HasDefaultValue(0m);
            RentalMaintenanceModel.Configure(model);
            RentalAssetModel.Configure(model);
            RentalCalendarModel.Configure(model);
            BranchFilter<RentalCalendarSettings>(model);
            BranchFilter<RentalCalendarItem>(model);
            RentalPlanModel.Configure(model, day);
            model.Entity<RentalPlan>().HasQueryFilter(row => row.CompanyId == CompanyId);
            model.Entity<RentalPlanInvoice>().HasQueryFilter(row => row.CompanyId == CompanyId);
            model.Entity<RentalPlanPayment>().HasQueryFilter(row => row.CompanyId == CompanyId);
            RentalScheduledReportModel.Configure(model, day);
            BranchFilter<RentalMaintenance>(model);
            BranchFilter<RentalAssetProfile>(model);
            BranchFilter<RentalAssetCategory>(model);
            BranchFilter<RentalLocation>(model);
            BranchFilter<RentalReportSchedule>(model);
            model.Entity<RentalReportFavorite>().HasQueryFilter(row => row.CompanyId == CompanyId
                && BranchIds.Contains(row.BranchId) && row.AccountId == ActorId);
            BranchFilter<RentalModuleSetting>(model);
            BranchFilter<RentalReportOccurrence>(model);
            RentalCommercialModel.Configure(model, day);
            BranchFilter<RentalRate>(model);
            BranchFilter<RentalQuote>(model);
            RentalBookingModel.Configure(model, day, Table("orcamento_locacao_escopo"), Table("reserva_unidade_escopo"));
            BranchFilter<RentalBooking>(model);
            BranchFilter<RentalBookingItem>(model);
            BranchFilter<RentalAmendment>(model);
            BranchFilter<RentalDelivery>(model);
            BranchFilter<RentalReturnedUnit>(model);
            RentalPublicCatalogModel.Configure(model, day);
            WorkshopReceivablesModel.Configure(model, this, day);
            WorkshopPurchaseModel.ConfigureSupplier(model);
            RentalPurchaseModel.Configure(model, this, day);
            WorkshopPayablesModel.Configure(model, this, day);
            WorkshopCashModel.Configure(model, this, day);
            RentalReminderModel.Configure(model, this);
            var closure = model.Entity<RentalClosureRequest>().ToTable("encerramento_conta");
            closure.HasIndex(row => new { row.CompanyId, row.BranchId, row.RequestedAt });
            closure.Property(row => row.Version).IsConcurrencyToken();
            BranchFilter<RentalClosureRequest>(model);
            RentalCashAccountModel.Configure(model, this);
            BranchFilter<RentalCashAccount>(model);
            BranchFilter<WorkshopSupplier>(model);
            BranchFilter<RentalPurchase>(model);
            BranchFilter<RentalPurchaseLine>(model);
            BranchFilter<RentalPurchaseReceipt>(model);
            BranchFilter<RentalPurchasedAsset>(model);
            BranchFilter<RentalClientDocument>(model);
            BranchFilter<RentalReminder>(model);
            BranchFilter<RentalDailyReminderSettings>(model);
            BranchFilter<RentalPublication>(model);
            BranchFilter<RentalStorefront>(model);
            BranchFilter<RentalPublishedEquipment>(model);
            BranchFilter<RentalPublicRequest>(model);
        }
        else
        {
            model.Ignore<RentalMaintenance>();
            model.Entity<Reservation>().Ignore(row => row.DamageFee);
            model.Entity<Reservation>().Ignore(row => row.CleaningFee);
            model.Ignore<RentalAssetProfile>();
            model.Ignore<RentalAssetCategory>();
            model.Ignore<RentalLocation>();
            model.Ignore<RentalReportSchedule>();
            model.Ignore<RentalReportFavorite>();
            model.Ignore<RentalModuleSetting>();
            model.Ignore<RentalCalendarSettings>();
            model.Ignore<RentalCalendarItem>();
            model.Ignore<RentalPlan>();
            model.Ignore<RentalPlanInvoice>();
            model.Ignore<RentalPlanPayment>();
            model.Ignore<RentalReportOccurrence>();
            model.Ignore<RentalRate>();
            model.Ignore<RentalQuote>();
            model.Ignore<RentalBooking>();
            model.Ignore<RentalBookingItem>();
            model.Ignore<RentalAmendment>();
            model.Ignore<RentalDelivery>();
            model.Ignore<RentalReturnedUnit>();
            model.Ignore<RentalPurchase>();
            model.Ignore<RentalPurchaseLine>();
            model.Ignore<RentalPurchaseReceipt>();
            model.Ignore<RentalPurchasedAsset>();
            model.Ignore<RentalClientDocument>();
            model.Ignore<RentalReminder>();
            model.Ignore<RentalDailyReminderSettings>();
            model.Ignore<RentalClosureRequest>();
            model.Entity<Company>().Ignore(row => row.RentalClosedAt);
            model.Ignore<RentalPublication>();
            model.Ignore<RentalStorefront>();
            model.Ignore<RentalPublishedEquipment>();
            model.Ignore<RentalPublicRequest>();
        }
        BranchFilter<StockItem>(model);
        BranchFilter<CatalogItem>(model);
        if (product.Slug == "energia-solar")
        {
            SolarSalesModel.Configure(model);
            BranchFilter<SolarConsumer>(model);
            BranchFilter<SolarReferenceBill>(model);
            BranchFilter<SolarPremise>(model);
            BranchFilter<SolarOpportunity>(model);
            SolarCommercialModel.Configure(model, Table("oportunidade_campanha_fk"));
            BranchFilter<SolarCommercialAsset>(model);
            BranchFilter<SolarCommercialRevision>(model);
            BranchFilter<SolarOpportunityEvent>(model);
            BranchFilter<SolarOrderIntake>(model);
            SolarEngineeringModel.Configure(model);
            BranchFilter<SolarCatalogItem>(model);
            BranchFilter<SolarGenerationReference>(model);
            BranchFilter<SolarSizingScenario>(model);
            BranchFilter<SolarLayout>(model);
            BranchFilter<SolarComparison>(model);
            SolarProposalModel.Configure(model, this);
            BranchFilter<SolarProposal>(model);
            BranchFilter<SolarProposalRevision>(model);
            SolarProjectModel.Configure(model);
            BranchFilter<SolarAcceptance>(model);
            BranchFilter<SolarProject>(model);
            BranchFilter<SolarInstallationTask>(model);
            BranchFilter<SolarInstallationPhoto>(model);
            SolarTechnicalDocumentModel.Configure(model);
            BranchFilter<SolarTechnicalDocument>(model);
            BranchFilter<SolarTechnicalRevision>(model);
            SolarConnectionModel.Configure(model);
            BranchFilter<SolarConnection>(model);
            BranchFilter<SolarConnectionEntry>(model);
            SolarHandoverModel.Configure(model, this);
            BranchFilter<SolarHandover>(model);
            SolarTermSignatureModel.Configure(model, this);
            BranchFilter<SolarTermSignature>(model);
            SolarMetaModel.Configure(model);
            BranchFilter<SolarMetaConnection>(model);
            BranchFilter<SolarMetaLead>(model);
            SolarTrackingModel.Configure(model);
            BranchFilter<SolarProposalMeasurement>(model);
            SolarCompanyExportModel.Configure(model, this);
            BranchFilter<SolarCompanyExport>(model);
            BranchFilter<SolarCompanyExportPart>(model);
            SolarPlanModel.Configure(model);
            model.Entity<SolarPlanInvoice>().HasQueryFilter(row => row.CompanyId == CompanyId);
            model.Entity<SolarCouponRedemption>().HasQueryFilter(row => row.CompanyId == CompanyId);
            var purge = model.Entity<SolarCompanyPurgeReceipt>().ToTable("empresa_exclusao_solar");
            purge.Property(row => row.Id).ValueGeneratedNever();
        }
        else
        {
            model.Ignore<SolarConsumer>();
            model.Ignore<SolarReferenceBill>();
            model.Ignore<SolarPremise>();
            model.Ignore<SolarOpportunity>();
            model.Ignore<SolarCommercialAsset>();
            model.Ignore<SolarCommercialRevision>();
            model.Ignore<SolarOpportunityEvent>();
            model.Ignore<SolarOrderIntake>();
            model.Ignore<SolarCatalogItem>();
            model.Ignore<SolarGenerationReference>();
            model.Ignore<SolarSizingScenario>();
            model.Ignore<SolarLayout>();
            model.Ignore<SolarComparison>();
            model.Ignore<SolarProposal>();
            model.Ignore<SolarProposalRevision>();
            model.Ignore<SolarAcceptance>();
            model.Ignore<SolarProject>();
            model.Ignore<SolarInstallationTask>();
            model.Ignore<SolarInstallationPhoto>();
            model.Ignore<SolarTechnicalDocument>();
            model.Ignore<SolarTechnicalRevision>();
            model.Ignore<SolarConnection>();
            model.Ignore<SolarConnectionEntry>();
            model.Ignore<SolarHandover>();
            model.Ignore<SolarTermSignature>();
            model.Ignore<SolarMetaConnection>();
            model.Ignore<SolarMetaLead>();
            model.Ignore<SolarProposalMeasurement>();
            model.Ignore<SolarCompanyExport>();
            model.Ignore<SolarCompanyExportPart>();
            model.Ignore<SolarCompanyPurgeReceipt>();
            if (product.Slug is "climatizacao" or "extintores" or "agua-e-gas")
            {
                SolarPlanModel.Configure(model, solar: false);
                model.Entity<SolarPlanInvoice>().HasQueryFilter(row => row.CompanyId == CompanyId);
            }
            else
            {
                model.Ignore<SolarPlanOffer>();
                model.Ignore<SolarPlanInvoice>();
            }
            model.Ignore<SolarPlanCoupon>();
            model.Ignore<SolarCouponRedemption>();
        }
        if (product.Slug == "agua-e-gas")
        {
            model.Entity<StockItem>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id })
                .HasName(Table("estoque_escopo_unico"));
            var price = model.Entity<WaterPrice>().ToTable("preco_entrega");
            price.HasIndex(row => new { row.CompanyId, row.BranchId, row.ProductId, row.DistrictKey, row.StartsOn }).IsUnique();
            price.HasOne<StockItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProductId })
                .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
            price.Property(row => row.District).HasMaxLength(100);
            price.Property(row => row.DistrictKey).HasMaxLength(100).UseCollation("utf8mb4_bin");
            price.Property(row => row.StartsOn).HasConversion(day => day.ToDateTime(TimeOnly.MinValue), date => DateOnly.FromDateTime(date)).HasColumnType("date");
            price.Property(row => row.Exchange).HasPrecision(16, 2);
            price.Property(row => row.WithoutExchange).HasPrecision(16, 2);
            price.Property(row => row.SingleSale).HasPrecision(16, 2);
            price.Property(row => row.DeliveryFee).HasPrecision(16, 2);
            price.Property(row => row.Version).IsConcurrencyToken();
            BranchFilter<WaterPrice>(model);
            WaterInventoryModel.Configure(model, this);
            BranchFilter<WaterProductProfile>(model);
            BranchFilter<WaterStockMovement>(model);
            BranchFilter<WaterStockCost>(model);
            BranchFilter<WaterSupplier>(model);
            BranchFilter<WaterPurchase>(model);
            WaterVesselModel.Configure(model, this);
            BranchFilter<WaterVesselType>(model);
            BranchFilter<WaterVesselProduct>(model);
            BranchFilter<WaterVesselMovement>(model);
            BranchFilter<WaterVesselLoan>(model);
            WaterSupplyModel.Configure(model, this);
            WaterDocumentDeliveryModel.Configure(model, this);
            BranchFilter<WaterDocumentDelivery>(model);
            BranchFilter<WaterSupplyContract>(model);
            BranchFilter<WaterSupplyQuote>(model);
            BranchFilter<WaterSupplyOrder>(model);
            BranchFilter<WaterSupplyCharge>(model);
            var waterFinanceDate = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
            WorkshopReceivablesModel.Configure(model, this, waterFinanceDate);
            WorkshopPayablesModel.Configure(model, this, waterFinanceDate);
            WorkshopCashModel.Configure(model, this, waterFinanceDate);
            WaterCounterModel.Configure(model, this, waterFinanceDate);
            BranchFilter<WaterCounterSale>(model);
            WaterPublicOrderModel.Configure(model, this, waterFinanceDate);
            BranchFilter<WaterPublicLink>(model);
            BranchFilter<WaterPublicLinkProduct>(model);
            BranchFilter<WaterPublicRequest>(model);
            WaterDeliveryRouteModel.Configure(model, this, waterFinanceDate);
            BranchFilter<WaterDeliveryRoute>(model);
            BranchFilter<WaterDeliveryStop>(model);
            WorkshopAttachmentModel.Configure(model, water: true);
            BranchFilter<WorkshopAttachment>(model);
            WaterRouteSettlementModel.Configure(model, this, waterFinanceDate);
            BranchFilter<WaterRouteSettlement>(model);
            WaterDocumentBrandModel.Configure(model, this);
        }
        else
        {
            model.Ignore<WaterDocumentBrandRevision>();
            model.Ignore<WaterPrice>();
            model.Ignore<WaterProductProfile>();
            model.Ignore<WaterStockMovement>();
            model.Ignore<WaterStockCost>();
            model.Ignore<WaterSupplier>();
            model.Ignore<WaterPurchase>();
            model.Ignore<WaterVesselType>();
            model.Ignore<WaterVesselProduct>();
            model.Ignore<WaterVesselMovement>();
            model.Ignore<WaterVesselLoan>();
            model.Ignore<WaterSupplyContract>();
            model.Ignore<WaterSupplyQuote>();
            model.Ignore<WaterDocumentDelivery>();
            model.Ignore<WaterSupplyOrder>();
            model.Ignore<WaterSupplyCharge>();
            model.Ignore<WaterCounterSale>();
            model.Ignore<WaterPublicLink>();
            model.Ignore<WaterPublicLinkProduct>();
            model.Ignore<WaterPublicRequest>();
            model.Ignore<WaterDeliveryRoute>();
            model.Ignore<WaterDeliveryStop>();
            model.Ignore<WaterRouteSettlement>();
        }
        if (product.Slug is "agua-e-gas" or "extintores")
        {
            ReceivablePixModel.Configure(model, this);
            ReceivableReminderModel.Configure(model,
                new ValueConverter<DateOnly, DateTime>(value => value.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value)));
            BranchFilter<ReceivablePixSettings>(model);
            BranchFilter<ReceivablePixCharge>(model);
            BranchFilter<ReceivableReminderPolicy>(model);
            BranchFilter<ReceivableReminderNotice>(model);
        }
        else
        {
            model.Ignore<ReceivablePixSettings>();
            model.Ignore<ReceivablePixCharge>();
            model.Ignore<ReceivableReminderPolicy>();
            model.Ignore<ReceivableReminderNotice>();
        }
        if (product.Slug == "climatizacao")
        {
            ClimateModelConfiguration.Configure(model);
            ClimateProcedureModel.Configure(model);
            ClimateSitePmocModel.Configure(model);
            ClimateOrderPartNeedModel.Configure(model);
            BranchFilter<ClimateOrderPartNeed>(model);
            ClimateOrderOpeningModel.Configure(model);
            BranchFilter<ClimateOrderOpening>(model);
            BranchFilter<ClimateOrderDraft>(model);
            BranchFilter<ClimateSiteMaintenanceEdition>(model);
            BranchFilter<ClimateSitePmoc>(model);
            BranchFilter<ClimateSitePmocEdition>(model);
            ClimateMaintenancePlanModel.Configure(model);
            BranchFilter<ClimateMaintenancePlan>(model);
            BranchFilter<ClimateMaintenancePlanRevision>(model);
            BranchFilter<ClimateMaintenanceApplication>(model);
            BranchFilter<ClimateMeterReading>(model);
            ClimateCommercialModel.Configure(model);
            ClimatePortalModel.Configure(model);
            ClimateCustomerAccessModel.Configure(model);
            BranchFilter<ClimateCustomerAccess>(model);
            BranchFilter<ClimateCustomerSession>(model);
            ClimateFeedbackModel.Configure(model);
            model.Entity<ClimateFeedbackWindow>().HasQueryFilter(row => row.CompanyId == CompanyId);
            BranchFilter<ClimateFeedbackSettings>(model);
            BranchFilter<ClimateFeedbackInvitation>(model);
            BranchFilter<ClimatePortalLink>(model);
            ClimateQrModel.Configure(model);
            BranchFilter<ClimateQrLink>(model);
            BranchFilter<ClimateQrRequest>(model);
            ClimateMonitoringModel.Configure(model);
            ClimateSitradModel.Configure(model);
            ClimateMonitoringBillingModel.Configure(model);
            BranchFilter<ClimateMonitoringSubscription>(model);
            BranchFilter<ClimateMonitoringSubscriptionPoint>(model);
            BranchFilter<ClimateMonitoringInvoice>(model);
            BranchFilter<ClimateSensor>(model);
            BranchFilter<ClimateSitradConnection>(model);
            BranchFilter<ClimateSitradPoint>(model);
            BranchFilter<ClimateBoard>(model);
            BranchFilter<ClimateReading>(model);
            BranchFilter<ClimateAlarmRule>(model);
            BranchFilter<ClimateAlarm>(model);
            BranchFilter<ClimateOpportunity>(model);
            ClimateQuotePaymentModel.Configure(model);
            BranchFilter<ClimateQuotePaymentSettings>(model);
            BranchFilter<ClimateQuotePaymentAudit>(model);
            BranchFilter<ClimateQuote>(model);
            BranchFilter<ClimateQuoteEvent>(model);
            BranchFilter<ClimateProcedure>(model);
            BranchFilter<ClimateProcedureRevision>(model);
            BranchFilter<ClimateOrderProcedure>(model);
            BranchFilter<ClimatePlace>(model);
            BranchFilter<ClimateRoom>(model);
            BranchFilter<ClimateModel>(model);
            model.Entity<ClimateModelFavorite>().HasQueryFilter(row => row.CompanyId == CompanyId
                && BranchIds.Contains(row.BranchId) && row.AccountId == ActorId);
            BranchFilter<ClimateReference>(model);
            BranchFilter<ClimateEquipment>(model);
            ClimateImportModel.Configure(model);
            BranchFilter<ClimateAssetImport>(model);
            BranchFilter<ClimateOrderEquipment>(model);
            BranchFilter<ClimateContract>(model);
            BranchFilter<ClimateContractRenewal>(model);
            BranchFilter<ClimateRenewalSignature>(model);
            BranchFilter<ClimateContractAsset>(model);
            BranchFilter<ClimateRoutine>(model);
            BranchFilter<ClimateRoutineRun>(model);
            BranchFilter<ClimateVisit>(model);
            ClimateServiceVisitModel.Configure(model);
            BranchFilter<ClimateServiceVisit>(model);
            BranchFilter<ClimateServiceVisitOrder>(model);
            ClimateBillingModel.Configure(model);
            ClimateOwnAccountModel.Configure(model);
            BranchFilter<ClimateOwnAccount>(model);
            ClimateHardwareModel.Configure(model);
            BranchFilter<ClimateHardwareOrder>(model);
            BranchFilter<ClimateHardwareLine>(model);
            BranchFilter<ClimateHardwareEvent>(model);
            var climateProfile = model.Entity<ClimateCompanyProfile>();
            climateProfile.ToTable("perfil_documental_clima").HasKey(row => row.CompanyId);
            climateProfile.Property(row => row.DocumentContact).HasMaxLength(110);
            climateProfile.Property(row => row.ProviderDetails).HasColumnType("json");
            climateProfile.Property(row => row.TechnicalResponsible).HasMaxLength(150);
            climateProfile.Property(row => row.ProfessionalRegistration).HasMaxLength(100);
            climateProfile.Property(row => row.PreventiveMode).HasMaxLength(20);
            climateProfile.Property(row => row.QuoteStyle).HasMaxLength(20);
            climateProfile.Property(row => row.OrderReportPolicy).HasColumnType("json");
            climateProfile.Property(row => row.DeadlineRules).HasColumnType("json");
            climateProfile.Property(row => row.AlarmOrderOptions).HasColumnType("json");
            climateProfile.Property(row => row.Version).IsConcurrencyToken();
            climateProfile.HasOne<Company>().WithMany().HasForeignKey(row => row.CompanyId).OnDelete(DeleteBehavior.Restrict);
            climateProfile.HasQueryFilter(row => row.CompanyId == CompanyId);
            ClimateTechnicianModel.Configure(model);
            BranchFilter<ClimateTechnician>(model);
            ClimateServiceCatalogModel.Configure(model);
            BranchFilter<ClimateCatalogService>(model);
            ClimatePeriodReportModel.Configure(model);
            BranchFilter<ClimatePeriodReport>(model);
            BranchFilter<ClimatePeriodReportOrder>(model);
            ClimateClosingModel.Configure(model);
            BranchFilter<ClimateClosing>(model);
            BranchFilter<ClimateClosingOrder>(model);
            BranchFilter<ClimateBill>(model);
            BranchFilter<ClimateBillRecurrence>(model);
            BranchFilter<ClimateSettlement>(model);
            ClimateWarrantyModel.Configure(model);
            BranchFilter<ClimateWarranty>(model);
            BranchFilter<ClimateWarrantyPolicy>(model);
            ClimateRecordedVisitModel.Configure(model);
            BranchFilter<ClimateRecordedVisit>(model);
            BranchFilter<ClimateRecordedVisitBatch>(model);
            BranchFilter<ClimateRecordedVisitBatchOrder>(model);
            BranchFilter<ClimateVisitEvidence>(model);
            ClimateStockModel.Configure(model, Table("peca_produto_origem_fk"));
            BranchFilter<ClimatePart>(model);
            BranchFilter<ClimateStockMovement>(model);
            ClimateCostModel.Configure(model);
            BranchFilter<ClimateCostEntry>(model);
            BranchFilter<ClimateCommissionRule>(model);
            BranchFilter<ClimateCostRates>(model);
        }
        else
        {
            model.Ignore<ClimateHardwareOffer>();
            model.Ignore<ClimateHardwareOfferRevision>();
            model.Ignore<ClimateHardwareOrder>();
            model.Ignore<ClimateHardwareLine>();
            model.Ignore<ClimateHardwareEvent>();
            model.Ignore<ClimateCompanyProfile>();
            model.Ignore<ClimateTechnician>();
            model.Ignore<ClimateCatalogService>();
            model.Ignore<ClimatePeriodReport>();
            model.Ignore<ClimatePeriodReportOrder>();
            model.Ignore<ClimatePlace>();
            model.Ignore<ClimateRoom>();
            model.Ignore<ClimateModel>();
            model.Ignore<ClimateModelFavorite>();
            model.Ignore<ClimateReference>();
            model.Ignore<ClimateEquipment>();
            model.Ignore<ClimateAssetImport>();
            model.Ignore<ClimateOrderEquipment>();
            model.Ignore<ClimateContract>();
            model.Ignore<ClimateContractRenewal>();
            model.Ignore<ClimateRenewalSignature>();
            model.Ignore<ClimateContractAsset>();
            model.Ignore<ClimateRoutine>();
            model.Ignore<ClimateProcedure>();
            model.Ignore<ClimateSiteMaintenanceEdition>();
            model.Ignore<ClimateSitePmoc>();
            model.Ignore<ClimateOrderPartNeed>();
            model.Ignore<ClimateOrderOpening>();
            model.Ignore<ClimateOrderDraft>();
            model.Ignore<ClimateSitePmocEdition>();
            model.Ignore<ClimateMaintenancePlan>();
            model.Ignore<ClimateMaintenancePlanRevision>();
            model.Ignore<ClimateMaintenanceApplication>();
            model.Ignore<ClimateMeterReading>();
            model.Ignore<ClimateOpportunity>();
            model.Ignore<ClimateQuote>();
            model.Ignore<ClimateQuotePaymentSettings>();
            model.Ignore<ClimateQuotePaymentAudit>();
            model.Ignore<ClimateQuoteEvent>();
            model.Ignore<ClimatePortalLink>();
            model.Ignore<ClimateCustomerAccess>();
            model.Ignore<ClimateCustomerSession>();
            model.Ignore<ClimateFeedbackSettings>();
            model.Ignore<ClimateFeedbackInvitation>();
            model.Ignore<ClimateFeedbackWindow>();
            model.Ignore<ClimateQrLink>();
            model.Ignore<ClimateQrRequest>();
            model.Ignore<ClimateSensor>();
            model.Ignore<ClimateSitradConnection>();
            model.Ignore<ClimateSitradPoint>();
            model.Ignore<ClimateMonitoringSubscription>();
            model.Ignore<ClimateMonitoringSubscriptionPoint>();
            model.Ignore<ClimateMonitoringInvoice>();
            model.Ignore<ClimateBoard>();
            model.Ignore<ClimateReading>();
            model.Ignore<ClimateAlarmRule>();
            model.Ignore<ClimateAlarm>();
            model.Ignore<ClimateProcedureRevision>();
            model.Ignore<ClimateOrderProcedure>();
            model.Ignore<ClimateRoutineRun>();
            model.Ignore<ClimateVisit>();
            model.Ignore<ClimateServiceVisit>();
            model.Ignore<ClimateServiceVisitOrder>();
            model.Ignore<ClimateBill>();
            model.Ignore<ClimateClosing>();
            model.Ignore<ClimateClosingOrder>();
            model.Ignore<ClimateBillRecurrence>();
            model.Ignore<ClimateSettlement>();
            model.Ignore<ClimateWarranty>();
            model.Ignore<ClimateWarrantyPolicy>();
            model.Ignore<ClimateRecordedVisit>();
            model.Ignore<ClimateRecordedVisitBatch>();
            model.Ignore<ClimateRecordedVisitBatchOrder>();
            model.Ignore<ClimateVisitEvidence>();
            model.Ignore<ClimatePart>();
            model.Ignore<ClimateStockMovement>();
            model.Ignore<ClimateCostEntry>();
            model.Ignore<ClimateCommissionRule>();
            model.Ignore<ClimateCostRates>();
        }
        if (product.Slug is "climatizacao" or "extintores")
        {
            TeamAccessModelMapping.Configure(model, climate: product.Slug == "climatizacao");
            model.Entity<TeamAccessModel>().Property(row => row.Permissions)
                .HasConversion<PermissionConverter, PermissionComparer>().HasColumnType("json");
            BranchFilter<TeamAccessModel>(model);
            BranchFilter<TeamInvitationModel>(model);
        }
        else
        {
            model.Ignore<TeamAccessModel>();
            model.Ignore<TeamInvitationModel>();
        }
        BranchFilter<Audit>(model);
        BranchFilter<InvitationUnit>(model);
        BranchFilter<PermissionProfile>(model);
        BranchFilter<Ticket>(model, support: true);
        BranchFilter<TicketMessage>(model, support: true);
        BranchFilter<TicketFile>(model, support: true);
        BranchFilter<TicketHistory>(model, support: true);

        if (product.Slug == "sst")
        {
            SstStructureModel.Configure(model, this);
            SstPreventionModel.Configure(model, this);
            SstInspectionModel.Configure(model);
            SstDeviationModel.Configure(model, this);
            SstRiskObservationModel.Configure(model, this);
            SstAccidentModel.Configure(model);
            SstPpeModel.Configure(model);
            SstPpePurchaseModel.Configure(model);
            SstPpeSignatureModel.Configure(model);
            SstTrainingModel.Configure(model);
            SstPortalModel.Configure(model);
            SstAgendaModel.Configure(model);
            SstRelationshipsModel.Configure(model);
            var sstBillingDate = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
            WorkshopReceivablesModel.Configure(model, this, sstBillingDate);
            SstProjectMonthModel.Configure(model, this, sstBillingDate);
            SstEncountersModel.Configure(model);
            SstExamsModel.Configure(model);
            SstPcmsoModel.Configure(model);
            SstCertificatesModel.Configure(model);
            SstWorkScheduleModel.Configure(model);
            SstFapModel.Configure(model);
            SstExposureModel.Configure(model);
            SstInssBenefitModel.Configure(model);
            SstArchiveModel.Configure(model, this);
            SstTechnicalReportModel.Configure(model, this);
            SstEsocialModel.Configure(model);
            SstEsocialEventModel.Configure(model);
            SstErgonomicModel.Configure(model, this);
            SstCipaModel.Configure(model);
            BranchFilter<SstCipaCycle>(model);
            BranchFilter<SstCipaCandidate>(model);
            BranchFilter<SstCipaElector>(model);
            BranchFilter<SstCipaBallot>(model);
            BranchFilter<SstCipaHistory>(model);
            BranchFilter<SstCipaFile>(model);
            SstWorkPermitModel.Configure(model);
            BranchFilter<SstCriticalActivity>(model);
            BranchFilter<SstWorkPermit>(model);
            BranchFilter<SstWorkPermitEvent>(model);
            SstComplaintModel.Configure(model);
            BranchFilter<SstComplaintChannel>(model);
            BranchFilter<SstComplaintReviewer>(model);
            BranchFilter<SstComplaint>(model);
            BranchFilter<SstComplaintEvent>(model);
            BranchFilter<SstComplaintEvidence>(model);
            BranchFilter<SstErgonomicAssessment>(model);
            BranchFilter<SstErgonomicRevision>(model);
            BranchFilter<SstErgonomicRiskLink>(model);
            SstQuestionnaireModel.Configure(model);
            SstSmtpModel.Configure(model);
            BranchFilter<SstQuestionnaire>(model);
            BranchFilter<SstQuestionnairePass>(model);
            BranchFilter<SstQuestionnaireText>(model);
            BranchFilter<SstSmtpProfile>(model);
            BranchFilter<SstSmtpTest>(model);
            BranchFilter<SstEsocialEvent>(model);
            BranchFilter<SstEsocialEventRevision>(model);
            BranchFilter<SstEsocialEventJob>(model);
            BranchFilter<SstEsocialProfile>(model);
            BranchFilter<SstEsocialCheck>(model);
            BranchFilter<SstTechnicalReport>(model);
            BranchFilter<SstTechnicalRevision>(model);
            BranchFilter<SstArchiveDocument>(model);
            BranchFilter<SstArchiveRevision>(model);
            BranchFilter<SstArchiveRule>(model);
            BranchFilter<SstArchiveAppliedRule>(model);
            BranchFilter<SstArchiveRuleRecipient>(model);
            BranchFilter<SstArchiveMail>(model);
            BranchFilter<SstEstablishment>(model);
            BranchFilter<SstRole>(model);
            BranchFilter<SstWorker>(model);
            BranchFilter<SstWorkSchedule>(model);
            BranchFilter<SstThirdParty>(model);
            BranchFilter<SstWorkerCpfKey>(model);
            BranchFilter<SstGroup>(model);
            BranchFilter<SstGroupImport>(model);
            BranchFilter<SstExternalEnvironment>(model);
            BranchFilter<SstGroupRole>(model);
            BranchFilter<SstGroupWorker>(model);
            BranchFilter<SstOrderExposure>(model);
            BranchFilter<SstWorkerImport>(model);
            BranchFilter<SstWorkerTransfer>(model);
            BranchFilter<SstWorkerTransferItem>(model);
            BranchFilter<SstRisk>(model);
            BranchFilter<SstPreventionAction>(model);
            BranchFilter<SstActionEvidence>(model);
            BranchFilter<SstRiskProgram>(model);
            BranchFilter<SstProgramRevision>(model);
            BranchFilter<SstChecklist>(model);
            BranchFilter<SstChecklistRevision>(model);
            BranchFilter<SstInspection>(model);
            BranchFilter<SstDeviationCategory>(model);
            BranchFilter<SstDeviationGoal>(model);
            BranchFilter<SstRiskObservation>(model);
            BranchFilter<SstInspectionEvidence>(model);
            BranchFilter<SstAccident>(model);
            BranchFilter<SstAccidentEvidence>(model);
            BranchFilter<SstAccidentDraft>(model);
            BranchFilter<SstPpeLot>(model);
            BranchFilter<SstPpeDelivery>(model);
            BranchFilter<SstPpeMovement>(model);
            BranchFilter<SstPpeKit>(model);
            BranchFilter<SstPpeKitItem>(model);
            BranchFilter<SstPpeKitIssue>(model);
            BranchFilter<SstPpePurchase>(model);
            BranchFilter<SstPpePurchaseItem>(model);
            BranchFilter<SstPpePurchaseReceipt>(model);
            BranchFilter<SstPpePurchaseReceiptItem>(model);
            BranchFilter<SstPpeSignature>(model);
            BranchFilter<SstTrainingGroup>(model);
            BranchFilter<SstTrainingCourse>(model);
            BranchFilter<SstTraining>(model);
            BranchFilter<SstTrainingParticipant>(model);
            BranchFilter<SstTrainingFile>(model);
            BranchFilter<SstPortalCourse>(model);
            BranchFilter<SstTrainingRequestPass>(model);
            BranchFilter<SstPortalRevision>(model);
            BranchFilter<SstPortalEnrollment>(model);
            BranchFilter<SstAgendaActivity>(model);
            BranchFilter<SstObligationDismissal>(model);
            BranchFilter<SstProfessional>(model);
            BranchFilter<SstInstructorState>(model);
            BranchFilter<SstInstructorCourse>(model);
            BranchFilter<SstProject>(model);
            BranchFilter<SstProjectMonth>(model);
            BranchFilter<SstProjectFile>(model);
            BranchFilter<SstProjectNegotiation>(model);
            BranchFilter<SstTrainingInstructor>(model);
            model.Entity<SstClinicalGrant>().HasQueryFilter(row => row.AccountId == ActorId || row.CompanyId == CompanyId && BranchIds.Contains(row.BranchId));
            model.Entity<SstEncounter>().HasQueryFilter(row => row.CompanyId == CompanyId && row.BranchId == ClinicalBranch);
            model.Entity<SstEncounterBill>().HasQueryFilter(row => row.CompanyId == CompanyId && row.BranchId == ClinicalBranch);
            model.Entity<SstEncounterFile>().HasQueryFilter(row => row.CompanyId == CompanyId && row.BranchId == ClinicalBranch);
            BranchFilter<SstExam>(model);
            BranchFilter<SstExamValueRevision>(model);
            BranchFilter<SstExamContact>(model);
            BranchFilter<SstExamNotice>(model);
            model.Entity<SstAudiometry>().HasQueryFilter(row => row.CompanyId == CompanyId && row.BranchId == ClinicalBranch);
            model.Entity<SstExamClassification>().HasQueryFilter(row => row.CompanyId == CompanyId && row.BranchId == ClinicalBranch);
            BranchFilter<SstPcmsoProgram>(model);
            model.Entity<SstPcmsoCat>().HasQueryFilter(row => row.CompanyId == CompanyId && row.BranchId == ClinicalBranch);
            model.Entity<SstPcmsoFollowup>().HasQueryFilter(row => row.CompanyId == CompanyId && row.BranchId == ClinicalBranch);
            model.Entity<SstPcmsoDisease>().HasQueryFilter(row => row.CompanyId == CompanyId && row.BranchId == ClinicalBranch);
            model.Entity<SstPcmsoAnnualIssue>().HasQueryFilter(row => row.CompanyId == CompanyId && row.BranchId == ClinicalBranch);
            BranchFilter<SstPcmsoRevision>(model);
            BranchFilter<SstPcmsoExam>(model);
            BranchFilter<SstPcmsoNoticeSetting>(model);
            BranchFilter<SstPcmsoEmployerNotice>(model);
            model.Entity<SstCertificate>().HasQueryFilter(row => row.CompanyId == CompanyId && row.BranchId == ClinicalBranch);
            model.Entity<SstCertificateFile>().HasQueryFilter(row => row.CompanyId == CompanyId && row.BranchId == ClinicalBranch);
        }
        else
        {
            model.Ignore<SstEstablishment>();
            model.Ignore<SstRole>();
            model.Ignore<SstWorker>();
            model.Ignore<SstWorkSchedule>();
            model.Ignore<SstThirdParty>();
            model.Ignore<SstWorkerCpfKey>();
            model.Ignore<SstGroup>();
            model.Ignore<SstGroupImport>();
            model.Ignore<SstExternalEnvironment>();
            model.Ignore<SstGroupRole>();
            model.Ignore<SstGroupWorker>();
            model.Ignore<SstOrderExposure>();
            model.Ignore<SstWorkerImport>();
            model.Ignore<SstWorkerTransfer>();
            model.Ignore<SstWorkerTransferItem>();
            model.Ignore<SstRisk>();
            model.Ignore<SstRiskMatrix>();
            model.Ignore<SstRiskMatrixRevision>();
            model.Ignore<SstPreventionAction>();
            model.Ignore<SstActionEvidence>();
            model.Ignore<SstRiskProgram>();
            model.Ignore<SstProgramRevision>();
            model.Ignore<SstChecklist>();
            model.Ignore<SstChecklistRevision>();
            model.Ignore<SstInspection>();
            model.Ignore<SstDeviationCategory>();
            model.Ignore<SstDeviationGoal>();
            model.Ignore<SstRiskObservation>();
            model.Ignore<SstInspectionEvidence>();
            model.Ignore<SstAccident>();
            model.Ignore<SstAccidentEvidence>();
            model.Ignore<SstAccidentDraft>();
            model.Ignore<SstPpeLot>();
            model.Ignore<SstPpeDelivery>();
            model.Ignore<SstPpeMovement>();
            model.Ignore<SstPpeKit>();
            model.Ignore<SstPpeKitItem>();
            model.Ignore<SstPpeKitIssue>();
            model.Ignore<SstPpePurchase>();
            model.Ignore<SstPpePurchaseItem>();
            model.Ignore<SstPpePurchaseReceipt>();
            model.Ignore<SstPpePurchaseReceiptItem>();
            model.Ignore<SstPpeSignature>();
            model.Ignore<SstTrainingGroup>();
            model.Ignore<SstTrainingCourse>();
            model.Ignore<SstTraining>();
            model.Ignore<SstTrainingParticipant>();
            model.Ignore<SstTrainingFile>();
            model.Ignore<SstPortalCourse>();
            model.Ignore<SstTrainingRequestPass>();
            model.Ignore<SstPortalRevision>();
            model.Ignore<SstPortalEnrollment>();
            model.Ignore<SstAgendaActivity>();
            model.Ignore<SstObligationDismissal>();
            model.Ignore<SstProfessional>();
            model.Ignore<SstInstructorState>();
            model.Ignore<SstInstructorCourse>();
            model.Ignore<SstProject>();
            model.Ignore<SstProjectMonth>();
            model.Ignore<SstProjectFile>();
            model.Ignore<SstProjectNegotiation>();
            model.Ignore<SstArchiveDocument>();
            model.Ignore<SstArchiveRevision>();
            model.Ignore<SstArchiveRule>();
            model.Ignore<SstArchiveAppliedRule>();
            model.Ignore<SstArchiveRuleRecipient>();
            model.Ignore<SstArchiveMail>();
            model.Ignore<SstTechnicalReport>();
            model.Ignore<SstTechnicalRevision>();
            model.Ignore<SstEsocialProfile>();
            model.Ignore<SstEsocialEvent>();
            model.Ignore<SstEsocialEventRevision>();
            model.Ignore<SstEsocialEventJob>();
            model.Ignore<SstErgonomicAssessment>();
            model.Ignore<SstErgonomicRevision>();
            model.Ignore<SstErgonomicArchiveLink>();
            model.Ignore<SstErgonomicRiskLink>();
            model.Ignore<SstQuestionnaire>();
            model.Ignore<SstQuestionnairePass>();
            model.Ignore<SstQuestionnaireText>();
            model.Ignore<SstSmtpProfile>();
            model.Ignore<SstSmtpTest>();
            model.Ignore<SstCipaCycle>();
            model.Ignore<SstCipaCandidate>();
            model.Ignore<SstCipaElector>();
            model.Ignore<SstCipaBallot>();
            model.Ignore<SstCipaHistory>();
            model.Ignore<SstCipaFile>();
            model.Ignore<SstCriticalActivity>();
            model.Ignore<SstWorkPermit>();
            model.Ignore<SstWorkPermitEvent>();
            model.Ignore<SstComplaintChannel>();
            model.Ignore<SstComplaintReviewer>();
            model.Ignore<SstComplaint>();
            model.Ignore<SstComplaintEvent>();
            model.Ignore<SstComplaintEvidence>();
            model.Ignore<SstEsocialCheck>();
            model.Ignore<SstTrainingInstructor>();
            model.Ignore<SstClinicalGrant>();
            model.Ignore<SstEncounter>();
            model.Ignore<SstEncounterBill>();
            model.Ignore<SstEncounterFile>();
            model.Ignore<SstExam>();
            model.Ignore<SstExamValueRevision>();
            model.Ignore<SstExamContact>();
            model.Ignore<SstExamNotice>();
            model.Ignore<SstAudiometry>();
            model.Ignore<SstExamClassification>();
            model.Ignore<SstPcmsoProgram>();
            model.Ignore<SstPcmsoCat>();
            model.Ignore<SstPcmsoFollowup>();
            model.Ignore<SstPcmsoDisease>();
            model.Ignore<SstPcmsoAnnualIssue>();
            model.Ignore<SstPcmsoRevision>();
            model.Ignore<SstPcmsoExam>();
            model.Ignore<SstPcmsoNoticeSetting>();
            model.Ignore<SstPcmsoEmployerNotice>();
            model.Ignore<SstCertificate>();
            model.Ignore<SstCertificateFile>();
        }

        if (product.Slug == "extintores")
        {
            ExtinguisherModel.Configure(model, this);
            ExtinguisherRouteModel.Configure(model, this);
            var documentIdentity = model.Entity<WorkshopDocumentIdentity>();
            documentIdentity.ToTable("marca_documentos_oficina").HasKey(row => row.CompanyId);
            documentIdentity.Property(row => row.Logo).HasColumnType("mediumblob");
            documentIdentity.Property(row => row.Version).IsConcurrencyToken();
            documentIdentity.HasOne<Company>().WithMany().HasForeignKey(row => row.CompanyId).OnDelete(DeleteBehavior.Restrict);
            documentIdentity.HasQueryFilter(row => row.CompanyId == CompanyId);
            WorkshopCounterModel.Configure(model, this);
            WorkshopQuoteModel.Configure(model, this);
            WorkshopServiceCatalogModel.Configure(model, this);
            BranchFilter<WorkshopInboundInvoice>(model);
            BranchFilter<WorkshopCatalogService>(model);
            WorkshopCertificateLinkModel.Configure(model, this);
            BranchFilter<WorkshopCertificateLink>(model);
            BranchFilter<WorkshopCertificateDelivery>(model);
            BranchFilter<WorkshopQuote>(model);
            BranchFilter<WorkshopQuoteLine>(model);
            BranchFilter<WorkshopCounterSale>(model);
            BranchFilter<WorkshopCounterItem>(model);
            BranchFilter<ExtinguisherRoute>(model);
            BranchFilter<WorkshopCarrier>(model);
            WorkshopAuxiliaryModel.Configure(model);
            BranchFilter<WorkshopAuxiliary>(model);
            WorkshopAttachmentModel.Configure(model);
            BranchFilter<WorkshopAttachment>(model);
            BranchFilter<WorkshopExpensePlan>(model);
            BranchFilter<ExtinguisherRouteStop>(model);
            BranchFilter<ExtinguisherReceipt>(model);
            BranchFilter<ExtinguisherAssetProfile>(model);
            BranchFilter<ExtinguisherReceiptItem>(model);
            BranchFilter<ExtinguisherInspection>(model);
            BranchFilter<ExtinguisherAppointment>(model);
            BranchFilter<ExtinguisherOrderOpening>(model);
            BranchFilter<ExtinguisherVisitGroup>(model);
            BranchFilter<ExtinguisherVisitState>(model);
            BranchFilter<ExtinguisherRechargeDelivery>(model);
            BranchFilter<ExtinguisherAgendaDelivery>(model);
            BranchFilter<ExtinguisherBookingAttempt>(model);
            BranchFilter<ExtinguisherRechargePlan>(model);
            BranchFilter<ExtinguisherRechargeOccurrence>(model);
            BranchFilter<WorkshopMaterial>(model);
            BranchFilter<WorkshopServiceItem>(model);
            BranchFilter<WorkshopMaterialMovement>(model);
            BranchFilter<WorkshopCount>(model);
            BranchFilter<WorkshopCountItem>(model);
            BranchFilter<WorkshopSeal>(model);
            BranchFilter<WorkshopSupplier>(model);
            BranchFilter<WorkshopPurchase>(model);
            BranchFilter<WorkshopPurchaseLine>(model);
            BranchFilter<WorkshopPurchaseReceipt>(model);
        }
        else
        {
            model.Ignore<ExtinguisherReceipt>();
            model.Ignore<ExtinguisherAssetProfile>();
            model.Ignore<ExtinguisherReceiptItem>();
            model.Ignore<ExtinguisherInspection>();
            model.Ignore<ExtinguisherAppointment>();
            model.Ignore<ExtinguisherOrderOpening>();
            model.Ignore<WorkshopDocumentIdentity>();
            model.Ignore<ExtinguisherVisitGroup>();
            model.Ignore<ExtinguisherVisitState>();
            model.Ignore<ExtinguisherRechargeDelivery>();
            model.Ignore<ExtinguisherAgendaDelivery>();
            model.Ignore<ExtinguisherBookingAttempt>();
            model.Ignore<ExtinguisherRoute>();
            model.Ignore<WorkshopCarrier>();
            model.Ignore<WorkshopAuxiliary>();
            if (ProductSlug != "agua-e-gas") model.Ignore<WorkshopAttachment>();
            model.Ignore<WorkshopExpensePlan>();
            model.Ignore<ExtinguisherRouteStop>();
            model.Ignore<WorkshopCounterSale>();
            model.Ignore<WorkshopCounterItem>();
            model.Ignore<WorkshopQuote>();
            model.Ignore<WorkshopCatalogService>();
            model.Ignore<WorkshopQuoteLine>();
            model.Entity<WorkOrder>().Ignore(row => row.RequiresWorkshopQuote);
            model.Ignore<ExtinguisherRechargePlan>();
            model.Ignore<ExtinguisherRechargeOccurrence>();
            model.Ignore<WorkshopMaterial>();
            model.Ignore<WorkshopServiceItem>();
            model.Ignore<WorkshopMaterialMovement>();
            model.Ignore<WorkshopCount>();
            model.Ignore<WorkshopCountItem>();
            model.Ignore<WorkshopSeal>();
            model.Ignore<WorkshopCertificateLink>();
            model.Ignore<WorkshopCertificateDelivery>();
            if (product.Slug != "locacao") model.Ignore<WorkshopSupplier>();
            model.Ignore<WorkshopPurchase>();
            model.Ignore<WorkshopPurchaseLine>();
            model.Ignore<WorkshopPurchaseReceipt>();
            model.Ignore<WorkshopInboundInvoice>();
        }
        if (WorkshopEmployee.Supports(product.Slug))
        {
            WorkshopEmployeeModel.Configure(model, product.Slug == "agua-e-gas" ? WorkshopEmployee.WaterTable : WorkshopEmployee.WorkshopTable);
            BranchFilter<WorkshopEmployee>(model);
        }
        else model.Ignore<WorkshopEmployee>();
        if (product.Slug == "climatizacao")
        {
            ClimateFiscalRulesModel.Configure(model);
            BranchFilter<ClimateFiscalRules>(model);
            BranchFilter<ClimateDpsSeries>(model);
        }
        else
        {
            model.Ignore<ClimateFiscalRules>();
            model.Ignore<ClimateDpsSeries>();
        }
        if (product.Slug is "extintores" or "agua-e-gas" or "climatizacao")
        {
            FiscalModel.Configure(model, this, product.Slug);
            BranchFilter<FiscalDraft>(model);
            BranchFilter<FiscalAttempt>(model);
            BranchFilter<FiscalIssuer>(model);
            BranchFilter<NfseSubmission>(model);
        }
        else
        {
            model.Ignore<FiscalDraft>();
            model.Ignore<FiscalAttempt>();
            model.Ignore<FiscalIssuer>();
            model.Ignore<NfseSubmission>();
        }

        if (product.Slug is "extintores" or "agua-e-gas") BranchFilter<NfeSubmission>(model);
        else model.Ignore<NfeSubmission>();

        if (product.Slug == "extintores")
        {
            BranchFilter<NfeInvalidation>(model);
            NfeInvalidationModel.Configure(model, this);
        }
        else model.Ignore<NfeInvalidation>();

        if (product.Slug != "locacao")
        {
            model.Ignore<RentalLateChargePolicy>();
            model.Ignore<RentalFinancialCategory>();
            model.Ignore<RentalDreAdjustment>();
            model.Ignore<RentalCashAccount>();
            if (model.Model.FindEntityType(typeof(WorkshopCashEntry)) is not null)
                model.Entity<WorkshopCashEntry>().Ignore(row => row.CashAccountId);
            if (model.Model.FindEntityType(typeof(WorkshopReceiptPayment)) is not null)
                model.Entity<WorkshopReceiptPayment>().Ignore(row => row.CashAccountId);
            if (model.Model.FindEntityType(typeof(WorkshopPayablePayment)) is not null)
                model.Entity<WorkshopPayablePayment>().Ignore(row => row.CashAccountId);
        }
        else
        {
            BranchFilter<RentalFinancialCategory>(model);
            BranchFilter<RentalDreAdjustment>(model);
            BranchFilter<RentalLateChargePolicy>(model);
        }

        if (product.Slug is "extintores" or "agua-e-gas" or "locacao")
        {
            BranchFilter<WorkshopPayable>(model);
            BranchFilter<WorkshopPayablePart>(model);
            BranchFilter<WorkshopPayablePayment>(model);
            BranchFilter<WorkshopCashEntry>(model);
            BranchFilter<WorkshopCashClosing>(model);
        }
        else
        {
            model.Ignore<WorkshopPayable>();
            model.Ignore<WorkshopPayablePart>();
            model.Ignore<WorkshopPayablePayment>();
            model.Ignore<WorkshopCashEntry>();
            model.Ignore<WorkshopCashClosing>();
        }

        if (product.Slug is "locacao" or "seguranca")
        {
            var batch = model.Entity<DirectoryImportBatch>()
                .ToTable(product.Slug == "locacao" ? "importacao_csv_locacao" : "importacao_clientes");
            batch.Property(row => row.Id).ValueGeneratedNever();
            batch.Property(row => row.Number).HasColumnType("smallint unsigned");
            batch.Property(row => row.Kind).HasMaxLength(20);
            batch.Property(row => row.Author).HasMaxLength(150);
            batch.Property(row => row.Results).HasColumnType("json");
            batch.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
            batch.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
                .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
            BranchFilter<DirectoryImportBatch>(model);
        }
        else model.Ignore<DirectoryImportBatch>();

        if (product.Slug == "seguranca")
        {
            SecurityModel.Configure(model, this);
            SecuritySubscriptionModel.Configure(model, this);
            SecurityFleetModel.Configure(model, this);
            SecurityPmocModel.Configure(model, this);
            BranchFilter<SecurityPmocDraft>(model);
            BranchFilter<SecurityPmocEdition>(model);
            BranchFilter<SecurityFleetVehicle>(model);
            BranchFilter<SecurityFleetUse>(model);
            BranchFilter<SecurityFleetServiceRecord>(model);
            SecurityReportDeliveryModel.Configure(model, this);
            BranchFilter<SecurityReportDelivery>(model);
            BranchFilter<SecurityReportDeliverySettings>(model);
            BranchFilter<SecuritySite>(model);
            BranchFilter<InstalledSecuritySystem>(model);
            BranchFilter<InstalledSecurityAsset>(model);
            BranchFilter<SecurityOccurrence>(model);
            BranchFilter<SecurityOccurrenceAction>(model);
            BranchFilter<SecurityOccurrenceReopening>(model);
            BranchFilter<SecurityPart>(model);
            BranchFilter<SecurityPartMovement>(model);
            var service = model.Entity<SecurityService>();
            service.ToTable("servico_tecnico");
            service.HasAlternateKey(item => item.SequenceNumber).HasName(Table("servico_numero_unico"));
            service.Property(item => item.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
            service.Property(item => item.Name).HasMaxLength(150);
            service.Property(item => item.Description).HasMaxLength(400);
            service.Property(item => item.Version).IsConcurrencyToken();
            service.HasIndex(item => new { item.CompanyId, item.BranchId, item.Name }).IsUnique();
            BranchFilter<SecurityService>(model);
            var orderAsset = model.Entity<SecurityOrderAsset>();
            orderAsset.ToTable("ordem_equipamento");
            orderAsset.HasKey(item => new { item.CompanyId, item.BranchId, item.OrderId, item.AssetId });
            orderAsset.Property(item => item.SequenceNumber).HasColumnType("smallint unsigned");
            orderAsset.Property(item => item.Name).HasMaxLength(150);
            orderAsset.Property(item => item.Serial).HasMaxLength(100);
            orderAsset.Property(item => item.Site).HasMaxLength(150);
            orderAsset.HasOne<WorkOrder>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.OrderId })
                .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).HasConstraintName(Table("ordem_equipamento_ordem_fk"))
                .OnDelete(DeleteBehavior.Restrict);
            orderAsset.HasOne<InstalledSecurityAsset>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.AssetId })
                .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).HasConstraintName(Table("ordem_equipamento_instalado_fk"))
                .OnDelete(DeleteBehavior.Restrict);
            BranchFilter<SecurityOrderAsset>(model);
            SecurityVisitModel.Configure(model, this);
            BranchFilter<SecurityChecklist>(model);
            BranchFilter<SecurityChecklistRevision>(model);
            BranchFilter<SecurityMaintenancePlan>(model);
            BranchFilter<SecurityVisit>(model);
            SecurityQuoteModel.Configure(model, this);
            BranchFilter<SecurityQuote>(model);
            BranchFilter<SecurityQuoteEquipment>(model);
            BranchFilter<SecurityQuoteEvent>(model);
            SecurityContractModel.Configure(model, this);
            BranchFilter<SecurityContract>(model);
            BranchFilter<SecurityContractEvent>(model);
            BranchFilter<SecurityContractPlan>(model);
            SecurityReceivableModel.Configure(model, this);
            BranchFilter<SecurityReceivableOrigin>(model);
        }
        else
        {
            model.Ignore<SecurityPmocDraft>();
            model.Ignore<SecurityPmocEdition>();
            model.Ignore<SecurityFleetVehicle>();
            model.Ignore<SecurityFleetUse>();
            model.Ignore<SecurityFleetServiceRecord>();
            model.Ignore<SecuritySubscriptionTerms>();
            model.Ignore<SecuritySubscriptionRequest>();
            model.Ignore<SecuritySite>();
            model.Ignore<SecurityService>();
            model.Ignore<SecurityOrderAsset>();
            model.Ignore<SecurityReportDelivery>();
            model.Ignore<SecurityReportDeliverySettings>();
            model.Ignore<InstalledSecuritySystem>();
            model.Ignore<InstalledSecurityAsset>();
            model.Ignore<SecurityOccurrence>();
            model.Ignore<SecurityOccurrenceAction>();
            model.Ignore<SecurityOccurrenceReopening>();
            model.Ignore<SecurityPart>();
            model.Ignore<SecurityPartMovement>();
            model.Ignore<SecurityChecklist>();
            model.Ignore<SecurityChecklistRevision>();
            model.Ignore<SecurityMaintenancePlan>();
            model.Ignore<SecurityVisit>();
            model.Ignore<SecurityQuote>();
            model.Ignore<SecurityQuoteEquipment>();
            model.Ignore<SecurityQuoteEvent>();
            model.Ignore<SecurityContract>();
            model.Ignore<SecurityContractEvent>();
            model.Ignore<SecurityContractPlan>();
            model.Ignore<SecurityReceivableOrigin>();
        }

        if (product.Slug == "dedetizacao")
        {
            PestMonitoringModel.Configure(model);
            PestStockModel.Configure(model);
            PestVisitModel.Configure(model);
            PestRouteModel.Configure(model);
            PestCommercialModel.Configure(model);
            PestIntakeModel.Configure(model, this);
            PestServicePlaceModel.Configure(model);
            var receivableDate = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
            WorkshopReceivablesModel.Configure(model, this, receivableDate);
            PestBillingModel.Configure(model, receivableDate);
            PestRecurringClosureModel.Configure(model, receivableDate);
            PestEquipmentModel.Configure(model);
            PestDocumentModel.Configure(model, this);
            PestExpenseModel.Configure(model, this, receivableDate);
            PestCashPositionModel.Configure(model, receivableDate);
            PestCommissionModel.Configure(model, this, receivableDate);
            BranchFilter<PestAsset>(model);
            BranchFilter<PestInspection>(model);
            BranchFilter<PestStockLot>(model);
            BranchFilter<PestStockMovement>(model);
            BranchFilter<PestProductPurchase>(model);
            BranchFilter<PestServiceCost>(model);
            BranchFilter<PestLotFile>(model);
            BranchFilter<PestVisit>(model);
            BranchFilter<PestFieldResource>(model);
            BranchFilter<PestResourceMember>(model);
            BranchFilter<PestRoute>(model);
            BranchFilter<PestRouteStop>(model);
            BranchFilter<PestOpportunity>(model);
            BranchFilter<PestIntakeForm>(model);
            BranchFilter<PestIntakeRequest>(model);
            BranchFilter<PestConversation>(model);
            BranchFilter<PestServicePlace>(model);
            BranchFilter<PestQuote>(model);
            BranchFilter<PestReceivableOrigin>(model);
            BranchFilter<PestRecurringClosure>(model);
            BranchFilter<PestEquipment>(model);
            BranchFilter<PestEquipmentReview>(model);
            BranchFilter<PestEquipmentUse>(model);
            BranchFilter<PestDocument>(model);
            BranchFilter<PestDocumentFile>(model);
            BranchFilter<PestCashPosition>(model);
            BranchFilter<PestExpenseSupplier>(model);
            BranchFilter<PestExpenseCategory>(model);
            BranchFilter<PestExpense>(model);
            BranchFilter<PestExpensePart>(model);
            BranchFilter<PestExpensePayment>(model);
            BranchFilter<PestExpenseFile>(model);
            BranchFilter<PestCommissionClosing>(model);
            BranchFilter<PestCommissionClosingItem>(model);
            BranchFilter<PestCommissionPayout>(model);
        }
        else
        {
            model.Ignore<PestAsset>();
            model.Ignore<PestInspection>();
            model.Ignore<PestStockLot>();
            model.Ignore<PestStockMovement>();
            model.Ignore<PestProductPurchase>();
            model.Ignore<PestServiceCost>();
            model.Ignore<PestLotFile>();
            model.Ignore<PestVisit>();
            model.Ignore<PestFieldResource>();
            model.Ignore<PestResourceMember>();
            model.Ignore<PestRoute>();
            model.Ignore<PestRouteStop>();
            model.Ignore<PestOpportunity>();
            model.Ignore<PestIntakeForm>();
            model.Ignore<PestIntakeRequest>();
            model.Ignore<PestConversation>();
            model.Ignore<PestServicePlace>();
            model.Entity<ClientAddress>().Ignore(row => row.PestType);
            model.Ignore<PestQuote>();
            model.Ignore<PestReceivableOrigin>();
            model.Ignore<PestRecurringClosure>();
            model.Ignore<PestEquipment>();
            model.Ignore<PestEquipmentReview>();
            model.Ignore<PestEquipmentUse>();
            model.Ignore<PestDocument>();
            model.Ignore<PestDocumentFile>();
            model.Ignore<PestCashPosition>();
            model.Ignore<PestExpenseSupplier>();
            model.Ignore<PestExpenseCategory>();
            model.Ignore<PestExpense>();
            model.Ignore<PestExpensePart>();
            model.Ignore<PestExpensePayment>();
            model.Ignore<PestExpenseFile>();
            model.Ignore<PestCommissionClosing>();
            model.Ignore<PestCommissionClosingItem>();
            model.Ignore<PestCommissionPayout>();
            model.Entity<WorkOrder>().Ignore(row => row.UsesPestStock);
        }
        if (product.Slug is "extintores" or "dedetizacao" or "agua-e-gas" or "seguranca" or "locacao" or "sst")
        {
            BranchFilter<WorkshopReceivable>(model);
            BranchFilter<WorkshopReceivablePart>(model);
            BranchFilter<WorkshopReceiptPayment>(model);
        }
        else
        {
            model.Ignore<WorkshopReceivable>();
            model.Ignore<WorkshopReceivablePart>();
            model.Ignore<WorkshopReceiptPayment>();
        }

        if (ExpansionProducts.Includes(ProductSlug))
        {
            var records = model.Entity<ExpansionRecord>();
            records.ToTable("modulo_registro");
            records.Property(row => row.Kind).HasMaxLength(64);
            records.Property(row => row.Name).HasMaxLength(240);
            records.Property(row => row.State).HasMaxLength(64);
            records.Property(row => row.Data).HasColumnType("json");
            records.Property(row => row.Version).IsConcurrencyToken();
            records.HasIndex(row => new { row.CompanyId, row.BranchId, row.Kind, row.Archived, row.Changed });
            BranchFilter<ExpansionRecord>(model);

            var events = model.Entity<ExpansionEvent>();
            events.ToTable("modulo_evento");
            events.Property(row => row.Fingerprint).HasMaxLength(64);
            events.Property(row => row.Action).HasMaxLength(80);
            events.Property(row => row.State).HasMaxLength(64);
            events.HasIndex(row => new { row.CompanyId, row.BranchId, row.AuthorId, row.OperationId }).IsUnique();
            events.HasIndex(row => new { row.RecordId, row.Created });
            events.HasOne<ExpansionRecord>().WithMany().HasForeignKey(row => row.RecordId).OnDelete(DeleteBehavior.Restrict);
            BranchFilter<ExpansionEvent>(model);

            var files = model.Entity<ExpansionFile>();
            files.ToTable("modulo_anexo");
            files.Property(row => row.Field).HasMaxLength(64);
            files.Property(row => row.Name).HasMaxLength(240);
            files.Property(row => row.ContentType).HasMaxLength(100);
            files.Property(row => row.Content).HasColumnType("mediumblob");
            files.HasOne<ExpansionRecord>().WithMany().HasForeignKey(row => row.RecordId).OnDelete(DeleteBehavior.Restrict);
            BranchFilter<ExpansionFile>(model);
        }
        else
        {
            model.Ignore<ExpansionRecord>();
            model.Ignore<ExpansionEvent>();
            model.Ignore<ExpansionFile>();
        }

        foreach (var entity in model.Model.GetEntityTypes().ToArray())
        {
            var builder = model.Entity(entity.ClrType);
            builder.ToTable(Table(entity.GetTableName()!));
            if (typeof(IBranchRecord).IsAssignableFrom(entity.ClrType))
            {
                builder.HasOne(typeof(Branch)).WithMany().HasForeignKey("CompanyId", "BranchId")
                    .HasPrincipalKey("CompanyId", "Id").OnDelete(DeleteBehavior.Restrict);
            }
            else if (typeof(ICompanyRecord).IsAssignableFrom(entity.ClrType))
            {
                builder.HasOne(typeof(Company)).WithMany().HasForeignKey("CompanyId").OnDelete(DeleteBehavior.Restrict);
            }

            foreach (var property in entity.GetProperties())
                property.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(property.Name));
        }
    }

    private void BranchFilter<T>(ModelBuilder model, bool support = false) where T : class, IBranchRecord
    {
        if (support)
            model.Entity<T>().HasQueryFilter(row => SupportAgent || (row.CompanyId == CompanyId && BranchIds.Contains(row.BranchId)));
        else
            model.Entity<T>().HasQueryFilter(row => row.CompanyId == CompanyId && BranchIds.Contains(row.BranchId));
    }

    private sealed class PermissionConverter() : ValueConverter<string[], string>(
        list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
        json => JsonSerializer.Deserialize<string[]>(json, (JsonSerializerOptions?)null) ?? Array.Empty<string>());
    private sealed class PermissionComparer() : ValueComparer<string[]>((a, b) => a!.SequenceEqual(b!),
        list => list.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)), list => list.ToArray());
    private sealed class UtcDateTime() : ValueConverter<DateTimeOffset, DateTime>(
        value => value.UtcDateTime, value => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)));
}

public sealed class ProductModelCacheKey : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime) => (context.GetType(), ((TonniDb)context).Prefix, designTime);
}

public sealed class DesignContext : IDesignTimeDbContextFactory<TonniDb>
{
    public TonniDb CreateDbContext(string[] args) => new(
        (DbContextOptions<TonniDb>)TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_MIGRATION_DATABASE") ?? "Server=127.0.0.1;Database=tonni_core;User ID=tonni_design").Options,
        Products.Find(Environment.GetEnvironmentVariable("TONNI_PRODUCT")) ?? Products.All[0]);
}
