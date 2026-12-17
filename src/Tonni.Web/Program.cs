using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Tonni.Web;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
var config = builder.Configuration;
var product = Products.Find(config["Tonni:Product"]);
var expansionEnabled = ExpansionProducts.Enabled(config["Tonni:ExpansionMode"]);
var expansionProduct = ExpansionProducts.Includes(product?.Slug);
var meetingMedia = product?.Slug == "videoconferencia"
    ? new ExpansionMeetingMedia(config["Tonni:Media:Endpoint"], config["Tonni:Media:Key"], config["Tonni:Media:Secret"], builder.Environment.IsDevelopment())
    : null;
if (product is null && !string.IsNullOrWhiteSpace(config["Tonni:Product"]))
    throw new InvalidOperationException("Configure um segmento Tonni válido.");
if (expansionProduct && !expansionEnabled)
    throw new InvalidOperationException("Os novos segmentos exigem a ativação conjunta no ambiente.");
if (product is null && builder.Environment.IsDevelopment())
    builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();

builder.Services.AddHttpContextAccessor();
builder.Services.AddRazorPages(options =>
{
    if (expansionProduct)
    {
        options.Conventions.AddPageRoute("/Expansion", "/gestao/{resource?}/{id:guid?}");
        options.Conventions.AddPageRoute("/ExpansionEdit", "/gestao/{resource}/novo");
        options.Conventions.AddPageRoute("/ExpansionEdit", "/gestao/{resource}/{id:guid}/editar");
        if (product?.Slug == "oticas") options.Conventions.AddPageRoute("/OpticalTracking", "/acompanhar");
        if (product?.Slug == "logistica")
        {
            options.Conventions.AddPageRoute("/DepositorPortal", "/depositante");
            options.Conventions.AddPageRoute("/DriverDeliveries", "/motorista");
            options.Conventions.AddPageRoute("/DriverDeliveries", "/acompanhar-entrega");
        }
        if (product?.Slug == "contabilidade") options.Conventions.AddPageRoute("/AccountingPortal", "/portal-contabil");
        if (product?.Slug == "editais")
        {
            options.Conventions.AddPageRoute("/PublicTenders", "/consulta");
            options.Conventions.AddPageRoute("/TenderDetail", "/consulta/{taxId}/{year:int}/{sequence:int}");
        }
        if (product?.Slug == "videoconferencia")
        {
            options.Conventions.AddPageRoute("/ExpansionMeeting", "/sala/{id:guid}");
            options.Conventions.AddPageRoute("/ExpansionMeetingGuest", "/participar/{code}");
            options.Conventions.AddPageRoute("/ExpansionGuestChat", "/chat-convidado/{guest:guid}");
        }
    }
    options.Conventions.AddPageRoute("/Support", "/atendimento/{id:guid?}");
    options.Conventions.AddPageRoute("/MyAccount", "/conta/seguranca");
    options.Conventions.AddPageRoute("/EmailChange", "/confirmar-email");
    if (product?.Slug == "dedetizacao")
    {
        options.Conventions.AddPageRoute("/PestAssetDirectory", "/areas-pragas/{id:guid?}");
        options.Conventions.AddPageRoute("/PestAssetForm", "/areas-pragas/novo");
        options.Conventions.AddPageRoute("/PestAssetForm", "/areas-pragas/{id:guid}/editar");
        options.Conventions.AddPageRoute("/PestInspectionDirectory", "/mip/{id:guid?}");
        options.Conventions.AddPageRoute("/PestInspectionForm", "/mip/novo");
        options.Conventions.AddPageRoute("/PestInspectionForm", "/mip/{id:guid}/editar");
        options.Conventions.AddPageRoute("/PestStockDirectory", "/produtos/{id:guid?}");
        options.Conventions.AddPageRoute("/PestPurchaseRecord", "/produtos/{id:guid}/compras/nova");
        options.Conventions.AddPageRoute("/PestPurchaseRecord", "/produtos/{id:guid}/compras/{compra:guid}");
        options.Conventions.AddPageRoute("/PestStockForm", "/produtos/novo");
        options.Conventions.AddPageRoute("/PestStockForm", "/produtos/{id:guid}/editar");
        foreach (var path in new[] { "/visitas", "/retornos" })
        {
            options.Conventions.AddPageRoute("/PestVisitDirectory", path + "/{id:guid?}");
            options.Conventions.AddPageRoute("/PestVisitForm", path + "/novo");
            options.Conventions.AddPageRoute("/PestVisitForm", path + "/{id:guid}/editar");
        }
        options.Conventions.AddPageRoute("/PestResources", "/veiculos/{id:guid?}");
        options.Conventions.AddPageRoute("/PestResourceForm", "/veiculos/novo");
        options.Conventions.AddPageRoute("/PestResourceForm", "/veiculos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/PestRoutes", "/rotas/{id:guid?}");
        options.Conventions.AddPageRoute("/PestRouteForm", "/rotas/novo");
        options.Conventions.AddPageRoute("/PestRouteForm", "/rotas/{id:guid}/editar");
        options.Conventions.AddPageRoute("/PestOpportunities", "/oportunidades/{id:guid?}");
        options.Conventions.AddPageRoute("/PestOpportunityForm", "/oportunidades/novo");
        options.Conventions.AddPageRoute("/PestOpportunityForm", "/oportunidades/{id:guid}/editar");
        options.Conventions.AddPageRoute("/PestIntakeForm", PestIntake.Path + "/novo");
        options.Conventions.AddPageRoute("/PestIntakeForm", PestIntake.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/PestConversations", "/oportunidades/{id:guid}/conversas");
        options.Conventions.AddPageRoute("/PestConversationForm", "/oportunidades/{id:guid}/conversas/novo");
        options.Conventions.AddPageRoute("/PestConversationForm", "/oportunidades/{id:guid}/conversas/{conversa:guid}/editar");
        options.Conventions.AddPageRoute("/PestQuotes", "/orcamentos/{id:guid?}");
        options.Conventions.AddPageRoute("/PestQuoteForm", "/orcamentos/novo");
        options.Conventions.AddPageRoute("/PestQuoteForm", "/orcamentos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/PestEquipmentDirectory", "/equipamentos/{id:guid?}");
        options.Conventions.AddPageRoute("/PestEquipmentForm", "/equipamentos/novo");
        options.Conventions.AddPageRoute("/PestEquipmentForm", "/equipamentos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/PestOrderEquipment", "/equipamentos/ordem/{ordem:guid}");
        options.Conventions.AddPageRoute("/PestDocumentLibrary", "/laudos/{id:guid?}");
        options.Conventions.AddPageRoute("/PestDocumentForm", "/laudos/novo");
        options.Conventions.AddPageRoute("/PestDocumentForm", "/laudos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/PestFinanceDashboardPage", PestReports.FinanceDashboardPath);
        options.Conventions.AddPageRoute("/PestFinanceAnalysisPage", PestReports.FinanceAnalysisPath);
        options.Conventions.AddPageRoute("/PestRecurringDirectoryPage", PestRecurringContracts.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/PestRecurringClosureForm", PestRecurringContracts.Path + "/{id:guid}/encerrar");
        options.Conventions.AddPageRoute("/PestCashPositionsPage", PestCashPositions.Path);
        options.Conventions.AddPageRoute("/PestCashPositionForm", PestCashPositions.Path + "/novo");
        options.Conventions.AddPageRoute("/PestCashPositionForm", PestCashPositions.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/PestExpenseDirectory", "/financeiro/{id:guid?}");
        options.Conventions.AddPageRoute("/PestExpenseForm", "/financeiro/novo");
        options.Conventions.AddPageRoute("/PestExpenseForm", "/financeiro/{id:guid}/editar");
        const string catalog = "/financeiro/{resource:regex(^(fornecedores|categorias)$)}";
        options.Conventions.AddPageRoute("/PestExpenseCatalogDirectory", catalog + "/{id:guid?}");
        options.Conventions.AddPageRoute("/PestExpenseCatalogForm", catalog + "/novo");
        options.Conventions.AddPageRoute("/PestExpenseCatalogForm", catalog + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/PestCommissionDirectory", PestCommissionClosings.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/PestCommissionForm", PestCommissionClosings.Path + "/novo");
        options.Conventions.AddPageRoute("/PestReportDirectory", "/relatorios/atendimento");
        options.Conventions.AddPageRoute("/PestClientReportDirectory", PestReports.ClientPath);
        options.Conventions.AddPageRoute("/PestOriginReportDirectory", PestReports.OriginPath);
        options.Conventions.AddPageRoute("/PestProductCostDirectory", PestReports.ProductCostPath);
        options.Conventions.AddPageRoute("/PestServiceCosts", PestReports.ProductCostPath + "/servicos");
        options.Conventions.AddPageRoute("/PestServiceCostForm", PestReports.ProductCostPath + "/servicos/novo");
        options.Conventions.AddPageRoute("/PestServiceCostForm", PestReports.ProductCostPath + "/servicos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/WorkshopReceivableForm", "/contas-a-receber/nova");
        options.Conventions.AddPageRoute("/WorkshopReceivablePaymentForm", "/contas-a-receber/{id:guid}/parcelas/{number:int}/baixar");
        options.Conventions.AddPageRoute("/WorkshopReceivables", "/inadimplencia");
    }
    else
    {
        foreach (var page in new[] { "/PestIntakeDirectory", "/PestIntakeForm", "/PestIntakeInbox", "/PestIntakePublic", "/PestFinanceDashboardPage", "/PestFinanceAnalysisPage", "/PestCashPositionsPage", "/PestCashPositionForm", "/PestRecurringDirectoryPage", "/PestRecurringClosureForm", "/PestExpenseCatalogDirectory", "/PestExpenseCatalogForm" })
            options.Conventions.AddPageRouteModelConvention(page, model => model.Selectors.Clear());
    }
    if (product?.Slug == "sst")
    {
        options.Conventions.AddPageRoute("/SstStructureForm", "/{recurso:regex(^(empregadores|setores|trabalhadores|ghe|ambientes-externos|terceiros)$)}/novo");
        options.Conventions.AddPageRoute("/SstStructureForm", "/{recurso:regex(^trabalhadores$)}/{id:guid}/vincular");
        options.Conventions.AddPageRoute("/SstRiskMatrixForm", SstPrevention.RiskMatricesPath + "/nova");
        options.Conventions.AddPageRoute("/SstPreventionForm", "/{recurso:regex(^(inventario-riscos|acoes|pgr)$)}/novo");
        options.Conventions.AddPageRoute("/SstErgonomicDirectory", "/ergonomia/{id:guid?}");
        options.Conventions.AddPageRoute("/SstErgonomicForm", "/ergonomia/novo");
        options.Conventions.AddPageRoute("/SstErgonomicForm", "/ergonomia/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstQuestionnaireDirectory", SstQuestionnaires.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/SstQuestionnaireForm", SstQuestionnaires.Path + "/novo");
        options.Conventions.AddPageRoute("/SstQuestionnaireForm", SstQuestionnaires.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstQuestionnaireClimate", SstQuestionnaires.ClimatePath);
        options.Conventions.AddPageRoute("/SstQuestionnaireWeights", SstQuestionnaires.Path + "/{id:guid}/pesos");
        options.Conventions.AddPageRoute("/SstQuestionnaireReviews", SstQuestionnaires.ReviewPath);
        options.Conventions.AddPageRoute("/SstQuestionnairePublic", SstQuestionnaires.AnswerPath + "/{id:guid}");
        options.Conventions.AddPageRoute("/SstCipaDirectory", "/cipa/{id:guid?}");
        options.Conventions.AddPageRoute("/SstCipaForm", "/cipa/novo");
        options.Conventions.AddPageRoute("/SstCipaForm", "/cipa/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstCipaVoting", "/votacao-cipa/{id:guid}");
        options.Conventions.AddPageRoute("/SstWorkPermitDirectory", SstWorkPermits.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/SstWorkPermitForm", SstWorkPermits.Path + "/novo");
        options.Conventions.AddPageRoute("/SstWorkPermitForm", SstWorkPermits.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstCriticalActivityDirectory", SstWorkPermits.CatalogPath + "/{id:guid?}");
        options.Conventions.AddPageRoute("/SstCriticalActivityForm", SstWorkPermits.CatalogPath + "/novo");
        options.Conventions.AddPageRoute("/SstCriticalActivityForm", SstWorkPermits.CatalogPath + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstComplaintDirectory", SstComplaints.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/SstComplaintConfiguration", SstComplaints.Path + "/configuracao");
        options.Conventions.AddPageRoute("/SstComplaintForm", SstComplaints.Path + "/novo");
        options.Conventions.AddPageRoute("/SstComplaintForm", SstComplaints.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstComplaintPublic", SstComplaints.PublicPath + "/{id:guid}");
        options.Conventions.AddPageRoute("/SstChecklists", "/checklists/{id:guid?}");
        options.Conventions.AddPageRoute("/SstChecklistForm", "/checklists/novo");
        options.Conventions.AddPageRoute("/SstChecklistForm", "/checklists/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstInspectionList", "/inspecoes/{id:guid?}");
        options.Conventions.AddPageRoute("/SstInspectionDashboard", "/inspecoes/painel");
        options.Conventions.AddPageRoute("/SstInspectionReport", "/inspecoes/relatorio");
        options.Conventions.AddPageRoute("/SstInspectionForm", "/inspecoes/nova");
        options.Conventions.AddPageRoute("/SstInspectionForm", "/inspecoes/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstDeviationDashboard", SstDeviationConfiguration.Path);
        options.Conventions.AddPageRoute("/SstDeviationCategories", SstDeviationConfiguration.CategoriesPath);
        options.Conventions.AddPageRoute("/SstDeviationCategories", SstDeviationConfiguration.CategoriesPath + "/novo");
        options.Conventions.AddPageRoute("/SstDeviationCategories", SstDeviationConfiguration.CategoriesPath + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstDeviationGoals", SstDeviationConfiguration.GoalsPath);
        options.Conventions.AddPageRoute("/SstDeviationGoals", SstDeviationConfiguration.GoalsPath + "/novo");
        options.Conventions.AddPageRoute("/SstDeviationGoals", SstDeviationConfiguration.GoalsPath + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstRiskObservationDirectory", SstRiskObservations.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/SstRiskObservationDirectory", SstRiskObservations.Path + "/painel");
        options.Conventions.AddPageRoute("/SstRiskObservationForm", SstRiskObservations.Path + "/novo");
        options.Conventions.AddPageRoute("/SstRiskObservationForm", SstRiskObservations.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstAccidentList", "/acidentes/{id:guid?}");
        options.Conventions.AddPageRoute("/SstAccidentDashboard", "/acidentes/painel");
        options.Conventions.AddPageRoute("/SstFapForm", "/fap/{site:guid}/{year:int}/editar");
        options.Conventions.AddPageRoute("/SstExposureForm", SstExposureRecords.Path + "/{id:guid}");
        options.Conventions.AddPageRoute("/SstExposureForm", SstExposureRecords.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstInssForm", "/beneficios-inss/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstAccidentForm", "/acidentes/novo");
        options.Conventions.AddPageRoute("/SstAccidentForm", "/acidentes/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstAccidentAbsences", "/acidentes/{id:guid}/afastamentos");
        options.Conventions.AddPageRoute("/SstPpeList", "/epis/{id:guid?}");
        options.Conventions.AddPageRoute("/SstPpeDeliveryForm", "/epis/nova");
        options.Conventions.AddPageRoute("/SstPpeDeliveryForm", "/epis/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstPpeDashboard", "/epis/painel");
        options.Conventions.AddPageRoute("/SstPpeSheet", "/epis/fichas");
        options.Conventions.AddPageRoute("/SstPpeStock", "/epis/estoque/{id:guid?}");
        options.Conventions.AddPageRoute("/SstPpeLotForm", "/epis/estoque/novo");
        options.Conventions.AddPageRoute("/SstPpeLotForm", "/epis/estoque/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstPpeStockMove", "/epis/estoque/{id:guid}/movimentar");
        options.Conventions.AddPageRoute("/SstPpeKitForm", "/epis/kits/novo");
        options.Conventions.AddPageRoute("/SstPpeKitForm", "/epis/kits/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstPpePurchaseForm", "/epis/compras/nova");
        options.Conventions.AddPageRoute("/SstPpePurchaseForm", "/epis/compras/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstTrainingDirectory", "/treinamentos/{id:guid?}");
        options.Conventions.AddPageRoute("/SstTrainingDirectory", "/treinamentos/{visao:regex(^(solicitacoes|calendario|pessoas|painel)$)}");
        options.Conventions.AddPageRoute("/SstTrainingRequestPasses", SstTrainingRequestPortal.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/SstTrainingRequestPassForm", SstTrainingRequestPortal.Path + "/novo");
        options.Conventions.AddPageRoute("/SstTrainingRequestPassForm", SstTrainingRequestPortal.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstTrainingRequestPublic", SstTrainingRequestPortal.PublicPath);
        options.Conventions.AddPageRoute("/SstTrainingForm", "/treinamentos/{modo:regex(^(nova|solicitar)$)}");
        options.Conventions.AddPageRoute("/SstTrainingForm", "/treinamentos/{id:guid}/{modo:regex(^(editar|programar)$)}");
        options.Conventions.AddPageRoute("/SstTrainingCatalog", "/treinamentos/catalogo");
        options.Conventions.AddPageRoute("/SstTrainingCatalogForm", "/treinamentos/catalogo/{resource:regex(^(grupos|modelos)$)}/novo");
        options.Conventions.AddPageRoute("/SstTrainingCatalogForm", "/treinamentos/catalogo/{resource:regex(^(grupos|modelos)$)}/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstPortalDirectory", SstPortal.Path);
        options.Conventions.AddPageRoute("/SstPortalDirectory", SstPortal.Path + "/{visao:regex(^(matriculas|acesso|orientacoes|integracoes)$)}");
        options.Conventions.AddPageRoute("/SstPortalDirectory", SstPortal.Path + "/matriculas/{id:guid}");
        options.Conventions.AddPageRoute("/SstPortalCourseForm", SstPortal.Path + "/novo");
        options.Conventions.AddPageRoute("/SstPortalCourseForm", SstPortal.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstPortalEnroll", SstPortal.Path + "/matricular");
        options.Conventions.AddPageRoute("/SstPortalStudent", SstPortal.StudentPath);
        options.Conventions.AddPageRoute("/SstAgendaDirectory", "/agenda/{id:guid?}");
        options.Conventions.AddPageRoute("/SstAgendaDirectory", "/agenda/{tela:regex(^obrigacoes$)}");
        options.Conventions.AddPageRoute("/SstAgendaForm", "/agenda/nova");
        options.Conventions.AddPageRoute("/SstAgendaForm", "/agenda/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstProfessionalDirectory", "/profissionais/{id:guid?}");
        options.Conventions.AddPageRoute("/SstProfessionalForm", "/profissionais/novo");
        options.Conventions.AddPageRoute("/SstProfessionalForm", "/profissionais/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstProjectDirectory", "/contratos/{id:guid?}");
        options.Conventions.AddPageRoute("/SstProjectDirectory", "/contratos/negociacoes");
        options.Conventions.AddPageRoute("/SstProjectForm", "/contratos/novo");
        options.Conventions.AddPageRoute("/SstProjectForm", "/contratos/{id:guid}/editar");
        foreach (var mode in new[] { "producao", "fechamento" })
        {
            options.Conventions.AddPageRoute("/SstProjectMonth", $"/contratos/{mode}");
            options.Conventions.AddPageRoute("/SstProjectMonth", $"/contratos/{{id:guid}}/{mode}");
        }
        options.Conventions.AddPageRoute("/WorkshopReceivablePaymentForm", "/contas-a-receber/{id:guid}/parcelas/{number:int}/baixar");
        options.Conventions.AddPageRoute("/SstArchiveDirectory", "/arquivo-digital/{id:guid?}");
        options.Conventions.AddPageRoute("/SstArchiveDirectory", "/arquivo-digital/painel");
        options.Conventions.AddPageRoute("/SstArchiveForm", "/arquivo-digital/novo");
        options.Conventions.AddPageRoute("/SstThirdPartyWorkerForm", "/area-terceirizada/trabalhadores/novo");
        options.Conventions.AddPageRoute("/SstThirdPartyDocumentForm", "/area-terceirizada/documentos/novo");
        options.Conventions.AddPageRoute("/SstArchiveForm", "/arquivo-digital/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstArchiveRules", "/arquivo-digital/regras");
        options.Conventions.AddPageRoute("/SstArchiveRules", "/arquivo-digital/regras/novo");
        options.Conventions.AddPageRoute("/SstArchiveRules", "/arquivo-digital/regras/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstTechnicalDirectory", "/laudos/{id:guid?}");
        options.Conventions.AddPageRoute("/SstTechnicalForm", "/laudos/novo");
        options.Conventions.AddPageRoute("/SstTechnicalForm", "/laudos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstPppGuide", SstTechnicalReports.PppGuidePath);
        options.Conventions.AddPageRoute("/SstEsocialDirectory", "/config-esocial/{id:guid?}");
        options.Conventions.AddPageRoute("/SstEsocialProfileForm", "/config-esocial/novo");
        options.Conventions.AddPageRoute("/SstEsocialProfileForm", "/config-esocial/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstEsocialEventDirectory", "/eventos-esocial/{id:guid?}");
        options.Conventions.AddPageRoute("/SstEsocialEventDirectory", "/retornos/{id:guid?}");
        options.Conventions.AddPageRoute("/SstEsocialDashboard", SstEsocialEvents.DashboardPath);
        options.Conventions.AddPageRoute("/SstEsocialEventForm", "/eventos-esocial/novo");
        options.Conventions.AddPageRoute("/SstEsocialEventForm", "/eventos-esocial/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstExposureSignals", SstEsocialEvents.ExposureSignalsPath);
        options.Conventions.AddPageRoute("/SstSmtp", SstSmtpSettings.Path);
        options.Conventions.AddPageRoute("/SstClinicalDirectory", "/permissoes-clinicas/{id:guid?}");
        options.Conventions.AddPageRoute("/SstClinicalForm", "/permissoes-clinicas/nova");
        options.Conventions.AddPageRoute("/SstClinicalForm", "/permissoes-clinicas/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstEncounterDirectory", "/clinica/{id:guid?}");
        options.Conventions.AddPageRoute("/SstEncounterForm", "/clinica/novo");
        options.Conventions.AddPageRoute("/SstEncounterForm", "/clinica/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstExamDirectory", "/exames/{id:guid?}");
        options.Conventions.AddPageRoute("/SstExamForm", "/exames/novo");
        options.Conventions.AddPageRoute("/SstExamForm", "/exames/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstPcmsoDirectory", "/pcmso/{id:guid?}");
        options.Conventions.AddPageRoute("/SstPcmsoForm", "/pcmso/novo");
        options.Conventions.AddPageRoute("/SstPcmsoForm", "/pcmso/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstPcmsoProtocols", "/pcmso/protocolos");
        options.Conventions.AddPageRoute("/SstPcmsoPlanner", "/pcmso/{id:guid}/agendar");
        options.Conventions.AddPageRoute("/SstPcmsoAnnual", "/pcmso/{id:guid}/relatorio-anual");
        options.Conventions.AddPageRoute("/SstPcmsoAnnualHistory", "/pcmso/{id:guid}/relatorio-anual/emissoes/{issue:guid?}");
        options.Conventions.AddPageRoute("/SstPcmsoCatDirectory", "/pcmso/{id:guid}/cat");
        options.Conventions.AddPageRoute("/SstPcmsoCatForm", "/pcmso/{id:guid}/cat/nova");
        options.Conventions.AddPageRoute("/SstPcmsoCatForm", "/pcmso/{id:guid}/cat/{record:guid}/editar");
        options.Conventions.AddPageRoute("/SstPcmsoSurveillance", "/pcmso/{id:guid}/acompanhamento");
        options.Conventions.AddPageRoute("/SstPcmsoSurveillanceForm", "/pcmso/{id:guid}/acompanhamento/{tipo}/novo");
        options.Conventions.AddPageRoute("/SstPcmsoSurveillanceForm", "/pcmso/{id:guid}/acompanhamento/{tipo}/{record:guid}/editar");
        options.Conventions.AddPageRoute("/SstCertificateDirectory", "/atestados/{id:guid?}");
        options.Conventions.AddPageRoute("/SstCertificateForm", "/atestados/novo");
        options.Conventions.AddPageRoute("/SstCertificateForm", "/atestados/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SstAbsenceDashboard", "/atestados/painel");
        options.Conventions.AddPageRoute("/SstWorkScheduleDirectory", "/atestados/jornadas");
        options.Conventions.AddPageRoute("/SstWorkScheduleForm", "/atestados/jornadas/novo");
        options.Conventions.AddPageRoute("/SstWorkScheduleForm", "/atestados/jornadas/{id:guid}/editar");
    }
    else
    {
        foreach (var page in new[] { "/SstCipaDirectory", "/SstCipaForm", "/SstCipaVoting", "/SstWorkPermitDirectory", "/SstWorkPermitForm",
            "/SstCriticalActivityDirectory", "/SstCriticalActivityForm", "/SstComplaintDirectory", "/SstComplaintConfiguration",
            "/SstComplaintForm", "/SstComplaintPublic", "/SstProjectMonth", "/SstExamContact",
            "/SstPpeKits", "/SstPpeKitForm", "/SstPpeKitIssueForm", "/SstPpeKitIssues", "/SstPpeLotForm",
            "/SstPpePurchases", "/SstPpePurchaseForm", "/SstPpePurchaseReceive", "/SstPpePurchaseReceipt",
            "/SstPpeSignatureForm", "/SstPpeSigned", "/SstPpeSigningPublic", "/SstPortalDirectory", "/SstPortalCourseForm",
            "/SstPortalEnroll", "/SstPortalStudent", "/SstPppGuide", "/SstWorkScheduleDirectory", "/SstWorkScheduleForm",
            "/SstTrainingRequestPasses", "/SstTrainingRequestPassForm", "/SstTrainingRequestPublic" })
            options.Conventions.AddPageRouteModelConvention(page, model => model.Selectors.Clear());
    }
    if (product?.Slug == "climatizacao")
    {
        options.Conventions.AddPageRoute("/ClimateForm", "/{recurso:regex(^(locais|ambientes|equipamentos|modelos-equipamentos|fabricantes|tipos-equipamentos)$)}/novo");
        options.Conventions.AddPageRoute("/ClimateForm", "/{recurso:regex(^equipamentos$)}/{id:guid}/vincular");
        options.Conventions.AddPageRoute("/ClimateTodayPage", ClimateToday.Path);
        options.Conventions.AddPageRoute("/ClimateMonitoringBillingForm", ClimateMonitoringBilling.Path + "/novo");
        options.Conventions.AddPageRoute("/ClimateOwnAccountForm", ClimateOwnAccounts.Path + "/novo");
        options.Conventions.AddPageRoute("/ClimateHardwareForm", ClimateHardwareOrders.Orders + "/novo");
        options.Conventions.AddPageRoute("/ClimateQuotePaymentPage", ClimateQuotePayments.Path);
        options.Conventions.AddPageRoute("/ClimatePeriodReportForm", ClimatePeriodReports.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateImportForm", ClimateAssetImports.Path);
        options.Conventions.AddPageRoute("/ClimateImportHistory", ClimateAssetImports.Path + "/historico/{id:guid?}");
        options.Conventions.AddPageRoute("/ClimateLabels", "/equipamentos/etiquetas");
        options.Conventions.AddPageRoute("/ClimatePlanForm", "/{recurso:regex(^(contratos|rotinas)$)}/novo");
        options.Conventions.AddPageRoute("/ClimateContractRenewal", "/contratos/{id:guid}/renovar");
        options.Conventions.AddPageRoute("/ClimateProcedureForm", "/procedimentos/novo");
        options.Conventions.AddPageRoute("/ClimateMaintenancePlanForm", ClimateMaintenancePlans.Path + "/novo");
        options.Conventions.AddPageRoute("/ClimateOpportunityForm", "/oportunidades/novo");
        options.Conventions.AddPageRoute("/ClimateQuoteForm", "/orcamentos/novo");
        options.Conventions.AddPageRoute("/ClimatePortalForm", ClimatePortal.Path + "/novo");
        options.Conventions.AddPageRoute("/ClimateCustomerAccessForm", "/clientes/{cliente:guid}/espaco/acessos/novo");
        options.Conventions.AddPageRoute("/ClimateBoardForm", "/placas/novo");
        options.Conventions.AddPageRoute("/ClimateBoardForm", "/placas/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateSitradDirectory", ClimateSitradConnections.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/ClimateSitradForm", ClimateSitradConnections.Path + "/nova");
        options.Conventions.AddPageRoute("/ClimateSitradForm", ClimateSitradConnections.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateSitradPointForm", ClimateSitradConnections.Path + "/{id:guid}/pontos/novo");
        options.Conventions.AddPageRoute("/ClimateSitradPointForm", ClimateSitradConnections.Path + "/{id:guid}/pontos/{sensor:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateSensorForm", "/sensores/novo");
        options.Conventions.AddPageRoute("/ClimateSensorForm", "/sensores/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateAlarmRuleForm", "/sensores/{sensor:guid}/regras/nova");
        options.Conventions.AddPageRoute("/ClimateAlarmRuleForm", "/sensores/{sensor:guid}/regras/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateAgenda", "/agenda/{id:guid?}");
        options.Conventions.AddPageRoute("/ClimateVisitForm", "/agenda/novo");
        options.Conventions.AddPageRoute("/ClimateVisitForm", "/agenda/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateServiceVisitPage", ClimateServiceVisits.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/ClimateServiceVisitForm", ClimateServiceVisits.Path + "/nova");
        options.Conventions.AddPageRoute("/ClimateServiceVisitForm", ClimateServiceVisits.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateCompliance", "/relatorio-pmoc");
        options.Conventions.AddPageRoute("/ClimateSitePmocForm", ClimateSitePmocs.Path + "/novo");
        options.Conventions.AddPageRoute("/ClimateBills", "/recebimentos/{id:guid?}");
        options.Conventions.AddPageRoute("/ClimateBillForm", "/recebimentos/novo");
        options.Conventions.AddPageRoute("/ClimateClosingPage", ClimateBilling.ClosingPath);
        options.Conventions.AddPageRoute("/ClimateCashAccountDirectory", ClimateCashAccounts.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/ClimateCashAccountForm", ClimateCashAccounts.Path + "/nova");
        options.Conventions.AddPageRoute("/ClimateCashAccountForm", ClimateCashAccounts.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateFinancialCategoryDirectory", ClimateFinancialCategories.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/ClimateFinancialCategoryForm", ClimateFinancialCategories.Path + "/nova");
        options.Conventions.AddPageRoute("/ClimateFinancialCategoryForm", ClimateFinancialCategories.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateServiceCatalogDirectory", ClimateServiceCatalog.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/ClimateServiceCatalogForm", ClimateServiceCatalog.Path + "/novo");
        options.Conventions.AddPageRoute("/ClimateServiceCatalogForm", ClimateServiceCatalog.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateTechnicianDirectory", ClimateTechnicians.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/ClimateTechnicianForm", ClimateTechnicians.Path + "/novo");
        options.Conventions.AddPageRoute("/ClimateTechnicianForm", ClimateTechnicians.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateSupplierDirectory", ClimateSuppliers.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/ClimateSupplierForm", ClimateSuppliers.Path + "/novo");
        options.Conventions.AddPageRoute("/ClimateSupplierForm", ClimateSuppliers.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateCostCenterDirectory", ClimateCostCenters.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/ClimateCostCenterForm", ClimateCostCenters.Path + "/novo");
        options.Conventions.AddPageRoute("/ClimateCostCenterForm", ClimateCostCenters.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateBillForm", "/recebimentos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateRecurrences", "/recebimentos/recorrencias/{id:guid?}");
        options.Conventions.AddPageRoute("/ClimateRecurrenceForm", "/recebimentos/recorrencias/nova");
        options.Conventions.AddPageRoute("/ClimateRecurrenceForm", "/recebimentos/recorrencias/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateExecutions", "/{recurso:regex(^(visitas|historico)$)}/{id:guid?}");
        options.Conventions.AddPageRoute("/ClimateRecordedVisitForm", "/visitas/nova");
        options.Conventions.AddPageRoute("/ClimateRecordedVisitForm", "/visitas/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateWarranties", "/garantias/{id:guid?}");
        options.Conventions.AddPageRoute("/ClimateWarrantyForm", "/garantias/nova");
        options.Conventions.AddPageRoute("/ClimateWarrantyForm", "/garantias/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateWarrantyPolicies", "/garantias/regras");
        options.Conventions.AddPageRoute("/ClimateWarrantyPolicyForm", "/garantias/regras/nova");
        options.Conventions.AddPageRoute("/ClimateWarrantyPolicyForm", "/garantias/regras/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateStock", "/estoque/{id:guid?}");
        options.Conventions.AddPageRoute("/ClimateStockWithdrawal", "/estoque/baixar");
        options.Conventions.AddPageRoute("/ClimatePartForm", "/estoque/novo");
        options.Conventions.AddPageRoute("/ClimatePartForm", "/estoque/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateCostDirectory", "/custos/{id:guid?}");
        options.Conventions.AddPageRoute("/ClimateCostForm", "/custos/novo");
        options.Conventions.AddPageRoute("/ClimateCostForm", "/custos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateCostRates", "/custos/tarifas");
        options.Conventions.AddPageRoute("/ClimateCommissions", "/custos/comissoes");
        options.Conventions.AddPageRoute("/ClimateCommissionRules", "/custos/comissoes/regras");
        options.Conventions.AddPageRoute("/ClimateCommissionRuleForm", "/custos/comissoes/regras/nova");
        options.Conventions.AddPageRoute("/ClimateCommissionRuleForm", "/custos/comissoes/regras/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ClimateCommissionBatch", "/custos/comissoes/retroativas");
    }
    else
    {
        foreach (var page in new[] { "/ClimateImportForm", "/ClimateImportHistory", "/ClimateProcedures", "/ClimateProcedureForm", "/ClimateMaintenancePlansPage", "/ClimateMaintenancePlanForm", "/ClimateSitePmocPage", "/ClimateSitePmocForm", "/ClimateQuickPmocForm", "/ClimateSiteMaintenancePage", "/ClimateSiteMaintenancePortfolioPage",
            "/ClimateSiteMaintenanceVerificationPage", "/ClimateRecordedPreventiveVisit", "/ClimateManagementReportPage", "/ClimateOrderBoardPage", "/ClimateOrderDirectorySettingsPage", "/ClimateOrderPartsPage", "/ClimateMaintenanceApply", "/ClimateEquipmentMeter",
            "/ClimateOpportunities", "/ClimateOpportunityForm", "/ClimateQuotes", "/ClimateQuoteForm", "/ClimatePortalForm",
            "/ClimatePortalDirectory", "/ClimatePortalPublic", "/ClimateCustomerSpacePage", "/ClimateCustomerAccessForm",
            "/ClimateCustomerLoginPage", "/ClimateCustomerDashboardPage", "/ClimateMonitoringBillingPage",
            "/ClimateMonitoringBillingForm", "/ClimateMonitoringPayerPage", "/ClimateOwnAccountDirectory", "/ClimateOwnAccountForm", "/ClimateHardwareShop", "/ClimateHardwareOrders", "/ClimateHardwareForm", "/ClimateBoards", "/ClimateBoardForm", "/ClimateSensors", "/ClimateSensorForm", "/ClimateTemperature",
            "/ClimateAlarmDirectory", "/ClimateAlarmRuleForm", "/ClimateAlarmSettings", "/ClimateCalculatorsPage", "/ClimateCalculatorUnitsPage", "/ClimateWarrantyPolicies", "/ClimateWarrantyPolicyForm",
            "/ClimateRecurrences", "/ClimateRecurrenceForm", "/ClimateCommissions", "/ClimateCommissionRules", "/ClimateCommissionRuleForm",
            "/ClimateCommissionBatch", "/ClimateContractRenewal", "/ClimateRenewalSignatureForm", "/ClimateRenewalSigningPublic",
            "/ClimateQrEquipment", "/ClimateQrInbox", "/ClimateQrTriage", "/ClimateQrPublic", "/ClimateFeedbackPage", "/ClimateFeedbackPublic",
            "/ClimateServiceVisitPage", "/ClimateServiceVisitForm", "/ClimateTodayPage", "/ClimateDeadlinePage", "/ClimateClosingPage", "/ClimateQuotePaymentPage", "/ClimateCashAccountDirectory", "/ClimateCashAccountForm",
            "/ClimateFinancialCategoryDirectory", "/ClimateFinancialCategoryForm", "/ClimateSupplierDirectory", "/ClimateSupplierForm",
            "/ClimateCostCenterDirectory", "/ClimateCostCenterForm", "/ClimateCompanyPage", "/ClimateQuoteStylePage", "/ClimateOrderReportPage", "/ClimatePeriodReportDirectory", "/ClimatePeriodReportForm", "/ClimatePeriodReportPage", "/ClimateFiscalInvoicesPage",
            "/ClimateSitradDirectory", "/ClimateSitradForm", "/ClimateSitradPointForm", "/ClimateStockWithdrawal" })
            options.Conventions.AddPageRouteModelConvention(page, model => model.Selectors.Clear());
    }
    if (TeamAdministration.SupportsAccessModels(product?.Slug))
    {
        options.Conventions.AddPageRoute("/TeamAccessModelForm", TeamAdministration.AccessModelsPath + "/novo");
        options.Conventions.AddPageRoute("/TeamAccessModelForm", TeamAdministration.AccessModelsPath + "/{id:guid}/editar");
    }
    else options.Conventions.AddPageRouteModelConvention("/TeamAccessModelForm", model => model.Selectors.Clear());
    if (product?.Slug == "energia-solar")
    {
        options.Conventions.AddPageRoute("/SolarTeamUserForm", TeamAdministration.SolarTeamPath + "/novo");
        options.Conventions.AddPageRoute("/SolarTeamUserForm", TeamAdministration.SolarTeamPath + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SolarUnitForm", "/unidades/novo");
        options.Conventions.AddPageRoute("/SolarUnitForm", "/unidades/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SolarOpportunityForm", "/oportunidades/novo");
        options.Conventions.AddPageRoute("/SolarOpportunityForm", "/oportunidades/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SolarPremiseForm", "/consumo/novo");
        options.Conventions.AddPageRoute("/SolarPremiseForm", "/consumo/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SolarCatalogForm", "/catalogo/novo");
        options.Conventions.AddPageRoute("/SolarCatalogForm", "/catalogo/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SolarSourceForm", "/irradiancia/novo");
        options.Conventions.AddPageRoute("/SolarSourceForm", "/irradiancia/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SolarSizingForm", "/dimensionamento/novo");
        options.Conventions.AddPageRoute("/SolarSizingForm", "/dimensionamento/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SolarLayoutForm", "/projeto-tecnico/novo");
        options.Conventions.AddPageRoute("/SolarLayoutForm", "/projeto-tecnico/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SolarComparisonForm", "/cenarios/novo");
        options.Conventions.AddPageRoute("/SolarComparisonForm", "/cenarios/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SolarProposalForm", "/propostas/novo");
        options.Conventions.AddPageRoute("/SolarProposalForm", "/propostas/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SolarAcceptanceForm", "/aceite/novo");
        options.Conventions.AddPageRoute("/SolarAcceptanceForm", "/aceite/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SolarProjectForm", "/projetos/novo");
        options.Conventions.AddPageRoute("/SolarProjectForm", "/projetos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SolarTaskForm", "/instalacao/novo");
        options.Conventions.AddPageRoute("/SolarTaskForm", "/instalacao/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SolarTechnicalForm", "/documentos/novo");
        options.Conventions.AddPageRoute("/SolarTechnicalForm", "/documentos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SolarConnectionForm", "/homologacao/novo");
        options.Conventions.AddPageRoute("/SolarConnectionForm", "/homologacao/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SolarConnectionForm", "/homologacao/{id:guid}/eventos/{acao}");
        options.Conventions.AddPageRoute("/SolarHandoverForm", SolarEngineering.DeliveryPath + "/novo");
        options.Conventions.AddPageRoute("/SolarProposalSharing", SolarEngineering.DeliveryPath + "/{id:guid}/compartilhamento");
        options.Conventions.AddPageRoute("/SolarProposalPublic", SolarEngineering.PublicHandoverPath);
        options.Conventions.AddPageRoute("/SolarCommercialForm", "/marketing/novo");
        options.Conventions.AddPageRoute("/SolarCommercialForm", "/marketing/{id:guid}/editar");
    }
    else
        foreach (var page in new[] { "/SolarUnits", "/SolarUnitForm", "/SolarOpportunities", "/SolarOpportunityForm", "/SolarPremises", "/SolarPremiseForm",
            "/SolarProjectCatalog", "/SolarCatalogForm", "/SolarSources", "/SolarSourceForm", "/SolarSizingDirectory", "/SolarSizingForm",
            "/SolarLayouts", "/SolarLayoutForm", "/SolarComparisons", "/SolarComparisonForm", "/SolarProposals", "/SolarProposalForm",
            "/SolarAcceptances", "/SolarAcceptanceForm", "/SolarProjects", "/SolarProjectForm", "/SolarInstallation", "/SolarTaskForm",
            "/SolarTechnicalDocuments", "/SolarTechnicalForm", "/SolarConnections", "/SolarConnectionForm", "/SolarRadar", "/SolarCommercial", "/SolarCommercialForm",
            "/SolarHandovers", "/SolarHandoverForm", "/SolarHandoverTermSettings", "/SolarProposalSettings", "/SolarProposalSharing", "/SolarProposalPublic",
            "/SolarTermSignatureForm", "/SolarTermSigningPublic", "/SolarMetaConfiguration", "/SolarMetaAdReport", "/SolarMetaPublications", "/SolarMetaLeadInbox", "/SolarProposalTrackingSettings", "/SolarProposalMeasurement", "/SolarCompanyExports", "/SolarCompanyClose", "/SolarCompanyRestore", "/SolarTeamUserForm" })
            options.Conventions.AddPageRouteModelConvention(page, model => model.Selectors.Clear());
    if (product is null || !SolarPlanPortal.Supports(product.Slug))
    {
        foreach (var page in new[] { "/SolarPlan", "/SolarPlanInvoice" })
            options.Conventions.AddPageRouteModelConvention(page, model => model.Selectors.Clear());
    }
    if (product?.Slug == "locacao")
    {
        options.Conventions.AddPageRoute("/RentalAssetCategoryForm", RentalAssetCategories.Path + "/novo");
        options.Conventions.AddPageRoute("/RentalLocationForm", RentalLocations.Path + "/novo");
        options.Conventions.AddPageRoute("/RentalFinancialCategoryForm", RentalFinancialCategories.Path + "/novo");
        options.Conventions.AddPageRoute("/RentalDreAdjustmentForm", RentalManagementReports.DreAdjustmentsPath + "/novo");
        options.Conventions.AddPageRoute("/RentalReportScheduleForm", RentalReportSchedules.Path + "/novo");
        options.Conventions.AddPageRoute("/RentalMaintenanceForm", "/manutencao/novo");
        options.Conventions.AddPageRoute("/RentalMaintenanceForm", "/manutencao/{id:guid}/editar");
        options.Conventions.AddPageRoute("/RentalRateForm", "/tabela-precos/novo");
        options.Conventions.AddPageRoute("/RentalRateForm", "/tabela-precos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/RentalQuoteForm", "/orcamentos/novo");
        options.Conventions.AddPageRoute("/RentalQuoteForm", "/orcamentos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/RentalBookingForm", "/reservas/novo");
        options.Conventions.AddPageRoute("/RentalBookingForm", "/reservas/{id:guid}/editar");
        options.Conventions.AddPageRoute("/RentalAmendmentForm", "/prorrogacoes/novo");
        options.Conventions.AddPageRoute("/RentalAmendmentForm", "/prorrogacoes/{id:guid}/editar");
        options.Conventions.AddPageRoute("/RentalCatalogListingForm", "/catalogo-publico/novo");
        options.Conventions.AddPageRoute("/RentalCatalogListingForm", "/catalogo-publico/{id:guid}/editar");
        options.Conventions.AddPageRoute("/RentalDeliveryForm", "/entregas/novo");
        options.Conventions.AddPageRoute("/RentalDeliveryForm", "/entregas/{id:guid}/editar");
        options.Conventions.AddPageRoute("/RentalPurchaseForm", "/compras/nova");
        options.Conventions.AddPageRoute("/RentalReminderForm", "/lembretes/novo");
        options.Conventions.AddPageRoute("/RentalReminders", "/lembretes/documentos/{documento:guid}");
        options.Conventions.AddPageRoute("/RentalClientDocumentForm", "/lembretes/documentos/novo");
        options.Conventions.AddPageRoute("/WorkshopReceivableForm", "/contas-a-receber/nova");
        options.Conventions.AddPageRoute("/WorkshopReceivablePaymentForm", "/contas-a-receber/{id:guid}/parcelas/{number:int}/baixar");
        options.Conventions.AddPageRoute("/WorkshopReceivables", "/inadimplencia");
        options.Conventions.AddPageRoute("/WorkshopPayableForm", "/contas-a-pagar/nova");
        options.Conventions.AddPageRoute("/WorkshopCashForm", "/caixa/novo");
        options.Conventions.AddPageRoute("/WorkshopCashDirectory", "/financeiro");
        options.Conventions.AddPageRoute("/RentalCashAccountDirectory", RentalCashAccounts.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/RentalCashAccountForm", RentalCashAccounts.Path + "/nova");
        options.Conventions.AddPageRoute("/RentalCashAccountForm", RentalCashAccounts.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/WorkshopSupplierForm", "/fornecedores/novo");
    }
    else
        foreach (var page in new[] { "/RentalAvailability", "/RentalMaintenance", "/RentalMaintenanceForm", "/RentalRates", "/RentalRateForm",
            "/RentalQuotes", "/RentalQuoteForm", "/RentalBookings", "/RentalBookingForm", "/RentalAmendmentList", "/RentalAmendmentForm", "/RentalOperations",
            "/RentalCatalogAdmin", "/RentalCatalogListingForm", "/RentalCatalogPreview", "/RentalCatalogPublic", "/RentalCatalogSubmit", "/RentalCatalogInbox", "/RentalStorefront",
            "/RentalDeliveryAgenda", "/RentalDeliveryForm", "/RentalDispatchDirectory", "/RentalReturnDirectory", "/RentalPurchases", "/RentalPurchaseForm", "/RentalPurchaseReceiptForm",
            "/RentalReminders", "/RentalReminderForm", "/RentalDailyReminderSettings", "/RentalAccountClosure", "/RentalClientDocumentForm", "/RentalCashAccountDirectory", "/RentalCashAccountForm",
            "/RentalSettings", "/RentalLateChargeSettings", "/RentalAssetCategoryDirectory", "/RentalAssetCategoryForm", "/RentalLocationDirectory", "/RentalLocationForm",
            "/RentalFinancialCategoryDirectory", "/RentalFinancialCategoryForm", "/RentalDreAdjustmentDirectory", "/RentalDreAdjustmentForm",
            "/RentalReportScheduleDirectory", "/RentalReportScheduleForm", "/RentalModuleSettings", "/RentalPlan", "/RentalCalendar" })
            options.Conventions.AddPageRouteModelConvention(page, model => model.Selectors.Clear());
    foreach (var (page, route) in new[]
    {
        ("/DirectoryImportForm", DirectoryCsvImports.SecurityPath),
        ("/DirectoryImportHistory", DirectoryCsvImports.SecurityPath + "/historico/{id:guid?}")
    })
        options.Conventions.AddPageRouteModelConvention(page, model =>
        {
            if (product?.Slug == "seguranca")
                foreach (var selector in model.Selectors) selector.AttributeRouteModel!.Template = route.TrimStart('/');
            else if (product?.Slug != "locacao") model.Selectors.Clear();
        });
    options.Conventions.AddPageRoute("/ClientForm", "/clientes/novo");
    options.Conventions.AddPageRoute("/ClientDirectoryForm", "/{directory:regex(^(contatos|enderecos)$)}/novo");
    options.Conventions.AddPageRoute("/DocumentTemplateForm", "/configuracao/modelos/novo");
    options.Conventions.AddPageRoute("/ApprovalRuleForm", "/configuracao/aprovacoes/novo");
    options.Conventions.AddPageRoute("/WorkflowFieldForm", "/configuracao/campos/novo");
    options.Conventions.AddPageRoute("/StageTransitionForm", "/configuracao/etapas/novo");
    options.Conventions.AddPageRoute("/StageDocuments", "/operacao/{etapa}/{id:guid}/documentos");
    options.Conventions.AddPageRoute("/CatalogForm", "/cadastros/novo");
    options.Conventions.AddPageRoute("/OrderForm", "/ordens/novo");
    options.Conventions.AddPageRoute("/BranchForm", "/filiais/novo");
    options.Conventions.AddPageRoute("/Reports", "/indicadores");
    options.Conventions.AddPageRoute("/Reports", "/exportacoes");
    if (product is not null)
    {
        options.Conventions.AddPageRoute("/IntegrationDirectory", "/integracoes/{id:guid?}");
        options.Conventions.AddPageRoute("/IntegrationForm", "/integracoes/novo");
        options.Conventions.AddPageRoute("/IntegrationForm", "/integracoes/{id:guid}/editar");
    }
    if (product?.Slug is "agua-e-gas" or "extintores")
    {
        options.Conventions.AddPageRoute("/WorkshopAttachmentDirectory", OrderAttachments.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/WorkshopAttachmentForm", OrderAttachments.Path + "/novo");
        options.Conventions.AddPageRoute("/WorkshopAttachmentForm", OrderAttachments.Path + "/{id:guid}/editar");
    }
    else
    {
        options.Conventions.AddPageRouteModelConvention("/WorkshopAttachmentDirectory", model => model.Selectors.Clear());
        options.Conventions.AddPageRouteModelConvention("/WorkshopAttachmentForm", model => model.Selectors.Clear());
    }
    if (product?.Slug == "agua-e-gas")
    {
        options.Conventions.AddPageRoute("/WaterPriceDirectory", "/precos/{id:guid?}");
        options.Conventions.AddPageRoute("/WaterPriceForm", "/precos/novo");
        options.Conventions.AddPageRoute("/WaterPriceForm", "/precos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/WaterStockLedger", "/estoque/{id:guid?}");
        options.Conventions.AddPageRoute("/WaterStockCosts", WaterStockCosts.Path);
        options.Conventions.AddPageRoute("/WaterStockCostForm", WaterStockCosts.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/WaterSalesResult", WaterSalesResults.Path);
        options.Conventions.AddPageRoute("/WaterAdjustmentForm", "/estoque/ajustar");
        options.Conventions.AddPageRoute("/WaterPurchases", "/compras/{id:guid?}");
        options.Conventions.AddPageRoute("/WaterPurchaseForm", "/compras/novo");
        options.Conventions.AddPageRoute("/WaterPurchaseForm", "/compras/{id:guid}/editar");
        options.Conventions.AddPageRoute("/WaterSuppliers", "/compras/fornecedores/{id:guid?}");
        options.Conventions.AddPageRoute("/WaterSupplierForm", "/compras/fornecedores/novo");
        options.Conventions.AddPageRoute("/WaterSupplierForm", "/compras/fornecedores/{id:guid}/editar");
        options.Conventions.AddPageRoute("/WaterVesselLedger", "/vasilhames/{id:guid?}");
        options.Conventions.AddPageRoute("/WaterVesselMoveForm", "/vasilhames/novo");
        options.Conventions.AddPageRoute("/WaterVesselTypes", "/vasilhames/tipos");
        options.Conventions.AddPageRoute("/WaterVesselTypes", "/vasilhames/tipos/novo");
        options.Conventions.AddPageRoute("/WaterVesselTypes", "/vasilhames/tipos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/WaterLoanDirectory", "/comodato/{id:guid?}");
        options.Conventions.AddPageRoute("/WaterLoanForm", "/comodato/novo");
        options.Conventions.AddPageRoute("/WaterLoanForm", "/comodato/{id:guid}/editar");
        options.Conventions.AddPageRoute("/WaterSupplyDirectory", "/contratos/{id:guid?}");
        options.Conventions.AddPageRoute("/WaterSupplyForm", "/contratos/novo");
        options.Conventions.AddPageRoute("/WaterSupplyForm", "/contratos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/WaterDocumentDispatch", WaterDocumentDeliveries.Path + "/{tipo:regex(^(comodato|contrato|ordem)$)}/{id:guid}");
        options.Conventions.AddPageRoute("/WaterFiscalAccountant", WaterFiscalAccountant.Path);
        options.Conventions.AddPageRoute("/WaterOperationalReport", WaterOperationalReports.Path + "/{tipo}");
        options.Conventions.AddPageRoute("/WorkshopReceivableForm", "/contas-a-receber/nova");
        options.Conventions.AddPageRoute("/WorkshopReceivablePaymentForm", "/contas-a-receber/{id:guid}/parcelas/{number:int}/baixar");
        options.Conventions.AddPageRoute("/WorkshopPayableForm", "/contas-a-pagar/nova");
        options.Conventions.AddPageRoute("/WorkshopCashForm", "/caixa/novo");
        options.Conventions.AddPageRoute("/WorkshopCashDirectory", "/financeiro");
        options.Conventions.AddPageRoute("/WaterCounterDirectory", "/balcao/{id:guid?}");
        options.Conventions.AddPageRoute("/WaterCounterForm", "/balcao/novo");
        options.Conventions.AddPageRoute("/WaterRouteCost", "/simulador");
        options.Conventions.AddPageRoute("/WaterPublicLinks", "/link-pedido/{id:guid?}");
        options.Conventions.AddPageRoute("/WaterPublicLinkForm", "/link-pedido/novo");
        options.Conventions.AddPageRoute("/WaterPublicLinkForm", "/link-pedido/{id:guid}/editar");
        options.Conventions.AddPageRoute("/WaterPublicRequestPage", "/link-pedido/solicitacoes/{id:guid}");
        options.Conventions.AddPageRoute("/WaterPublicPortal", "/pedir/{key}");
        options.Conventions.AddPageRoute("/WaterSeparation", "/separacao");
        options.Conventions.AddPageRoute("/WaterDeliveryDirectory", "/rotas/{id:guid?}");
        options.Conventions.AddPageRoute("/WaterDeliveryForm", "/rotas/novo");
        options.Conventions.AddPageRoute("/WaterDeliveryForm", "/rotas/{id:guid}/editar");
        options.Conventions.AddPageRoute("/WaterRouteSettlementPage", "/rotas/{id:guid}/fechamento");
    }
    else
        foreach (var page in new[] { "/WaterSupplyDirectory", "/WaterSupplyForm", "/WaterCounterDirectory", "/WaterCounterForm", "/WaterRouteCost",
            "/WaterPublicLinks", "/WaterPublicLinkForm", "/WaterPublicRequestPage", "/WaterPublicPortal",
            "/WaterSeparation", "/WaterDeliveryDirectory", "/WaterDeliveryForm", "/WaterRouteSettlementPage", "/WaterDocumentDispatch", "/WaterDocumentPublic", "/WaterFiscalAccountant" })
            options.Conventions.AddPageRouteModelConvention(page, model => model.Selectors.Clear());
    if (ReceivablePix.Supports(product?.Slug))
    {
        options.Conventions.AddPageRoute("/ReceivablePixSettings", "/contas-a-receber/pix");
        options.Conventions.AddPageRoute("/ReceivablePixTitle", "/contas-a-receber/{id:guid}/pix");
    }
    else
    {
        options.Conventions.AddPageRouteModelConvention("/ReceivablePixSettings", model => model.Selectors.Clear());
        options.Conventions.AddPageRouteModelConvention("/ReceivablePixTitle", model => model.Selectors.Clear());
    }
    if (!ReceivableReminders.Supports(product?.Slug))
        foreach (var page in new[] { "/ReceivableReminderSettings", "/ReceivableReminderHistory" })
            options.Conventions.AddPageRouteModelConvention(page, model => model.Selectors.Clear());
    if (FiscalDocuments.Supports(product?.Slug))
    {
        options.Conventions.AddPageRoute("/FiscalDirectory", "/fiscal/{id:guid?}");
        options.Conventions.AddPageRoute("/FiscalForm", "/fiscal/novo");
        options.Conventions.AddPageRoute("/FiscalForm", "/fiscal/{id:guid}/editar");
    }
    else
        foreach (var page in new[] { "/FiscalDirectory", "/FiscalForm", "/FiscalIssuer" })
            options.Conventions.AddPageRouteModelConvention(page, model => model.Selectors.Clear());
    if (product?.Slug != "extintores")
        foreach (var page in new[] { "/WorkshopIssuedInvoices", "/NfeInvalidationDirectory", "/NfeInvalidationForm" })
            options.Conventions.AddPageRouteModelConvention(page, model => model.Selectors.Clear());
    options.Conventions.AddPageRoute("/SecuritySystemForm", "/instalacoes/novo");
    options.Conventions.AddPageRoute("/SecurityOccurrenceForm", "/ocorrencias/novo");
    options.Conventions.AddPageRoute("/SecurityPartForm", "/pecas/novo");
    options.Conventions.AddPageRoute("/SecurityPlanForm", "/preventivas/novo");
    if (product?.Slug == "seguranca")
    {
        options.Conventions.AddPageRoute("/SecurityAssetDirectory", "/equipamentos/{id:guid?}");
        options.Conventions.AddPageRoute("/SecurityAssetForm", "/equipamentos/novo");
        options.Conventions.AddPageRoute("/SecurityAssetForm", "/equipamentos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SecuritySiteForm", "/unidades/novo");
        options.Conventions.AddPageRoute("/SecurityChecklists", "/checklists");
        options.Conventions.AddPageRoute("/SecurityChecklistForm", "/checklists/novo");
        options.Conventions.AddPageRoute("/SecurityChecklistForm", "/checklists/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SecurityHistory", "/historico");
        options.Conventions.AddPageRoute("/SecurityAgenda", "/agenda");
        options.Conventions.AddPageRoute("/SecurityVisitForm", "/agenda/novo");
        options.Conventions.AddPageRoute("/SecurityVisitForm", "/agenda/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SecurityQuotes", "/orcamentos/{id:guid?}");
        options.Conventions.AddPageRoute("/SecurityQuoteForm", "/orcamentos/novo");
        options.Conventions.AddPageRoute("/SecurityQuoteForm", "/orcamentos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SecurityFleetVehicleForm", "/frota/veiculos/novo");
        options.Conventions.AddPageRoute("/SecurityFleetVehicleForm", "/frota/veiculos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SecurityFleetUseForm", "/frota/usos/novo");
        options.Conventions.AddPageRoute("/SecurityFleetUseForm", "/frota/usos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SecurityFleetServiceForm", "/frota/registros/novo");
        options.Conventions.AddPageRoute("/SecurityFleetServiceForm", "/frota/registros/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SecurityServiceForm", SecurityServiceCatalog.Path + "/novo");
        options.Conventions.AddPageRoute("/SecurityServiceForm", SecurityServiceCatalog.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/SecurityContracts", "/contratos/{id:guid?}");
        options.Conventions.AddPageRoute("/SecurityContractForm", "/contratos/novo");
        options.Conventions.AddPageRoute("/SecurityContractForm", "/contratos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/WorkshopReceivableForm", "/contas-a-receber/nova");
        options.Conventions.AddPageRoute("/WorkshopReceivablePaymentForm", "/contas-a-receber/{id:guid}/parcelas/{number:int}/baixar");
    }
    else
    {
        options.Conventions.AddPageRouteModelConvention("/SecurityAssetDirectory", model => model.Selectors.Clear());
        options.Conventions.AddPageRouteModelConvention("/SecurityAssetForm", model => model.Selectors.Clear());
        options.Conventions.AddPageRouteModelConvention("/SecuritySites", model => model.Selectors.Clear());
        options.Conventions.AddPageRouteModelConvention("/SecuritySiteForm", model => model.Selectors.Clear());
        options.Conventions.AddPageRouteModelConvention("/SecurityQuotes", model => model.Selectors.Clear());
        options.Conventions.AddPageRouteModelConvention("/SecurityQuoteForm", model => model.Selectors.Clear());
        options.Conventions.AddPageRouteModelConvention("/SecurityServices", model => model.Selectors.Clear());
        options.Conventions.AddPageRouteModelConvention("/SecurityServiceForm", model => model.Selectors.Clear());
        options.Conventions.AddPageRouteModelConvention("/SecurityContracts", model => model.Selectors.Clear());
        options.Conventions.AddPageRouteModelConvention("/SecurityContractForm", model => model.Selectors.Clear());
        foreach (var page in new[] { "/SecurityReportDispatch", "/SecurityReportPolicy", "/SecurityReportPublic", "/SecurityVisitTimeSettings", "/SecurityEquipmentSettings", "/SecurityAssetFieldSettings", "/SecurityPhotoLocationSettings", "/SecuritySubscription", "/SecurityFleetDirectory", "/SecurityFleetVehicleForm", "/SecurityFleetUseForm", "/SecurityFleetServiceForm", "/SecurityPmocSettings", "/SecurityPmocPlan", "/SecurityPmocDraft" })
            options.Conventions.AddPageRouteModelConvention(page, model => model.Selectors.Clear());
    }
    if (product?.Slug == "extintores")
    {
        options.Conventions.AddPageRoute("/WorkshopCertificateForm", WorkshopCertificateLinks.Path + "/novo");
        options.Conventions.AddPageRoute("/WorkshopStock", "/estoque/{id:guid?}");
        options.Conventions.AddPageRoute("/WorkshopStockForm", "/estoque/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ExtinguisherAgenda", "/agenda/{id:guid?}");
        options.Conventions.AddPageRoute("/ExtinguisherVisitGroups", ExtinguisherSchedule.GroupPath + "/{id:guid?}");
        options.Conventions.AddPageRoute("/ExtinguisherVisitGroupForm", ExtinguisherSchedule.GroupPath + "/novo");
        options.Conventions.AddPageRoute("/ExtinguisherVisitGroupForm", ExtinguisherSchedule.GroupPath + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ExtinguisherRoutes", "/rota-coleta/{id:guid?}");
        options.Conventions.AddPageRoute("/WorkshopExpenseDirectory", WorkshopExpenses.Path);
        options.Conventions.AddPageRoute("/WorkshopExpenseDirectory", WorkshopExpenses.Path + "/recorrentes/{id:guid?}");
        options.Conventions.AddPageRoute("/WorkshopExpensePlanForm", WorkshopExpenses.Path + "/recorrentes/nova");
        options.Conventions.AddPageRoute("/WorkshopExpensePlanForm", WorkshopExpenses.Path + "/recorrentes/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ExtinguisherBoardPage", ExtinguisherBoard.Path);
        options.Conventions.AddPageRoute("/ExtinguisherReadyNoticePage", "/ordens/{id:guid}" + ExtinguisherReadyNotices.Suffix);
        options.Conventions.AddPageRoute("/ExtinguisherBookingHistory", "/ordens/{id:guid}/tentativas-agenda");
        options.Conventions.AddPageRoute("/WorkshopEmployeeDirectory", WorkshopEmployees.TechnicianPath);
        options.Conventions.AddPageRoute("/WorkshopEmployeeDirectory", WorkshopEmployees.SellerPath);
        options.Conventions.AddPageRoute("/WorkshopAuxiliaryDirectory", WorkshopAuxiliaries.Path + "/{tipo?}");
        options.Conventions.AddPageRoute("/WorkshopAuxiliaryForm", WorkshopAuxiliaries.Path + "/{tipo}/novo");
        options.Conventions.AddPageRoute("/WorkshopAuxiliaryForm", WorkshopAuxiliaries.Path + "/{tipo}/{id:guid}/editar");
        options.Conventions.AddPageRoute("/WorkshopCarrierDirectory", WorkshopCarriers.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/WorkshopCarrierForm", WorkshopCarriers.Path + "/nova");
        options.Conventions.AddPageRoute("/WorkshopCarrierForm", WorkshopCarriers.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ExtinguisherRouteForm", "/rota-coleta/nova");
        options.Conventions.AddPageRoute("/ExtinguisherRouteForm", "/rota-coleta/{id:guid}/editar");
        options.Conventions.AddPageRoute("/WorkshopCounterDirectory", "/balcao/{id:guid?}");
        options.Conventions.AddPageRoute("/WorkshopCounterForm", "/balcao/novo");
        options.Conventions.AddPageRoute("/WorkshopCounterForm", "/balcao/{id:guid}/editar");
        options.Conventions.AddPageRoute("/WorkshopQuery", "/consulta");
        options.Conventions.AddPageRoute("/WorkshopQuoteDirectory", "/orcamentos/{id:guid?}");
        options.Conventions.AddPageRoute("/WorkshopQuoteForm", "/orcamentos/novo");
        options.Conventions.AddPageRoute("/WorkshopQuoteForm", "/orcamentos/{id:guid}/editar");
        options.Conventions.AddPageRoute("/WorkshopInboundInvoiceDirectory", WorkshopInboundInvoices.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/WorkshopInboundInvoiceForm", WorkshopInboundInvoices.Path + "/nova");
        options.Conventions.AddPageRoute("/WorkshopInboundInvoiceForm", WorkshopInboundInvoices.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/WorkshopServiceCatalogDirectory", WorkshopServiceCatalog.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/WorkshopServiceCatalogForm", WorkshopServiceCatalog.Path + "/novo");
        options.Conventions.AddPageRoute("/WorkshopServiceCatalogForm", WorkshopServiceCatalog.Path + "/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ExtinguisherAppointmentForm", "/agenda/novo");
        options.Conventions.AddPageRoute("/ExtinguisherAgendaDocumentsPage", "/agenda/{id:guid}" + ExtinguisherAgendaDocuments.Suffix);
        options.Conventions.AddPageRoute("/ExtinguisherRechargeDocumentsPage", "/recargas-programadas/{id:guid}" + ExtinguisherRechargeDocuments.Suffix);
        options.Conventions.AddPageRoute("/ExtinguisherAppointmentForm", "/agenda/{id:guid}/editar");
        options.Conventions.AddPageRoute("/ExtinguisherRechargePlanForm", "/recargas-programadas/novo");
        options.Conventions.AddPageRoute("/WorkshopStockForm", "/estoque/novo");
        options.Conventions.AddPageRoute("/WorkshopSupplierForm", "/fornecedores/novo");
        options.Conventions.AddPageRoute("/WorkshopPurchaseForm", "/compras/nova");
        options.Conventions.AddPageRoute("/WorkshopPayableForm", "/contas-a-pagar/nova");
        options.Conventions.AddPageRoute("/WorkshopReceivableForm", "/contas-a-receber/nova");
        options.Conventions.AddPageRoute("/WorkshopReceivablePaymentForm", "/contas-a-receber/{id:guid}/parcelas/{number:int}/baixar");
        options.Conventions.AddPageRoute("/WorkshopCashForm", "/caixa/novo");
    }
    else
    {
        foreach (var page in new[] { "/WorkshopPurchases", "/WorkshopPurchaseForm", "/WorkshopPurchaseReceiptForm", "/ExtinguisherRoutes", "/ExtinguisherRouteForm",
            "/WorkshopCounterDirectory", "/WorkshopCounterForm", "/WorkshopQuery", "/WorkshopQuoteDirectory", "/WorkshopQuoteForm",
            "/WorkshopServiceCatalogDirectory", "/WorkshopServiceCatalogForm", "/WorkshopInboundInvoiceDirectory", "/WorkshopInboundInvoiceForm",
            "/WorkshopProductAbc", "/WorkshopIncomeStatement", "/WorkshopCarrierDirectory", "/WorkshopCarrierForm", "/WorkshopAuxiliaryDirectory", "/WorkshopAuxiliaryForm",
            "/WorkshopExpenseDirectory", "/WorkshopExpensePlanForm", "/ExtinguisherBoardPage", "/ExtinguisherBookingHistory", "/ExtinguisherReadyNoticePage", "/ExtinguisherAgendaDocumentsPage", "/ExtinguisherRechargeDocumentsPage",
            "/WorkshopCertificates", "/WorkshopCertificateForm", "/WorkshopCertificatePublic", "/ExtinguisherLabel", "/ExtinguisherVisitGroups", "/ExtinguisherVisitGroupForm" })
            options.Conventions.AddPageRouteModelConvention(page, model => model.Selectors.Clear());
    }
    if (WorkshopEmployee.Supports(product?.Slug))
    {
        options.Conventions.AddPageRoute("/WorkshopEmployeeDirectory", WorkshopEmployees.Path + "/{id:guid?}");
        options.Conventions.AddPageRoute("/WorkshopEmployeeForm", WorkshopEmployees.Path + "/novo");
        options.Conventions.AddPageRoute("/WorkshopEmployeeForm", WorkshopEmployees.Path + "/{id:guid}/editar");
    }
    else
    {
        options.Conventions.AddPageRouteModelConvention("/WorkshopEmployeeDirectory", model => model.Selectors.Clear());
        options.Conventions.AddPageRouteModelConvention("/WorkshopEmployeeForm", model => model.Selectors.Clear());
    }
    if (!WorkshopSupportGuide.Supports(product?.Slug))
        options.Conventions.AddPageRouteModelConvention("/WorkshopSupportGuidePage", model => model.Selectors.Clear());
    if (!WorkshopCommercialSettings.Supports(product?.Slug))
        options.Conventions.AddPageRouteModelConvention("/WorkshopCommercial", model => model.Selectors.Clear());
    if (!WorkshopCompanyAccount.Supports(product?.Slug))
        options.Conventions.AddPageRouteModelConvention("/WorkshopAccountPage", model => model.Selectors.Clear());
});
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi("v1");
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = 4 * 1024 * 1024);
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    if (IPAddress.TryParse(config["Tonni:ProxyAddress"], out var proxy)) options.KnownProxies.Add(proxy);
});

if (product is not null)
{
    var local = builder.Environment.IsDevelopment();
    var origin = new Uri(Need("Tonni:PublicOrigin"), UriKind.Absolute);
    if ((origin.Scheme != "https" && !(local && origin.Scheme == "http")) || origin.AbsolutePath != "/"
        || origin.Query.Length != 0 || origin.Fragment.Length != 0 || origin.UserInfo.Length != 0)
        throw new InvalidOperationException("Configure apenas o endereço público do Tonni, com HTTPS em produção.");
    var audience = "tonni-" + product.Slug;
    var keys = Path.GetFullPath(Need("Tonni:KeyDirectory"));
    builder.Services.AddSingleton(product);
    builder.Services.AddDataProtection().UseTonniIdentityKeys(product, keys);
    builder.Services.AddAntiforgery(options =>
    {
        options.HeaderName = "X-Tonni-CSRF";
        options.Cookie.Name = audience + ".csrf";
        options.Cookie.Path = product.Prefix;
        options.Cookie.SecurePolicy = local ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    });
    builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
        .AddCookie(options =>
        {
            options.LoginPath = "/login";
            options.ReturnUrlParameter = "voltar";
            options.Cookie.Name = audience + ".acesso";
            options.Cookie.Path = product.Prefix;
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = local ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = false;
            options.EventsType = typeof(LocalCookieEvents);
        });
    builder.Services.AddScoped<LocalCookieEvents>();
    builder.Services.AddScoped<LocalAuthentication>();
    builder.Services.AddScoped<AccountSettings>();
    builder.Services.AddScoped<AccountNotices>();
    builder.Services.AddScoped<ClimateAssets>();
    builder.Services.AddScoped<ClimateNameplate>();
    builder.Services.AddScoped<ClimateClientRegistration>();
    builder.Services.AddScoped<ClimateAssetImports>();
    builder.Services.AddSingleton(services => new ClimateMediaReader(config["Tonni:ImportacaoClima:Python"],
        Path.Combine(AppContext.BaseDirectory, "climatizacao-leitura", "ler_material.py"), config["Tonni:ImportacaoClima:ModeloAudio"],
        services.GetRequiredService<FileVerification>()));
    builder.Services.AddScoped<ClimatePlans>();
    builder.Services.AddScoped<ClimateProcedures>();
    builder.Services.AddScoped<ClimateMaintenancePlans>();
    builder.Services.AddScoped<ClimateSitePmocs>();
    builder.Services.AddScoped<ClimateQuickPmoc>();
    if (product.Slug == "climatizacao") builder.Services.AddSingleton(new ClimateSiteMaintenanceVerificationAddress(
        origin.GetLeftPart(UriPartial.Authority) + product.Prefix + ClimateSiteMaintenance.VerificationPath));
    builder.Services.AddScoped<ClimateSiteMaintenance>();
    builder.Services.AddScoped<ClimateOrderBoard>();
    builder.Services.AddScoped<ClimateOrderDirectory>();
    builder.Services.AddScoped<ClimateOrderDirectorySettings>();
    builder.Services.AddScoped<ClimateOrderParts>();
    builder.Services.AddScoped<ClimateOrderIntake>();
    builder.Services.AddScoped<ClimateOrderDrafts>();
    builder.Services.AddScoped<ClimateOrderCatalogRegistration>();
    builder.Services.AddScoped<ClimateCommercial>();
    builder.Services.AddScoped<ClimateQuotePayments>();
    builder.Services.AddScoped<SolarSales>();
    builder.Services.AddScoped<SolarEngineering>();
    builder.Services.AddScoped<SolarCompanyExports>();
    builder.Services.AddScoped<SolarCompanyLifecycle>();
    builder.Services.AddScoped<SolarPlanModules>();
    if (SolarPlanPortal.Supports(product.Slug))
    {
        var planSection = SolarPlanPortal.ConfigurationPath(product.Slug) + ":Pix";
        builder.Services.AddScoped(services => new SolarPlanPortal(services.GetRequiredService<TonniDb>(), services.GetRequiredService<Access>(),
            services.GetRequiredService<AccessService>(), services.GetRequiredService<IDataProtectionProvider>(), services.GetRequiredService<TimeProvider>(),
            config.GetSection(planSection).Get<SolarPlanPixConfig>()));
    }
    builder.Services.AddScoped<SolarHandoverSignatures>();
    if (product.Slug == "energia-solar")
    {
        var simulator = config["Tonni:SolarMeta:LocalSimulator"];
        var originMeta = new Uri(simulator ?? SolarMetaClient.OfficialOrigin, UriKind.Absolute);
        if (simulator is not null && (!local || !originMeta.IsLoopback || originMeta.Scheme != "http"
            || originMeta.AbsolutePath != "/" || originMeta.Query.Length != 0 || originMeta.Fragment.Length != 0 || originMeta.UserInfo.Length != 0))
            throw new InvalidOperationException("O simulador da Meta deve usar um endereço local em Desenvolvimento.");
        builder.Services.AddHttpClient("meta-solar", http =>
        {
            http.BaseAddress = originMeta;
            http.Timeout = TimeSpan.FromSeconds(8);
            http.MaxResponseContentBufferSize = 512 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false }).RemoveAllLoggers();
        builder.Services.AddScoped(services => new SolarMetaClient(
            services.GetRequiredService<IHttpClientFactory>().CreateClient("meta-solar"),
            config["Tonni:SolarMeta:GraphVersion"] ?? SolarMetaClient.DefaultVersion, config["Tonni:SolarMeta:AppSecret"]));
        builder.Services.AddScoped<SolarMetaConnections>();
    }
    builder.Services.AddScoped<RentalAvailability>();
    builder.Services.AddScoped<RentalAssets>();
    builder.Services.AddScoped<RentalAssetCategories>();
    builder.Services.AddScoped<RentalLocations>();
    builder.Services.AddScoped<RentalFinancialCategories>();
    builder.Services.AddScoped<RentalLateCharges>();
    builder.Services.AddScoped<DirectoryCsvImports>();
    builder.Services.AddScoped<RentalManagementReports>();
    builder.Services.AddScoped<RentalReportSchedules>();
    builder.Services.AddScoped<RentalModules>();
    builder.Services.AddScoped<RentalPlanPortal>();
    builder.Services.AddScoped<RentalAccountClosure>();
    builder.Services.AddSingleton<RentalCalendarDestinations>();
    builder.Services.AddScoped<RentalCalendar>();
    builder.Services.AddScoped<RentalMaintenanceService>();
    builder.Services.AddScoped<RentalPricing>();
    builder.Services.AddScoped<RentalQuotes>();
    builder.Services.AddScoped<RentalQuoteClientDrafts>();
    builder.Services.AddScoped<RentalBookings>();
    builder.Services.AddScoped<RentalOperationsDirectory>();
    builder.Services.AddScoped<RentalOpening>();
    builder.Services.AddScoped<RentalAmendments>();
    builder.Services.AddScoped<RentalPublicCatalog>();
    builder.Services.AddScoped<RentalDeliveries>();
    builder.Services.AddScoped<ClimatePortal>();
    builder.Services.AddScoped<ClimateCustomerSpace>();
    builder.Services.AddScoped<ClimateMonitoringBilling>();
    if (product.Slug == "climatizacao") builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddSingleton(config.GetSection("Tonni:ClimateMonitoringBilling").Get<ClimateMonitoringBillingSettings>()
        ?? new ClimateMonitoringBillingSettings(0, null, null, null, null));
    if (product.Slug == "climatizacao")
    {
        builder.Services.AddScoped<ClimateFeedback>();
        builder.Services.AddScoped<ClimateOwnAccounts>();
        builder.Services.AddScoped<ClimateHardwareOrders>();
        builder.Services.AddSingleton(new ClimateReportDeliveryTestMode(builder.Environment.IsDevelopment()
            && config.GetValue<bool>("Tonni:ClimateReportDeliveryTestMode")));
        builder.Services.AddScoped<ClimateReportDelivery>();
        builder.Services.AddSingleton(ClimateFeedbackChannels.FromConfiguration(config, builder.Environment.IsDevelopment()));
        builder.Services.AddScoped<ClimateMonitoringOfferNotices>();
        builder.Services.AddSingleton(ClimateMonitoringOfferChannels.FromConfiguration(config, builder.Environment.IsDevelopment()));
    }
    builder.Services.AddScoped<ClimateQrRequests>();
    builder.Services.AddScoped<ClimateRenewalSignatures>();
    builder.Services.AddScoped<ClimateMonitoring>();
    builder.Services.AddScoped<ClimateSitradConnections>();
    builder.Services.AddScoped<ClimateCalculators>();
    builder.Services.AddScoped<ClimateCalculatorSettings>();
    builder.Services.AddScoped<ClimateScreenPins>();
    builder.Services.AddScoped<ClimateAgenda>();
    builder.Services.AddScoped<ClimateReport>();
    builder.Services.AddScoped<ClimatePeriodReports>();
    builder.Services.AddScoped<ClimateManagementReports>();
    builder.Services.AddScoped<ClimateTechnicians>();
    builder.Services.AddScoped<ClimateServiceCatalog>();
    builder.Services.AddScoped<ClimateBilling>();
    builder.Services.AddScoped<ClimateCashAccounts>();
    builder.Services.AddScoped<ClimateFinancialCategories>();
    builder.Services.AddScoped<ClimateSuppliers>();
    builder.Services.AddScoped<ClimateCostCenters>();
    builder.Services.AddScoped<ClimateAftercare>();
    builder.Services.AddScoped<ClimateVisitRegistration>();
    builder.Services.AddScoped<ClimateRecordedVisitMaterial>();
    builder.Services.AddScoped<ClimateServiceVisits>();
    builder.Services.AddScoped<ClimateToday>();
    builder.Services.AddScoped<ClimateDeadlines>();
    builder.Services.AddScoped<ClimateInventory>();
    builder.Services.AddScoped<ClimateCosts>();
    builder.Services.AddAuthorization();
    builder.Services.AddDbContext<TonniDb>(options => TonniDb.UseTonniMySql(options, Need("Tonni:Database")));
    builder.Services.AddScoped<Access>();
    builder.Services.AddScoped<AccessService>();
    builder.Services.AddScoped<RentalReminders>();
    builder.Services.AddSingleton(RentalReminderChannels.FromConfiguration(config, builder.Environment.IsDevelopment()));
    builder.Services.AddScoped<CompanyService>();
    builder.Services.AddScoped<ClimateAuditDirectory>();
    builder.Services.AddScoped<AppearanceService>();
    builder.Services.AddScoped<ClimateCompanyIdentity>();
    builder.Services.AddScoped<DocumentTemplates>();
    builder.Services.AddScoped<ApprovalPolicies>();
    builder.Services.AddScoped<StageTransitions>();
    builder.Services.AddScoped<WorkflowFields>();
    builder.Services.AddScoped<StageDocuments>();
    builder.Services.AddScoped<TeamAdministration>();
    builder.Services.AddScoped<OrderDocuments>();
    builder.Services.AddScoped<ClientDirectory>();
    builder.Services.AddScoped<CatalogService>();
    builder.Services.AddScoped<WorkService>();
    builder.Services.AddScoped<WaterOrderAgenda>();
    builder.Services.AddScoped<WaterOperationalReports>();
    builder.Services.AddScoped<WaterDashboard>();
    builder.Services.AddScoped<WaterStockCosts>();
    builder.Services.AddScoped<WaterSalesResults>();
    builder.Services.AddScoped<SupportService>();
    builder.Services.AddScoped<SecurityOperations>();
    builder.Services.AddScoped<SecurityAssets>();
    builder.Services.AddScoped<SecurityClientEquipmentRegistration>();
    builder.Services.AddScoped<SecurityQuotes>();
    builder.Services.AddScoped<SecurityServiceCatalog>();
    builder.Services.AddScoped<SecurityContracts>();
    builder.Services.AddScoped<SecurityInventory>();
    builder.Services.AddScoped<SecurityAnalytics>();
    builder.Services.AddScoped<SecurityOrderReports>();
    if (product.Slug == "seguranca")
    {
        builder.Services.AddScoped<SecurityReportDeliveries>();
        builder.Services.AddScoped<SecuritySubscriptionPortal>();
    }
    builder.Services.AddScoped<ExtinguisherValidity>();
    builder.Services.AddScoped<ExtinguisherAssistanceReport>();
    builder.Services.AddScoped<ExtinguisherCustomerAssets>();
    builder.Services.AddScoped<ExtinguisherAssets>();
    builder.Services.AddScoped<WorkshopQueries>();
    builder.Services.AddScoped<WorkshopQuotes>();
    builder.Services.AddScoped<WorkshopServiceCatalog>();
    builder.Services.AddScoped<WorkshopInboundInvoices>();
    builder.Services.AddScoped<WorkshopCarriers>();
    if (WorkshopEmployee.Supports(product.Slug)) builder.Services.AddScoped<WorkshopEmployees>();
    if (product.Slug == "extintores")
    {
        builder.Services.AddScoped<WorkshopAuxiliaries>();
        builder.Services.AddScoped<ExtinguisherBoard>();
        builder.Services.AddScoped<ExtinguisherOrderDirectory>();
        builder.Services.AddScoped<ExtinguisherReadyNotices>();
        
        builder.Services.AddScoped<ExtinguisherAgendaDocuments>();
        builder.Services.AddScoped<ExtinguisherRechargeDocuments>();
    }
    if (WorkshopCompanyAccount.Supports(product.Slug)) builder.Services.AddScoped<WorkshopCompanyAccount>();
    if (product.Slug is "agua-e-gas" or "extintores") builder.Services.AddScoped<OrderAttachments>();
    builder.Services.AddScoped<WorkshopCommercialSettings>();
    builder.Services.AddScoped<WorkshopCertificateLinks>();
    builder.Services.AddSingleton<WorkshopCertificateWhatsApp>();
    builder.Services.AddScoped<ExtinguisherSchedule>();
    builder.Services.AddScoped<ExtinguisherRouting>();
    builder.Services.AddScoped<ExtinguisherRoutePlanning>();
    builder.Services.AddHttpClient("mapas-extintores", client => client.Timeout = TimeSpan.FromSeconds(12))
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false }).RemoveAllLoggers();
    builder.Services.AddScoped(services => new ExtinguisherGoogleRouting(
        services.GetRequiredService<IHttpClientFactory>().CreateClient("mapas-extintores"), config["Tonni:GoogleMapsRoutesKey"]));
    builder.Services.AddScoped<ExtinguisherRechargePlans>();
    builder.Services.AddScoped<WorkshopInventory>();
    builder.Services.AddScoped<WorkshopCounting>();
    builder.Services.AddScoped<WorkshopSuppliers>();
    builder.Services.AddScoped<RentalPurchasing>();
    builder.Services.AddScoped<WorkshopPurchasing>();
    builder.Services.AddScoped<WorkshopPayables>();
    builder.Services.AddScoped<WorkshopExpenses>();
    if (product.Slug == "extintores") builder.Services.AddScoped<NfeInvalidations>();
    builder.Services.AddScoped<WorkshopReceivables>();
    builder.Services.AddSingleton<LocalFormDrafts>();
    if (product.Slug is "agua-e-gas" or "extintores" or "locacao")
        builder.Services.AddScoped<PurchaseFormDrafts>();
    if (product.Slug == "dedetizacao")
    {
        builder.Services.AddScoped<PestInspectionDrafts>();
    }
    builder.Services.AddScoped<WorkshopCash>();
    builder.Services.AddScoped<RentalCashAccounts>();
    builder.Services.AddScoped<WorkshopCounter>();
    if (product.Slug == "extintores")
    {
        builder.Services.AddScoped<WorkshopManagementReports>();
        builder.Services.AddScoped<ExtinguisherDashboard>();
    }
    builder.Services.AddScoped<PestPlaces>();
    builder.Services.AddScoped<SstStructure>();
    builder.Services.AddScoped<SstThirdPartyPortal>();
    builder.Services.AddScoped<SstWorkerImports>();
    builder.Services.AddScoped<SstGroupImports>();
    builder.Services.AddScoped<SstGroupBatches>();
    builder.Services.AddScoped<SstPrevention>();
    builder.Services.AddScoped<SstErgonomics>();
    builder.Services.AddScoped<SstQuestionnaires>();
    builder.Services.AddScoped<SstQuestionnaireResponses>();
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddScoped<SstCipaBallotBox>();
    builder.Services.AddScoped<SstCipa>();
    builder.Services.AddScoped<SstWorkPermits>();
    builder.Services.AddScoped<SstComplaints>();
    builder.Services.AddScoped<SstInspections>();
    builder.Services.AddScoped<SstDeviationConfiguration>();
    builder.Services.AddScoped<SstDeviationReports>();
    builder.Services.AddScoped<SstRiskObservations>();
    builder.Services.AddScoped<SstAccidents>();
    builder.Services.AddScoped<SstPpe>();
    builder.Services.AddScoped<SstPpeSheets>();
    builder.Services.AddScoped<SstWorkerTransfers>();
    builder.Services.AddScoped<SstPpeSignatures>();
    builder.Services.AddScoped<SstTrainings>();
    builder.Services.AddScoped<SstTrainingRequestPortal>();
    builder.Services.AddScoped<SstPortal>();
    builder.Services.AddScoped<SstPortalLearning>();
    builder.Services.AddScoped<SstAgenda>();
    builder.Services.AddScoped<SstRelationships>();
    builder.Services.AddScoped<SstProjectProduction>();
    builder.Services.AddScoped<SstClinicalAuthorizations>();
    builder.Services.AddScoped<SstEncounters>();
    builder.Services.AddScoped<SstExams>();
    builder.Services.AddScoped<SstExamNotices>();
    builder.Services.AddScoped<SstPcmso>();
    builder.Services.AddScoped<SstPcmsoAnnualIssuance>();
    builder.Services.AddScoped<SstCertificates>();
    builder.Services.AddScoped<SstCompanyDashboard>();
    builder.Services.AddScoped<SstFapRecords>();
    builder.Services.AddScoped<SstExposureRecords>();
    builder.Services.AddScoped<SstInssBenefits>();
    builder.Services.AddScoped<SstWorkSchedules>();
    builder.Services.AddScoped<SstArchive>();
    if (product.Slug == "sst")
    {
        builder.Services.AddSingleton(SstSmtpPolicy.FromConfiguration(config));
        builder.Services.AddScoped<SstSmtpSettings>();
    }
    builder.Services.AddScoped<SstTechnicalReports>();
    builder.Services.AddScoped<SstEsocialProfiles>();
    builder.Services.AddScoped<SstEsocialSources>();
    builder.Services.AddSingleton(new SstEsocialEventXml(config["Tonni:Esocial:EventSchemas"]));
    builder.Services.AddScoped(services => new SstEsocialEvents(services.GetRequiredService<TonniDb>(), services.GetRequiredService<Access>(),
        services.GetRequiredService<AccessService>(), product, services.GetRequiredService<SstEsocialSources>(),
        services.GetRequiredService<SstEsocialEventXml>(), services.GetRequiredService<IDataProtectionProvider>(), config["Tonni:Esocial:BatchSchema"]));
    builder.Services.AddScoped<PestMonitoring>();
    builder.Services.AddScoped<PestInventory>();
    builder.Services.AddScoped<PestVisits>();
    builder.Services.AddScoped<PestRouting>();
    builder.Services.AddScoped<PestCommercial>();
    builder.Services.AddScoped<PestIntake>();
    builder.Services.AddSingleton<PestWhatsAppSettings>();
    builder.Services.AddScoped<PestEquipmentService>();
    builder.Services.AddScoped<PestDocuments>();
    builder.Services.AddScoped<PestIssuer>();
    builder.Services.AddScoped<PestExpenses>();
    builder.Services.AddScoped<PestExpenseCatalog>();
    builder.Services.AddScoped<PestCommissionClosings>();
    builder.Services.AddScoped<PestReports>();
    builder.Services.AddScoped<PestCashPositions>();
    builder.Services.AddScoped<PestRecurringContracts>();
    builder.Services.AddScoped<CompanyIntegrations>();
    builder.Services.AddScoped<WaterPricing>();
    builder.Services.AddScoped<ReceivablePix>();
    if (ReceivableReminders.Supports(product.Slug))
    {
        builder.Services.AddScoped<ReceivableReminders>();
        builder.Services.AddSingleton(ReceivableReminderChannels.FromConfiguration(config, builder.Environment.IsDevelopment()));
    }
    builder.Services.AddScoped<WaterInventory>();
    builder.Services.AddScoped<WaterPurchasing>();
    builder.Services.AddScoped<WaterVessels>();
    builder.Services.AddScoped<WaterLoans>();
    builder.Services.AddScoped<WaterSupplyContracts>();
    builder.Services.AddScoped<WaterSupplyBilling>();
    if (product.Slug == "agua-e-gas")
    {
        builder.Services.AddScoped<WaterDocumentDeliveries>();
        builder.Services.AddScoped<WaterFiscalAccountant>();
        builder.Services.AddSingleton<WaterDocumentChannels>();
    }
    builder.Services.AddScoped<WaterCounterSales>();
    builder.Services.AddScoped<WaterRouteCosts>();
    builder.Services.AddScoped<WaterPublicOrders>();
    builder.Services.AddScoped<WaterDeliveryRouting>();
    builder.Services.AddScoped<WaterRouteSettlements>();
    builder.Services.AddScoped<FiscalDocuments>();
    builder.Services.AddScoped<Nfse>();
    builder.Services.AddSingleton(NfseTransport.FromConfiguration(config));
    builder.Services.AddScoped<Nfe>();
    builder.Services.AddSingleton(NfeTransport.FromConfiguration(config));
    if (product.Slug is "agua-e-gas" or "sst" or "climatizacao" or "locacao" or "extintores" or "seguranca" or "dedetizacao" or "energia-solar")
    {
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            var policy = product.Slug switch
            {
                "sst" => "votacao-cipa", "climatizacao" => "portal-climatizacao", "locacao" => "catalogo-locacao",
                "extintores" => "certificado-extintores", "seguranca" => "relatorio-visita-publico", "dedetizacao" => "captacao-dedetizacao",
                "energia-solar" => SolarEngineering.PublicProposalPolicy, _ => "pedido-publico"
            };
            options.AddPolicy(policy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "desconhecido", _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = product.Slug == "dedetizacao" ? 30 : 90, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
                }));
            if (product.Slug == "climatizacao")
                options.AddPolicy("espaco-cliente-entrada", context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "desconhecido", _ => new FixedWindowRateLimiterOptions
                    { PermitLimit = 16, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            if (product.Slug == "agua-e-gas")
                options.AddPolicy("documento-agua", context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "desconhecido", _ => new FixedWindowRateLimiterOptions
                    { PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            if (product.Slug == "sst")
            {
                options.AddPolicy("denuncia-reservada", context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "desconhecido", _ => new FixedWindowRateLimiterOptions
                    { PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
                options.AddPolicy("responder-questionario", context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "desconhecido", _ => new FixedWindowRateLimiterOptions
                    { PermitLimit = 180, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
                options.AddPolicy("assinar-epi", context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "desconhecido", _ => new FixedWindowRateLimiterOptions
                    { PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
                options.AddPolicy("portal-cursos", context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "desconhecido", _ => new FixedWindowRateLimiterOptions
                    { PermitLimit = 120, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
                options.AddPolicy("solicitar-treinamento", context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "desconhecido", _ => new FixedWindowRateLimiterOptions
                    { PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            }
            if (product.Slug == "climatizacao")
                options.AddPolicy("leituras-climatizacao", context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "desconhecido", _ => new FixedWindowRateLimiterOptions
                    { PermitLimit = 180, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            if (product.Slug == "dedetizacao")
                options.AddPolicy("captacao-whatsapp", context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "desconhecido", _ => new FixedWindowRateLimiterOptions
                    { PermitLimit = 240, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
    }
    builder.Services.AddScoped<SecurityChecklists>();
    if (expansionProduct)
    {
        builder.Services.AddScoped<ExpansionDirectory>();
        if(product.Slug=="logistica")builder.Services.AddHostedService<DeliveryNoticesWorker>();
        builder.Services.AddScoped<ExpansionTrials>();
        builder.Services.AddScoped<ExpansionSubscriptions>();
        builder.Services.AddSingleton(TrialConfiguration.From(config,product));
    }
    if (product.Slug=="advocacia")
    {
        builder.Services.AddHttpClient("consultas-advocacia",http=>http.Timeout=TimeSpan.FromSeconds(25))
            .ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler {AllowAutoRedirect=false,UseCookies=false}).RemoveAllLoggers();
        builder.Services.AddScoped(services=>
        {
            var branch=services.GetRequiredService<Access>().Current?.BranchId??Guid.Empty;
            var local=builder.Environment.IsDevelopment() && config["Tonni:Advocacia:Consultas:Local:Url"]!=null;
            var options=config.GetSection("Tonni:Advocacia:Consultas:"+(local?"Local":branch.ToString("D")));
            return new LegalResearchSource(services.GetRequiredService<IHttpClientFactory>().CreateClient("consultas-advocacia"),
                branch,options["Url"],options["Token"],options["Nome"],local);
        });
        builder.Services.AddScoped<LegalResearch>();
        builder.Services.AddSingleton<ILegalReader>(new LocalLegalReader(config["Tonni:Advocacia:AssistenteLocal:Diretorio"]));
        builder.Services.AddScoped<LegalAssistant>();
        builder.Services.AddHttpClient("mapas-advocacia",client=>client.Timeout=TimeSpan.FromSeconds(12))
            .ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler {AllowAutoRedirect=false}).RemoveAllLoggers();
        builder.Services.AddScoped(services=>new ExtinguisherGoogleRouting(
            services.GetRequiredService<IHttpClientFactory>().CreateClient("mapas-advocacia"),config["Tonni:Advocacia:GoogleMapsRoutesKey"]));
    }
    if (SenderDomain.Supports(product.Slug)) builder.Services.AddSender();
    if (product.Slug == "editais")
    {
        builder.Services.AddMemoryCache();
        // As consultas históricas de atas no PNCP podem demorar mais de oito segundos para enviar os cabeçalhos.
        builder.Services.AddHttpClient<ExpansionTenders>(client => client.Timeout = TimeSpan.FromSeconds(25));
        builder.Services.AddHttpClient<PublicProcurement>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(25);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("TonniCore/1.0 (consulta-publica-de-editais)");
            client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("pt-BR");
        })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
    }
    if (meetingMedia is not null)
    {
        builder.Services.AddSingleton(meetingMedia);
        builder.Services.AddScoped<ExpansionMeetings>();
        builder.Services.AddSingleton<MeetingChatTicket>();
        builder.Services.AddRateLimiter(options => options.AddPolicy("chat-convidado", context =>
        {
            var pass = context.RequestServices.GetRequiredService<MeetingChatTicket>().Read(context.Request);
            var key = pass?.Invite.ToString("N") ?? "sem-sessao-" + context.Connection.RemoteIpAddress;
            return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
            { PermitLimit = 90, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
        }));
    }
    if (product.Slug is "editais" or "videoconferencia" or "oticas" or "logistica")
        builder.Services.AddRateLimiter(options => options.AddPolicy("publico-expansao", context =>
            RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })));
    if (product.Slug == "recarga")
    {
        builder.Services.AddScoped<ExpansionCharging>();
        builder.Services.AddSingleton<ExpansionChargingEndpoint>();
    }
    builder.Services.AddScoped<SecurityScheduling>();
    builder.Services.AddScoped<SecurityFleet>();
    builder.Services.AddScoped<SecurityPmoc>();
    builder.Services.AddScoped(services => new EsocialQueue(services.GetRequiredService<TonniDb>(), services.GetRequiredService<Access>(),
        services.GetRequiredService<AccessService>(), services.GetRequiredService<WorkService>(), product, config["Tonni:Esocial:BatchSchema"]));
    builder.Services.AddHttpClient("estimativas", client => client.Timeout = TimeSpan.FromSeconds(12));
    builder.Services.AddScoped(services => new ExternalEstimates(
        services.GetRequiredService<IHttpClientFactory>().CreateClient("estimativas"), services.GetRequiredService<Access>(),
        product, config["Tonni:OpenRouteKey"]));
    builder.Services.AddSingleton<IObjectStore>(_ => new S3ObjectStore(Need("Tonni:S3Endpoint"), "tonni-" + product.Slug,
        Need("Tonni:S3AccessKey"), Need("Tonni:S3SecretKey")));
    builder.Services.AddSingleton(new FileVerification(config["Tonni:ScannerHost"], config.GetValue("Tonni:ScannerPort", 3310), !local));
    builder.Services.AddSingleton(new ProductSession(product, origin.GetLeftPart(UriPartial.Authority),
        config.GetValue("Tonni:TwoFactorEnabled", false)));
}

var app = builder.Build();
app.UseForwardedHeaders();
app.Use(async (request, next) =>
{
    request.Response.Headers["X-Content-Type-Options"] = "nosniff";
    request.Response.Headers["Referrer-Policy"] = "no-referrer";
    var mapFrame = product?.Slug == "climatizacao" && request.Request.Path.StartsWithSegments("/climatizacao/ordens")
        && !string.IsNullOrWhiteSpace(config["Tonni:ClimateMapsEmbedKey"]) ? "; frame-src https://www.google.com" : "";
    var mediaPolicy = meetingMedia?.Origin is { } mediaOrigin
        ? "; connect-src 'self' " + mediaOrigin.GetLeftPart(UriPartial.Authority) + " "
            + meetingMedia.HttpOrigin!.GetLeftPart(UriPartial.Authority) : "";
    if(product?.Slug=="videoconferencia")
    {
        var room=request.Request.Path.StartsWithSegments("/videoconferencia/sala")
            || request.Request.Path.StartsWithSegments("/videoconferencia/participar");
        mediaPolicy+=room?"; media-src 'self' blob: https:":"; media-src 'self' blob:";
    }
    request.Response.Headers["Content-Security-Policy"] = "default-src 'self'; img-src 'self' data: blob:; script-src 'self'; style-src 'self' 'unsafe-inline'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'" + mapFrame + mediaPolicy;
    if (product is null && request.Request.Path != "/" && request.Request.Path != "/saude"
        && !request.Request.Path.StartsWithSegments("/css") && !request.Request.Path.StartsWithSegments("/brand")
        && !request.Request.Path.StartsWithSegments("/js"))
    {
        request.Response.StatusCode = 404;
        return;
    }
    await next();
});

if (product is not null)
{
    app.Use(async (request, next) =>
    {
        if (!request.Request.Path.StartsWithSegments(product.Prefix)) { request.Response.StatusCode = 404; return; }
        await next();
    });
    app.UsePathBase(product.Prefix);
}
app.UseExceptionHandler(error => error.Run(Ui.ShowStatusAsync));
app.UseStatusCodePages(status => Ui.ShowStatusAsync(status.HttpContext));
app.UseStaticFiles();
var storedBrand = Path.Combine(AppContext.BaseDirectory, "wwwroot", "brand");
if (Directory.Exists(storedBrand))
    app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(storedBrand), RequestPath = "/brand" });
app.UseRouting();
if (product?.Slug == "recarga") app.UseWebSockets();
if (product?.Slug is "agua-e-gas" or "sst" or "climatizacao" or "locacao" or "extintores" or "seguranca" or "dedetizacao" or "energia-solar" or "editais" or "videoconferencia" or "oticas" or "logistica") app.UseRateLimiter();
app.MapGet("/saude", async (HttpContext context) =>
{
    if (product is null) return Results.Ok(new { status = "ok" });
    var db = context.RequestServices.GetRequiredService<TonniDb>();
    return await db.Database.CanConnectAsync(context.RequestAborted) ? Results.Ok(new { status = "ok" }) : Results.StatusCode(503);
});

if (product is not null)
{
    app.UseAuthentication();
    app.UseMiddleware<AccountScopeMiddleware>();
    app.UseAuthorization();
    if (expansionProduct) app.MapExpansionApi();
    if(product.Slug=="logistica")app.MapDeliveryTracking();
    if (product.Slug == "recarga")
        app.MapGet("/ocpp/{station}", (HttpContext http, string station, ExpansionChargingEndpoint endpoint, ExpansionCharging charging) =>
            endpoint.ConnectAsync(http, station, charging)).AllowAnonymous();
    app.MapGet("/field.webmanifest", async (AppearanceService appearance, Access access, CancellationToken ct) =>
    {
        access.Require(Permission.Operations);
        var theme = await appearance.ReadAsync(ct);
        return Results.Json(new
        {
            name = theme.DisplayName + " · " + theme.FieldName, short_name = theme.FieldName, start_url = product.Prefix + "/campo",
            scope = product.Prefix + "/", display = "standalone", theme_color = theme.Color, background_color = product.Light,
            icons = new[] { new { src = theme.Logo(product), sizes = "any", type = "image/png" } }
        }, contentType: "application/manifest+json");
    });
    app.MapOpenApi("/api/{documentName}/openapi.json").RequireAuthorization();
    app.MapTonniApi();
    app.MapClientDirectoryApi(product);
    app.MapDocumentTemplatesApi();
    app.MapStageDocumentsApi();
    app.MapTeamApi(product);
    app.MapCompanyIntegrationsApi();
    if (ReceivablePix.Supports(product.Slug)) app.MapReceivablePixApi();
    if (WorkshopCompanyAccount.Supports(product.Slug)) app.MapWorkshopCompanyAccountApi();
    if (ReceivableReminders.Supports(product.Slug)) app.MapReceivableReminderApi();
    if (product.Slug == "agua-e-gas")
    {
        app.MapOrderAttachmentsApi();
        app.MapWaterPricingApi();
        app.MapWaterInventoryApi();
        app.MapWaterSalesResultApi();
        app.MapWaterVesselsApi();
        app.MapWaterSupplyApi();
        app.MapWaterDocumentDeliveryApi();
        app.MapWaterOperationalReportsApi();
        app.MapCompanySubscriptionApi(schedulesCancellation: true);
        app.MapWaterCounterApi();
        app.MapWorkshopCommercialApi();
        app.MapWaterRouteCostsApi();
        app.MapWaterPublicOrdersApi();
        app.MapWaterDeliveryApi();
        app.MapWaterRouteSettlementApi();
        app.MapFiscalApi();
        app.MapWorkshopPayablesApi();
        app.MapWorkshopReceivablesApi(water: true);
        app.MapWorkshopCashApi();
    }
    if (product.Slug == "sst")
    {
        app.MapGet("/api/v1/empregadores", (CompanyService service, string? q, string? nome, string? email, string? inscricao,
            string? situacao, string? ordem, int? page, int? size, CancellationToken ct) =>
            service.SstEmployersAsync(new(q, nome, email, inscricao, situacao, ordem, page, size), ct)).RequireAuthorization();
        app.MapSstStructureApi();
        app.MapSstThirdPartyPortalApi();
        app.MapSstPreventionApi();
        app.MapSstErgonomicsApi();
        app.MapSstQuestionnairesApi();
        app.MapSstCipaApi();
        app.MapSstWorkPermitApi();
        app.MapSstComplaintApi();
        app.MapSstInspectionApi();
        app.MapSstDeviationApi();
        app.MapSstRiskObservationApi();
        app.MapSstAccidentApi();
        app.MapSstPpeApi();
        app.MapSstTrainingApi();
        app.MapSstPortalApi();
        app.MapSstAgendaApi();
        app.MapSstRelationshipsApi();
        app.MapSstProjectProductionApi();
        app.MapWorkshopReceivablesApi(sst: true);
        app.MapSstClinicalApi();
        app.MapSstEncountersApi();
        app.MapSstExamsApi();
        app.MapSstPcmsoApi();
        app.MapSstPcmsoSurveillanceApi();
        app.MapSstCertificatesApi();
        app.MapSstCompanyDashboardApi();
        app.MapSstFapApi();
        app.MapSstExposureApi();
        app.MapSstInssApi();
        app.MapSstWorkSchedulesApi();
        app.MapSstArchiveApi();
        app.MapSstTechnicalReportsApi();
        app.MapSstEsocialProfilesApi();
        app.MapSstEsocialEventsApi();
        app.MapSstSmtpApi();
    }
    if (product.Slug == "energia-solar")
    {
        app.MapSolarSalesApi();
        app.MapSolarEngineeringApi();
        app.MapSolarProjectsApi();
        app.MapSolarInstallationApi();
        app.MapSolarTechnicalDocumentsApi();
        app.MapSolarCommercialApi();
        app.MapSolarConnectionsApi();
    }
    if (product.Slug == "locacao")
    {
        app.MapRentalAvailabilityApi();
        app.MapRentalManagementReportsApi();
        app.MapRentalReportScheduleApi();
        var closure = app.MapGroup("/api/v1" + RentalAccountClosure.Path).RequireAuthorization();
        closure.MapGet("", async (RentalAccountClosure service, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            var status = await service.ReadAsync(ct);
            return new
            {
                status.Now,
                Pending = status.Pending is { } row ? new { row.Id, row.RequestedAt, row.EffectiveAt, row.Version } : null,
                History = status.History.Select(row => new { row.Id, row.RequestedAt, row.EffectiveAt, row.WithdrawnAt, row.CompletedAt })
            };
        });
        closure.MapPost("", async (RentalAccountClosure service, RentalClosureContext input, CancellationToken ct) =>
            Results.Ok(new { Id = await service.RequestAsync(input, ct) }));
        closure.MapPost("/desistir", async (RentalAccountClosure service, RentalClosureWithdrawal input, CancellationToken ct) =>
        {
            await service.WithdrawAsync(input, ct);
            return Results.NoContent();
        });
        var plan = app.MapGroup("/api/v1" + RentalPlanPortal.Path).RequireAuthorization();
        plan.MapGet("", (RentalPlanPortal service, string? q, string? situacao, int? p, CancellationToken ct) =>
            service.ListAsync(q, situacao, p ?? 1, ct));
        plan.MapGet("/{id:guid}", (RentalPlanPortal service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        var calendar = app.MapGroup("/api/v1" + RentalCalendar.Path).RequireAuthorization();
        calendar.MapGet("", (RentalCalendar service, CancellationToken ct) => service.ReadAsync(ct));
        calendar.MapPut("", async (RentalCalendar service, RentalCalendarChange change, CancellationToken ct) =>
        {
            await service.ChangeAsync(change, ct);
            return Results.NoContent();
        });
        calendar.MapPost("/sincronizar", async (RentalCalendar service, CancellationToken ct) => Results.Accepted(value: new
        {
            id = await service.RequestScanAsync(ct)
        }));
        var modules = app.MapGroup("/api/v1" + RentalModules.Path).RequireAuthorization();
        modules.MapGet("", (RentalModules service, CancellationToken ct) => service.ListAsync(ct));
        modules.MapPut("/{key}", (RentalModules service, string key, RentalModuleChange change, CancellationToken ct) => service.SetAsync(key, change, ct));
        app.MapRentalAssetsApi();
        app.MapRentalAssetCategoryApi();
        app.MapRentalLocationApi();
        app.MapRentalFinancialCategoryApi();
        app.MapDirectoryCsvImportApi("locacao");
        var lateCharges = app.MapGroup("/api/v1" + RentalLateCharges.Path).RequireAuthorization();
        lateCharges.MapGet("", (RentalLateCharges service, CancellationToken ct) => service.ReadAsync(ct));
        lateCharges.MapPut("", (RentalLateCharges service, RentalLateChargeInput input, CancellationToken ct) => service.SaveAsync(input, ct));
        app.MapRentalCommercialApi();
        app.MapRentalBookingsApi();
        app.MapRentalAmendmentsApi();
        app.MapRentalCatalogApi();
        app.MapRentalDeliveriesApi();
        app.MapRentalPurchasingApi();
        app.MapRentalRemindersApi();
        app.MapWorkshopReceivablesApi(rental: true);
        app.MapWorkshopPayablesApi(rental: true);
        app.MapWorkshopCashApi(rental: true);
        app.MapWorkshopSuppliersApi();
    }
    if (product.Slug == "seguranca")
    {
        app.MapSecurityApi();
        app.MapSecurityFleetApi();
        app.MapSecurityPmocApi();
        app.MapDirectoryCsvImportApi("seguranca");
        app.MapSecurityQuoteApi();
        app.MapSecurityContractApi();
        app.MapSecurityReportDeliveryApi();
        app.MapWorkshopReceivablesApi(security: true);
    }
    if (product.Slug == "dedetizacao")
    {
        app.MapPestMonitoringApi();
        app.MapPestInventoryApi();
        app.MapPestVisitsApi();
        app.MapPestRoutingApi();
        app.MapPestCommercialApi();
        app.MapPestIntakeApi();
        app.MapPestWhatsAppApi();
        app.MapPestEquipmentApi();
        app.MapPestDocumentsApi();
        app.MapPestIssuerApi();
        app.MapPestExpensesApi();
        app.MapPestCommissionApi();
        app.MapPestReportsApi();
        app.MapPestCashPositionsApi();
        app.MapPestRecurringContractsApi();
        app.MapWorkshopReceivablesApi(pest: true);
    }
    if (product.Slug == "climatizacao")
    {
        var pinnedScreens = app.MapGroup("/api/v1/menu/fixadas").RequireAuthorization();
        pinnedScreens.MapGet("", async (ClimateScreenPins pins, Access access, AppearanceService appearance,
            WorkService work, HttpContext http, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var groups = await Navigation.CurrentAsync(product, access, appearance, work, ct);
            return await pins.ReadAsync(Navigation.LinksByPath(Navigation.WithClimateShortcuts(groups, access.Unit)).Keys, ct);
        });
        pinnedScreens.MapPut("", async (ClimateScreenPins pins, ClimateScreenPinChange input, Access access, AppearanceService appearance,
            WorkService work, CancellationToken ct) =>
        {
            var groups = await Navigation.CurrentAsync(product, access, appearance, work, ct);
            await pins.SaveAsync(input, Navigation.LinksByPath(Navigation.WithClimateShortcuts(groups, access.Unit)).Keys, ct);
            return Results.NoContent();
        });
        app.MapGet("/api/v1/auditoria", (ClimateAuditDirectory directory, DateOnly? inicio, DateOnly? fim,
            string? tipo, string? resultado, Guid? cliente, int? p, int? tamanho, HttpContext http, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return directory.ReadAsync(new(inicio, fim, tipo, resultado, cliente, p, tamanho), export: false, ct);
        }).RequireAuthorization();
        app.MapClimateAssetsApi();
        app.MapClimateImportApi();
        app.MapClimatePlansApi();
        app.MapCompanySubscriptionApi(schedulesCancellation: false);
        app.MapClimateProcedureApi();
        app.MapClimateMaintenancePlanApi();
        app.MapClimateSitePmocApi();
        app.MapClimateSiteMaintenanceApi();
        app.MapClimateOrderBoardApi();
        app.MapClimateOrderIntakeApi();
        app.MapClimateCommercialApi();
        var paymentSettings = app.MapGroup("/api/v1" + ClimateQuotePayments.Path).RequireAuthorization();
        paymentSettings.MapGet("", (ClimateQuotePayments service, CancellationToken ct) => service.SettingsAsync(ct));
        paymentSettings.MapPut("", async (ClimateQuotePayments service, ClimatePaymentSettingsInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(input, ct);
            return Results.NoContent();
        });
        app.MapClimatePortalApi();
        app.MapClimateCustomerAccessApi();
        app.MapClimateMonitoringBillingApi();
        app.MapClimateOwnAccountApi();
        app.MapClimateHardwareApi();
        app.MapClimateFeedbackApi();
        app.MapClimateMonitoringApi();
        app.MapClimateSitradApi();
        var calculations = app.MapGroup("/api/v1/calculadoras").RequireAuthorization();
        calculations.MapPost("/capacidade", (ClimateCalculators service, ClimateCapacityInput input, CancellationToken ct) => service.CapacityAsync(input, ct));
        calculations.MapPost("/consumo", (ClimateCalculators service, ClimateConsumptionInput input) => service.Consumption(input));
        calculations.MapPost("/deslocamento", (ClimateCalculators service, ClimateTravelInput input, CancellationToken ct) => service.TravelAsync(input, ct));
        calculations.MapPost("/saturacao", (ClimateCalculators service, ClimateSaturationInput input) => service.Saturation(input));
        calculations.MapPost("/refrigeracao", (ClimateCalculators service, ClimateRefrigerationInput input) => service.Refrigeration(input));
        calculations.MapPost("/btu", (ClimateCalculators service, ClimateAirSizingInput input, CancellationToken ct) => service.EstimateAirAsync(input, ct));
        calculations.MapPost("/camara-fria", (ClimateCalculators service, ClimateColdRoomInput input) => service.EstimateColdRoom(input));
        calculations.MapGet("/unidades", (ClimateCalculatorSettings service, CancellationToken ct) => service.ReadAsync(ct));
        calculations.MapPut("/unidades", async (ClimateCalculatorSettings service, ClimateCalculatorPreference input, CancellationToken ct) =>
        {
            await service.SaveAsync(input, ct);
            return Results.NoContent();
        });
        app.MapFiscalApi();
        app.MapClimateAgendaApi();
        app.MapClimateServiceVisitApi();
        app.MapGet("/api/v1" + ClimateDeadlines.Path,
            (ClimateDeadlines service, string? q, string? tipo, string? situacao, int? dias, int? p, int? tamanho, CancellationToken ct) =>
                service.ReadAsync(new(q, tipo, situacao, dias ?? 30, p ?? 1, tamanho ?? 25), ct)).RequireAuthorization();
        app.MapGet("/api/v1" + ClimateToday.Path, (ClimateToday service, int? hoje, int? pendentes, CancellationToken ct) =>
            service.ReadAsync(hoje ?? 1, pendentes ?? 1, ct)).RequireAuthorization();
        app.MapClimateBillingApi();
        app.MapClimateCashAccountsApi();
        app.MapClimateFinancialCategoriesApi();
        app.MapClimateSuppliersApi();
        app.MapClimateCostCentersApi();
        app.MapClimateCompanyApi();
        app.MapClimatePeriodReportsApi();
        app.MapClimateManagementReportsApi();
        app.MapClimateTechniciansApi();
        app.MapClimateServiceCatalogApi();
        app.MapClimateAftercareApi();
        app.MapClimateInventoryApi();
        app.MapClimateCostApi();
        app.MapGet("/api/v1/relatorio-pmoc", (ClimateReport report, string? modo, DateOnly? inicio, DateOnly? fim, string? local,
            string? equipamento, string? status, int? page, CancellationToken ct) =>
            report.ReadAsync(ClimateReport.Filter(modo, inicio, fim, local, equipamento, status), page ?? 1, false, ct)).RequireAuthorization();
    }
    if (WorkshopEmployee.Supports(product.Slug)) app.MapWorkshopEmployeesApi(product.Slug == "extintores");
    if (product.Slug == "extintores")
    {
        app.MapExtinguisherAssetsApi();
        app.MapExtinguisherScheduleApi();
        app.MapExtinguisherAgendaDocumentsApi();
        app.MapExtinguisherBoardApi();
        app.MapGet("/api/v1/ordens/oficina/dados-do-cliente", (WorkService work, Guid cliente, CancellationToken ct) =>
            work.ExtinguisherOrderOptionsAsync(cliente, ct)).RequireAuthorization();
        app.MapExtinguisherReadyNoticeApi();
        app.MapOrderAttachmentsApi();
        app.MapExtinguisherRoutesApi();
        app.MapWorkshopCounterApi();
        app.MapWorkshopManagementReportsApi();
        app.MapWorkshopQuoteApi();
        app.MapWorkshopServiceCatalogApi();
        app.MapWorkshopInboundInvoiceApi();
        app.MapWorkshopCarrierApi();
        app.MapWorkshopAuxiliaryApi();
        app.MapWorkshopExpensesApi();
        app.MapWorkshopCommercialApi();
        app.MapWorkshopCertificateApi();
        app.MapFiscalApi();
        app.MapExtinguisherRechargeApi();
        app.MapCompanySubscriptionApi(schedulesCancellation: true);
        app.MapWorkshopInventoryApi();
        app.MapWorkshopCountingApi();
        app.MapWorkshopPurchasingApi();
        app.MapWorkshopPayablesApi();
        app.MapWorkshopReceivablesApi();
        app.MapWorkshopCashApi();
    }
}
app.MapRazorPages();
await app.RunAsync();

string Need(string key) => config[key] ?? throw new InvalidOperationException("Configuração ausente: " + key);
