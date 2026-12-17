using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web;

public sealed record NavigationLink(string Path, string Label, string? Icon = null);
public sealed record NavigationGroup(string Label, IReadOnlyList<NavigationLink> Links);

public static class Navigation
{
    public static async Task<IReadOnlyList<NavigationGroup>> CurrentAsync(Product product, Access access, AppearanceService appearance,
        WorkService work, CancellationToken ct)
    {
        var theme = await appearance.ReadAsync(ct);
        var unit = access.Unit;
        var stages = unit.Can(Permission.Operations) ? await work.CurrentStagesAsync(ct) : [];
        return For(product, unit, theme.FieldName, appearance.MayEdit, stages, access);
    }

    public static Dictionary<string, NavigationLink> LinksByPath(IEnumerable<NavigationGroup> groups) => groups.SelectMany(group => group.Links)
        .DistinctBy(link => link.Path, StringComparer.Ordinal).ToDictionary(link => link.Path, StringComparer.Ordinal);

    public static IReadOnlyList<NavigationGroup> WithClimateShortcuts(IReadOnlyList<NavigationGroup> groups, AllowedUnit unit)
    {
        var shortcuts = new List<NavigationLink>();
        if (ClimatePermissions.CanManageClients(unit))
            shortcuts.Add(new("/clientes/novo", "Cadastrar cliente"));
        if (unit.Can(Permission.Finance))
            shortcuts.Add(new("/custos/comissoes", "Comissões de serviço"));
        if (ClimatePermissions.CanManageFinance(unit))
        {
            shortcuts.AddRange([new("/recebimentos/novo", "Novo lançamento financeiro"),
                new("/recebimentos/recorrencias/nova", "Nova recorrência financeira")]);
            if (unit.Can(Permission.Operations))
                shortcuts.Add(new(ClimateMonitoringBilling.Path + "/novo", "Nova transferência de cobrança"));
        }
        if (ClimatePermissions.CanWithdrawStock(unit))
            shortcuts.Add(new("/estoque/baixar", "Dar baixa no estoque"));
        if (ClimatePermissions.CanManageStock(unit))
            shortcuts.Add(new("/estoque/novo", "Cadastrar peça no estoque"));
        return shortcuts.Count == 0 ? groups : [..groups, new("Atalhos de Climatização", shortcuts)];
    }

    public static async Task<IReadOnlyList<NavigationGroup>> WithOpticalPreferencesAsync(
        IReadOnlyList<NavigationGroup> groups, ExpansionDirectory directory, CancellationToken ct)
    {
        var hidden=await OpticalSetup.HiddenAsync(directory,ct);
        var links=await directory.HiddenStoreLinksAsync(ct);
        return groups.Where(group=>!hidden.Contains(group.Label))
            .Select(group=>group with {Links=group.Links.Where(link=>!links.Contains(link.Path)).ToArray()})
            .Where(group=>group.Links.Count>0).ToArray();
    }

    public static async Task<IReadOnlyList<NavigationGroup>> WithChargingMenuAsync(
        IReadOnlyList<NavigationGroup> groups, ExpansionDirectory directory, CancellationToken ct)
    {
        // Só podemos reordenar ou renomear destinos que o Core já autorizou.
        var choices=await ChargingOffice.MenuAsync(directory,ct);
        if(choices.Count==0)return groups;
        var sections=new List<(int Order, NavigationGroup Group)>();
        var shortcuts=new List<(int Order, NavigationLink Link)>();
        foreach(var group in groups)
        {
            var rule=choices.GetValueOrDefault("grupo/"+group.Label);
            if(rule is {Visible:false})continue;
            var links=new List<(int Order,NavigationLink Link)>();
            foreach(var link in group.Links)
            {
                var item=link.Path.StartsWith("/gestao/",StringComparison.Ordinal)?choices.GetValueOrDefault(link.Path[8..]):null;
                if(item is {Visible:false})continue;
                var entry=(item?.Order??int.MaxValue,link with {Label=item?.Name??link.Label});
                if(item?.Kind=="Atalho")shortcuts.Add(entry);
                else links.Add(entry);
            }
            if(links.Count>0)sections.Add((group==groups[0]?-2:rule?.Order??int.MaxValue,
                new NavigationGroup(rule?.Name??group.Label,links.OrderBy(x=>x.Order).Select(x=>x.Link).ToArray())));
        }
        if(shortcuts.Count>0)sections.Add((-1,new NavigationGroup("Atalhos da rede",shortcuts.OrderBy(x=>x.Order).Select(x=>x.Link).ToArray())));
        return sections.OrderBy(s=>s.Order).Select(s=>s.Group).ToArray();
    }

    public static async Task<IReadOnlyList<NavigationGroup>> WithLawPreferencesAsync(
        IReadOnlyList<NavigationGroup> groups, ExpansionDirectory directory, CancellationToken ct)
    {
        var hidden=await PracticeDesk.HiddenAsync(directory,ct);
        if(hidden.Count==0)return groups;
        return groups.Select(group=>new NavigationGroup(group.Label,group.Links.Where(link=>
            !link.Path.StartsWith("/gestao/",StringComparison.Ordinal) || !hidden.Contains(link.Path[8..])).ToArray()))
            .Where(g=>g.Links.Count>0).ToArray();
    }

    public static IReadOnlyList<NavigationGroup> For(Product product, AllowedUnit unit, string fieldName, bool manageCompany, IReadOnlyList<Stage> workflow, Access access)
    {
        if (ExpansionProducts.Includes(product.Slug) && ExpansionCatalog.For(product.Slug) is { } expanded)
        {
            var home = new List<NavigationLink> { new("/gestao", "Visão geral") };
            if (product.Slug == "editais") home.Add(new("/consulta", "Pesquisar editais"));
            if (product.Slug=="advocacia" && LegalResearch.CanRead(unit))
            {
                home.Add(new("/pesquisas/terceiros","Pesquisar terceiros"));
                if(unit.Administrator)home.Add(new("/pesquisas/veiculos","Veículos por CPF/CNPJ"));
                if(unit.Administrator)home.Add(new("/escritorio/duvidas","Dúvidas jurídicas"));
            }
            if (unit.Can(Permission.Support)) home.Add(new("/chamados", "Suporte técnico"));
            if (unit.Administrator) home.Add(new("/permissoes", "Permissões de equipe"));
            if (manageCompany) home.Add(new("/administracao", "Empresa e filiais"));
            return [new("Área de trabalho", home), .. expanded.Groups.Select(group =>
                new NavigationGroup(group.Label, group.Keys.Select(expanded.Resource).OfType<ExpansionResource>()
                    .Where(resource => !resource.PublicReference && (resource.Key != SenderDomain.Key || manageCompany)
                        && ExpansionDirectory.MayRead(resource, product.Slug, unit))
                    .Select(resource => new NavigationLink("/gestao/" + resource.Key, resource.Label)).ToArray()))
                .Where(group => group.Links.Count > 0)];
        }
        var climate = product.Slug == "climatizacao";
        var mayViewOrders = !climate || ClimatePermissions.CanOrder(unit, ClimatePermissions.OrdersRead);
        var mayUseField = !climate || ClimatePermissions.CanOrder(unit, ClimatePermissions.OrdersEdit);
        var operation = new List<NavigationLink> { new("/", "Visão geral") };
        if (unit.Can(Permission.Operations))
        {
            if (climate && mayViewOrders)
                operation.AddRange([new(ClimateOrderBoard.Path, ClimateOrderBoard.Title), new(ClimateToday.Path, ClimateToday.Title)]);
            if (mayViewOrders) operation.AddRange([new("/ordens", product.Slug == "agua-e-gas" ? WaterOrderAgenda.Title : product.CaseName), new("/fluxo", "Fluxo guiado")]);
            if (mayUseField) operation.Add(new("/campo", fieldName));
            var catalog = CatalogDefinition.For(product);
            if (product.Slug is not ("climatizacao" or "sst" or "energia-solar") && (!catalog.Stock || unit.Can(Permission.Finance))) operation.Add(new("/cadastros", catalog.Title));
            if (product.Slug == "energia-solar") operation.Add(new("/ferramentas", "Estimativa de geração"));
            if (product.Slug == "agua-e-gas")
            {
                operation.Add(new("/estoque", "Movimentos de estoque"));
                operation.Add(new("/separacao", WaterDeliveryRouting.SeparationTitle));
                operation.Add(new(OrderAttachments.Path, "Anexos"));
                operation.Add(new("/rotas", WaterDeliveryRouting.Title));
                operation.Add(new("/vasilhames", "Vasilhames e cascos"));
                if (unit.Administrator) operation.Add(new("/vasilhames/tipos", "Tipos de vasilhame"));
                if (unit.Can(Permission.Finance))
                {
                    operation.Add(new("/balcao", WaterCounterSales.Title));
                    operation.Add(new("/simulador", WaterRouteCosts.Title));
                    if (WaterPublicOrders.CanManage(unit)) operation.Add(new("/link-pedido", WaterPublicOrders.Title));
                    operation.Add(new("/precos", WaterPricing.Title));
                    operation.Add(new("/compras", "Compras e fornecedores"));
                    operation.Add(new("/compras/fornecedores", "Fornecedores"));
                    if (unit.Administrator)
                        operation.AddRange([new("/comodato", "Comodato de vasilhames"), new("/contratos", WaterSupplyContracts.Title),
                            new("/fiscal", FiscalDocuments.Title)]);
                }
                operation.Add(new("/ferramentas", "Roteirização de entregas"));
            }
            if (product.Slug == "extintores")
            {
                operation.Add(new(ExtinguisherBoard.Path, "Quadro de ordens"));
                operation.Add(new(OrderAttachments.Path, "Anexos"));
                operation.Add(new("/agenda", "Agenda de coletas e serviços"));
                operation.Add(new("/rota-coleta", ExtinguisherRouting.Title));
                operation.Add(new("/estoque", "Controle de estoque"));
                operation.Add(new("/inventario", "Movimentos e inventário"));
                operation.Add(new("/fornecedores", "Fornecedores"));
                operation.Add(new("/compras", "Compras de materiais"));
                operation.Add(new("/selos", "Rastreabilidade de selos"));
                if (WorkshopCertificateLinks.CanManage(unit)) operation.Add(new(WorkshopCertificateLinks.Path, WorkshopCertificateLinks.Title));
                if (unit.Administrator) operation.Add(new("/recargas-programadas", "Recargas programadas"));
            }
        }
        if (Access.CanAccessClients(unit, product.Slug))
            operation.AddRange([new("/clientes", product.Slug == "sst" ? "Empregadores" : "Clientes"), new("/contatos", "Contatos da filial"), new("/enderecos", "Endereços da filial")]);
        if (unit.Can(Permission.Reports)) operation.Add(new("/relatorios", "Relatórios"));
        if (product.Slug == "agua-e-gas")
        {
            if (WaterStockCosts.CanRead(unit)) operation.Add(new(WaterStockCosts.Path, WaterStockCosts.Title));
            if (WaterSalesResults.CanRead(unit)) operation.Add(new(WaterSalesResults.Path, WaterSalesResults.Title));
        }
        if (climate && ClimateServiceCatalog.CanRead(unit))
            operation.Add(new(ClimateServiceCatalog.Path, ClimateServiceCatalog.Title));
        if (product.Slug == "climatizacao" && ClimatePeriodReports.CanRead(unit))
            operation.Add(new(ClimatePeriodReports.Path, ClimatePeriodReports.Title));
        if (product.Slug == "extintores" && WorkshopManagementReports.CanRead(unit))
            operation.AddRange([new(WorkshopManagementReports.AbcPath, WorkshopManagementReports.AbcTitle),
                new(WorkshopManagementReports.DrePath, WorkshopManagementReports.DreTitle)]);
        if (product.Slug == "dedetizacao" && unit.Can(Permission.Reports))
            operation.Add(new("/relatorios/atendimento", PestReportOutput.Title));
        if (product.Slug == "dedetizacao" && PestReports.CanReadClients(unit))
            operation.Add(new(PestReports.ClientPath, PestReports.ClientTitle));
        if (product.Slug == "dedetizacao" && PestReports.CanReadOrigins(unit))
            operation.Add(new(PestReports.OriginPath, PestReports.OriginTitle));
        if (product.Slug == "dedetizacao" && PestIntake.CanManage(unit))
            operation.Add(new(PestIntake.Path, PestIntake.Title));
        if (product.Slug == "dedetizacao" && PestReports.CanReadProductCosts(unit))
            operation.Add(new(PestReports.ProductCostPath, PestReports.ProductCostTitle));
        if (product.Slug == "climatizacao" && unit.Can(Permission.Reports)) operation.Add(new("/relatorio-pmoc", "Conformidade do PMOC e carteira"));
        if (product.Slug == "climatizacao" && ClimateFeedback.CanRead(unit)) operation.Add(new(ClimateFeedback.Path, ClimateFeedback.Title));
        if (product.Slug == "climatizacao" && ClimateOwnAccounts.CanManage(unit)) operation.Add(new(ClimateOwnAccounts.Path, ClimateOwnAccounts.Title));
        if (product.Slug == "climatizacao" && unit.Can(Permission.Finance))
        {
            operation.AddRange([new("/recebimentos", "Lançamentos de Climatização"), new(ClimateCashAccounts.Path, ClimateCashAccounts.Title),
                new(ClimateFinancialCategories.Path, ClimateFinancialCategories.Title), new(ClimateSuppliers.Path, ClimateSuppliers.Title),
                new(ClimateCostCenters.Path, ClimateCostCenters.Title), new("/custos", "Custos, deslocamento e comissões")]);
            if (unit.Administrator && unit.Can(Permission.Operations))
                operation.Add(new(ClimateBilling.ClosingPath, ClimateBilling.ClosingCategory));
            if (ClimateMonitoringBilling.CanRead(unit)) operation.Add(new(ClimateMonitoringBilling.Path, ClimateMonitoringBilling.Title));
        }
        if (product.Slug == "extintores" && unit.Can(Permission.Finance))
            operation.AddRange([new("/balcao", WorkshopCounter.Title), new("/contas-a-pagar", "Contas a pagar"), new("/contas-a-receber", "Contas a receber"),
                new("/caixa", "Fluxo de caixa"), new("/fechamentos", "Fechamento mensal"), new(WorkshopExpenses.Path, WorkshopExpenses.Title)]);
        if (product.Slug == "extintores" && FiscalDocuments.CanManage(unit))
            operation.AddRange([new("/fiscal", FiscalDocuments.Title), new(FiscalDocuments.WorkshopNfePath, FiscalDocuments.WorkshopNfeTitle),
                new(FiscalDocuments.WorkshopNfsePath, FiscalDocuments.WorkshopNfseTitle), new(WorkshopInboundInvoices.Path, WorkshopInboundInvoices.Title)]);
        if (product.Slug == "agua-e-gas" && unit.Can(Permission.Finance))
            operation.AddRange([new("/contas-a-receber", "Recebíveis e venda a prazo"), new("/contas-a-pagar", "Contas a pagar"),
                new("/caixa", "Caixa, despesas e pagamentos"), new("/fechamentos", "Fechamento mensal")]);
        if (product.Slug == "dedetizacao" && unit.Can(Permission.Operations))
            operation.Add(new(PestRecurringContracts.Path, PestRecurringContracts.Title));
        if (product.Slug == "dedetizacao" && PestCashPositions.CanManage(unit))
            operation.Add(new(PestCashPositions.Path, PestCashPositions.Title));
        if (product.Slug == "dedetizacao" && PestReports.CanReadFinanceDashboard(unit))
            operation.AddRange([new(PestReports.FinanceDashboardPath, PestReports.FinanceDashboardTitle),
                new(PestReports.FinanceAnalysisPath, PestReports.FinanceAnalysisTitle)]);
        if (product.Slug == "dedetizacao" && unit.Can(Permission.Finance))
            operation.AddRange([new("/contas-a-receber", "Contas a receber"), new("/inadimplencia", "Inadimplência"),
                new("/financeiro", "Contas a pagar, comissões e reembolsos"),
                new(PestExpenseCatalog.Path(PestExpenseCatalog.Suppliers), "Fornecedores"),
                new(PestExpenseCatalog.Path(PestExpenseCatalog.Categories), "Categorias de despesas"),
                new(PestCommissionClosings.Path, PestCommissionClosings.Title)]);
        if (product.Slug == "extintores" && unit.Can(Permission.Reports))
            operation.AddRange([new("/validade", "Painel de validades"), new(ExtinguisherAssistanceReport.Path, ExtinguisherAssistanceReport.Title),
                new(ExtinguisherCustomerAssets.Path, ExtinguisherCustomerAssets.Title)]);
        if (product.Slug == "extintores" && WorkshopQueries.CanUse(unit)) operation.Add(new("/consulta", "Consulta assistida"));
        if (product.Slug == "extintores" && WorkshopQuotes.CanRead(unit)) operation.Add(new("/orcamentos", WorkshopQuotes.Title));
        if (product.Slug == "extintores" && unit.Can(Permission.Operations)) operation.Add(new(WorkshopCarriers.Path, WorkshopCarriers.Title));
        if (product.Slug == "extintores" && WorkshopServiceCatalog.CanRead(unit))
            operation.Add(new(WorkshopServiceCatalog.Path, WorkshopServiceCatalog.Title));
        if (unit.Administrator)
        {
            if (WorkshopCommercialSettings.CanManage(unit, product.Slug))
                operation.Add(new(WorkshopCommercialSettings.Path, WorkshopCommercialSettings.Title));
            if (product.Slug == "sst") operation.Add(new("/config-esocial", SstEsocialProfiles.Title));
            if (product.Slug == "sst" && SstSmtpSettings.CanManage(unit)) operation.Add(new(SstSmtpSettings.Path, SstSmtpSettings.Title));
            if (product.Slug == "seguranca" && SecurityReportDeliveries.CanSend(unit))
                operation.Add(new(SecurityReportDeliveries.SettingsPath, "Envio automático de relatório"));
            if (product.Slug == "seguranca" && manageCompany && unit.Can(Permission.Operations))
                operation.AddRange([new(SecurityVisitTiming.Path, "Tempos da visita"),
                    new(WorkService.SecurityEquipmentSettingsPath, "Equipamentos nas ordens"),
                    new(SecurityAssetFields.Path, SecurityAssetFields.Title), new(WorkService.SecurityPhotoLocationPath, WorkService.SecurityPhotoLocationTitle),
                    new(SecurityPmoc.SettingsPath, SecurityPmoc.Title)]);
            operation.AddRange([new("/administracao", "Administração"), new("/filiais", "Matriz e filiais")]);
            if (!climate || ClimatePermissions.CanReadAudit(unit)) operation.Add(new("/auditoria", "Auditoria"));
            operation.Add(new("/integracoes", "Integrações da empresa"));
            if (WorkshopEmployee.Supports(product.Slug))
                operation.Add(new(WorkshopEmployees.Path, WorkshopEmployees.Title));
            if (product.Slug == "extintores")
            {
                operation.Add(new(WorkshopEmployees.SellerPath, "Vendedores"));
                if (WorkshopAuxiliaries.CanOpen(unit)) operation.Add(new(WorkshopAuxiliaries.Path, WorkshopAuxiliaries.Title));
            }
            if (!climate) operation.AddRange([new("/equipe", "Equipe e convites"), new("/perfis", "Perfis de acesso"), new("/permissoes", "Permissões")]);
            if (product.Slug == "sst" && unit.Can(Permission.Clinical)) operation.Add(new("/permissoes-clinicas", "Autorizações clínicas"));
            if (unit.Can(Permission.Operations) && (!climate || mayUseField || ClimatePermissions.CanApprovePmoc(unit)))
                operation.Add(new("/aprovacoes", "Aprovações pendentes"));
            if (unit.Can(Permission.Reports)) operation.AddRange([new("/indicadores", "Indicadores da empresa"), new("/exportacoes", "Exportações")]);
        }
        if (climate && !unit.Administrator && ClimatePermissions.CanReadAudit(unit))
            operation.Add(new("/auditoria", "Auditoria"));
        if (climate && ClimatePermissions.CanTeam(unit, ClimatePermissions.TeamRead))
            operation.AddRange([new(ClimateTechnicians.Path, ClimateTechnicians.Title), new("/equipe", "Equipe e convites"), new("/perfis", "Perfis de acesso"), new("/permissoes", "Permissões")]);
        if (access.CanReadSettings(product.Slug))
            operation.AddRange([new("/configuracao", "Configuração de etapas"), new("/configuracao/versoes", "Versões publicadas")]);
        if (access.CanReadSettings(product.Slug, companyOnly: true)) operation.AddRange([new("/configuracao/aparencia", "Configuração do segmento"),
            new("/configuracao/modelos", "Modelos de documentos"), new("/configuracao/aprovacoes", "Regras de aprovação"),
            new("/configuracao/etapas", "Etapas e transições"), new("/configuracao/campos", "Campos obrigatórios"),
            new("/configuracao/emissao", "Documentos por etapa")]);
        if (climate && access.CanReadSettings(product.Slug, companyOnly: true))
            operation.AddRange([new(ClimateCompanyIdentity.Path, ClimateCompanyIdentity.Title), new(ClimateAlarmOrderSettings.Path, "OS automática"),
                new(ClimateQuotePresentation.Path, ClimateQuotePresentation.Title), new(ClimateReportLayout.Path, ClimateReportLayout.Title)]);
        if (unit.Can(Permission.Support)) operation.Add(new("/chamados", "Suporte Técnico", "◉"));
        if (product.Slug == "locacao")
        {
            operation.Add(new("/ajustes", "Ajustes"));
            if (access.CanManageCompany) operation.Add(new(RentalModules.Path, RentalModules.Title));
            if (RentalPlanPortal.CanRead(unit)) operation.Add(new(RentalPlanPortal.Path, RentalPlanPortal.Title));
            if (RentalAccountClosure.MayManage(access)) operation.Add(new(RentalAccountClosure.Path, RentalAccountClosure.Title));
            if (RentalCalendar.CanManage(unit)) operation.Add(new(RentalCalendar.Path, RentalCalendar.Title));
        }
        if (WorkshopCompanyAccount.Supports(product.Slug)) operation.Add(new(WorkshopCompanyAccount.Path, WorkshopCompanyAccount.Title));
        operation.AddRange([new("/conta/perfil", "Meu perfil"), new("/conta/seguranca", "Segurança da conta"), new("/notificacoes", "Notificações")]);
        operation.Add(new("/mapa", "Mapa de telas"));
        var groups = new List<NavigationGroup> { new("Operação", operation) };
        if (product.Slug == "locacao" && unit.Can(Permission.Operations))
        {
            var equipment = new List<NavigationLink> { new("/disponibilidade", RentalAvailability.Title), new("/manutencao", RentalMaintenanceService.Title) };
            var reservations = new List<NavigationLink> { new(RentalOperationsDirectory.Path, RentalOperationsDirectory.Title),
                new("/reservas", RentalBookings.Title), new("/prorrogacoes", RentalAmendments.Title) };
            if (unit.Can(Permission.Finance))
            {
                equipment.Add(new("/tabela-precos", RentalPricing.Title));
                reservations.Insert(0, new("/orcamentos", RentalQuotes.Title));
                if (unit.Administrator)
                    reservations.AddRange([new(RentalPublicCatalog.Path, RentalPublicCatalog.Title), new(RentalPublicCatalog.SitePath, "Meu site")]);
            }
            groups.Add(new("Orçamentos e reservas", reservations));
            groups.Add(new("Acervo e disponibilidade", equipment));
            groups.Add(new("Entregas e retiradas", [new("/entregas", RentalDeliveries.Title), new(RentalDeliveries.HandoffPath, RentalDeliveries.HandoffTitle),
                new(RentalDeliveries.ReturnPath, RentalDeliveries.ReturnTitle)]));
        }
        if (product.Slug == "sst" && unit.Can(Permission.Operations))
        {
            groups.Add(new("Estrutura ocupacional", [new("/empregadores", "Estabelecimentos"), new("/setores", "Setores e funções"),
                new("/trabalhadores", "Trabalhadores"), new("/ghe", "Ambientes e grupos de exposição"), new("/ambientes-externos", "Ambientes externos"),
                new(SstStructure.TreePath, "Árvore ocupacional"), new(SstStructure.MapPath, "Mapa ocupacional"),
                new("/profissionais", "Profissionais e terceiros"), new("/terceiros", "Empresas e prestadores terceirizados")]));
            var planning = new List<NavigationLink> { new("/contratos", "Contratos e projetos de SST"),
                new("/agenda", "Agenda de SST"), new("/agenda/obrigacoes", "Obrigações e vencimentos") };
            if (unit.Administrator && unit.Can(Permission.Finance)) planning.Add(new("/contratos/negociacoes", "Negociações de SST"));
            if (SstProjectProduction.CanReadProduction(unit)) planning.Add(new("/contratos/producao", SstProjectProduction.Title));
            groups.Add(new("Planejamento", planning));
            if (SstProjectProduction.CanReadFinance(unit))
                groups.Add(new("Financeiro", [new("/contratos/fechamento", SstProjectProduction.Closing), new("/contas-a-receber", "Contas a receber")]));
            if (SstArchive.CanUse(unit)) groups.Add(new("Documentos", [new("/laudos", SstTechnicalReports.Title), new("/arquivo-digital", SstArchive.Title),
                new("/arquivo-digital/painel", SstArchive.DashboardTitle)]));
            var health = new List<NavigationLink> { new("/pcmso", "PCMSO e vencimentos"), new("/pcmso/protocolos", "Protocolos de exames"),
                new("/exames", "Exames, convocações e audiometria") };
            if (unit.Administrator && unit.Can(Permission.Reports)) health.Add(new(SstPcmso.ConferencePath, "Conferência de exames periódicos"));
            if (unit.Can(Permission.Clinical))
            {
                health.Add(new("/clinica", "Atendimento clínico e prontuário"));
                health.Add(new("/atestados", "Atestados e absenteísmo"));
                var esocial = new List<NavigationLink>
                {
                    new(SstEsocialEvents.DashboardPath, SstEsocialEvents.DashboardTitle),
                    new("/eventos-esocial", SstEsocialEvents.Title),
                    new("/retornos", "Protocolos e retificações")
                };
                if (unit.Can(Permission.Reports)) esocial.Add(new(SstEsocialEvents.ExposureSignalsPath, SstEsocialEvents.ExposureSignalsTitle));
                groups.Add(new("eSocial", esocial));
            }
            groups.Add(new("Saúde ocupacional", health));
            var reserved = new List<NavigationLink>();
            if (unit.Can(Permission.Clinical)) reserved.Add(new(SstComplaints.Path, SstComplaints.Title));
            if (unit.Administrator) reserved.Add(new(SstComplaints.Path + "/configuracao", "Configuração do canal de denúncias"));
            if (reserved.Count > 0) groups.Add(new("Canal reservado", reserved));
            var prevention = new List<NavigationLink> { new("/inventario-riscos", "Matriz e inventário de riscos"), new(SstPrevention.RiskMatricesPath, "Matrizes de risco"), new("/acoes", "Planos de ação"), new("/ergonomia", SstErgonomics.Title),
                new("/cipa", SstCipa.Title),
                new(SstWorkPermits.Path, SstWorkPermits.Title),
                new(SstWorkPermits.CatalogPath, "Atividades críticas"),
                new("/inspecoes", "Inspeções e desvios"), new("/checklists", "Checklists de inspeção"),
                new(SstRiskObservations.Path, SstRiskObservations.Title),
                new("/acidentes", "Acidentes e investigação"), new("/epis", "Controle de EPIs"), new("/epis/estoque", "Estoque de EPIs"),
                new("/epis/kits", "Kits de EPIs"), new("/pgr", "Programa de Gerenciamento de Riscos") };
            if (SstQuestionnaires.CanUse(unit))
            {
                prevention.Insert(3, new(SstQuestionnaires.Path, SstQuestionnaires.Title));
                prevention.Insert(4, new(SstQuestionnaires.ClimatePath, SstQuestionnaires.ClimateTitle));
                prevention.Insert(5, new(SstQuestionnaires.ReviewPath, SstQuestionnaires.ReviewTitle));
            }
            if (unit.Administrator && unit.Can(Permission.Finance)) prevention.Add(new("/epis/compras", "Compras de EPIs"));
            groups.Add(new("Prevenção", prevention));
            var training = new List<NavigationLink> { new("/treinamentos", "Turmas de treinamento"), new("/treinamentos/calendario", "Calendário de treinamentos"),
                new("/treinamentos/pessoas", "Participantes de treinamentos"), new("/treinamentos/solicitacoes", "Solicitações de treinamento"),
                new("/treinamentos/catalogo", "Catálogo de treinamentos") };
            if (unit.Administrator) training.Add(new(SstPortal.Path, "Portal de cursos"));
            groups.Add(new("Treinamentos", training));
            if (unit.Can(Permission.Reports)) groups.Add(new("Indicadores de prevenção", [
                new(SstCompanyDashboard.Path, SstCompanyDashboard.Title), new("/inspecoes/painel", "Painel de inspeções"),
                new(SstDeviationConfiguration.Path, SstDeviationConfiguration.Title),
                new(SstRiskObservations.Path + "/painel", SstRiskObservations.DashboardTitle),
                new("/acidentes/painel", "Painel de acidentes"), new("/epis/painel", "Painel de EPIs"),
                new("/epis/fichas", "Fichas de entrega de EPI"), new("/epis/assinaturas", "Fichas assinadas de EPIs"), new("/treinamentos/painel", "Painel de treinamentos")]));
            var socialSecurity = new List<NavigationLink>();
            if (SstInssBenefits.CanUse(unit)) socialSecurity.Add(new(SstInssBenefits.Path, SstInssBenefits.Title));
            if (SstFapRecords.CanRead(unit)) socialSecurity.Add(new(SstFapRecords.Path, "FAP por estabelecimento"));
            if (socialSecurity.Count > 0) groups.Add(new("Registros previdenciários", socialSecurity));
            if (SstDeviationConfiguration.MayManage(unit)) groups.Add(new("Configuração de desvios",
                [new(SstDeviationConfiguration.CategoriesPath, "Categorias de desvios"), new(SstDeviationConfiguration.GoalsPath, "Metas de auditoria")]));
        }
        if (product.Slug == "climatizacao" && unit.Can(Permission.Operations))
        {
            if (ClimatePermissions.CanReadAssets(unit))
            {
                var import = ClimatePermissions.CanManageAssets(unit) ? new NavigationLink(ClimateAssetImports.Path, ClimateAssetImports.Title)
                    : new(ClimateAssetImports.Path + "/historico", "Histórico de importações");
                groups.Add(new("Ativos e locais", [import, new("/locais", "Locais atendidos"), new("/ambientes", "Ambientes climatizados"),
                    new("/equipamentos", "Equipamentos de climatização"), new("/equipamentos/etiquetas", "Etiquetas QR de equipamentos"),
                    new("/modelos-equipamentos", "Modelos, fabricantes e tipos"), new("/fabricantes", "Fabricantes"),
                    new("/tipos-equipamentos", "Tipos de equipamento")]));
            }
            var maintenance = new List<NavigationLink> { new(ClimateDeadlines.Path, ClimateDeadlines.Title), new(ClimateMaintenancePlans.Path, ClimateMaintenancePlans.Title), new("/rotinas", "Rotinas de manutenção"),
                new("/procedimentos", "Serviços, procedimentos e checklists"),
                new("/visitas", "Manutenções realizadas"), new("/historico", "Histórico de manutenção"), new("/garantias", "Garantias de serviço") };
            if (ClimatePermissions.CanReadStock(unit)) maintenance.Add(new("/estoque", "Estoque de peças de climatização"));
            if (ClimatePermissions.CanReadAgenda(unit)) maintenance.InsertRange(0, [new("/agenda", "Agenda técnica"), new(ClimateServiceVisits.Path, "Visitas conjuntas")]);
            if (unit.Administrator) maintenance.Insert(0, new("/contratos", "Contratos de manutenção"));
            if (ClimateQrRequests.CanManage(unit)) maintenance.Add(new(ClimateQrRequests.Path, ClimateQrRequests.Title));
            if (ClimateSitePmocs.CanRead(unit))
            {
                maintenance.Add(new(ClimateSitePmocs.Path, ClimateSitePmocs.Title));
                maintenance.Add(new(ClimateSiteMaintenance.PortfolioPath, "Planos de manutenção (PDF)"));
            }
            groups.Add(new("Planejamento de manutenção", maintenance));
            var commercial = new List<NavigationLink> { new("/oportunidades", ClimateCommercial.OpportunityTitle) };
            if (ClimatePermissions.CanReadQuotes(unit)) commercial.Add(new("/orcamentos", ClimateCommercial.QuoteTitle));
            if (ClimateQuotePayments.CanManage(unit)) commercial.Add(new(ClimateQuotePayments.Path, ClimateQuotePayments.Title));
            if (ClimatePortal.CanManage(unit)) commercial.Add(new(ClimatePortal.Path, ClimatePortal.Title));
            groups.Add(new("Comercial", commercial));
            if (ClimatePermissions.CanFiscal(unit, ClimatePermissions.FiscalRead))
                groups.Add(new("Fiscal", [new(FiscalDocuments.ClimateInvoicesPath, FiscalDocuments.ClimateInvoicesTitle),
                    new("/fiscal", FiscalDocuments.ClimateTitle)]));
            var monitoring = new List<NavigationLink>();
            if (ClimatePermissions.CanMonitor(unit, ClimatePermissions.ModulesRead)) monitoring.Add(new("/placas", "Placas"));
            if (ClimateHardwareOrders.CanRead(unit)) monitoring.Add(new(ClimateHardwareOrders.Shop, "Loja de placas"));
            if (ClimatePermissions.CanMonitor(unit, ClimatePermissions.DevicesRead))
                monitoring.AddRange([new("/sensores", "Sensores e conexões"), new("/monitoramento", "Monitoramento de temperatura")]);
            if (ClimateSitradConnections.CanRead(unit)) monitoring.Add(new(ClimateSitradConnections.Path, ClimateSitradConnections.Title));
            if (ClimatePermissions.CanMonitor(unit, ClimatePermissions.AlarmsRead)) monitoring.Add(new("/alarmes", "Alarmes e abertura automática de OS"));
            monitoring.Add(new("/calculadoras", "Calculadoras de climatização"));
            groups.Add(new("Monitoramento", monitoring));
        }
        if (product.Slug == "energia-solar" && unit.Can(Permission.Operations))
        {
            var commercial = new List<NavigationLink> { new("/oportunidades", "CRM e funil de vendas"), new("/unidades", "Unidades consumidoras") };
            commercial.Add(new("/marketing", SolarEngineering.CommercialTitle));
            if (SolarMetaConnections.CanManage(unit)) commercial.Add(new(SolarMetaConnections.Path, SolarMetaConnections.Title));
            if (unit.Administrator) commercial.Add(new(SolarEngineering.TrackingSettingsPath, SolarEngineering.TrackingTitle));
            if (SolarMetaConnections.CanReport(unit)) commercial.Add(new(SolarMetaConnections.ReportPath, SolarMetaConnections.ReportTitle));
            if (SolarMetaConnections.CanReadPublications(unit)) commercial.Add(new(SolarMetaConnections.PostsPath, SolarMetaConnections.PostsTitle));
            if (SolarMetaConnections.CanManageInbox(unit)) commercial.Add(new(SolarMetaConnections.InboxPath, SolarMetaConnections.InboxTitle));
            if (SolarSales.CanReadRadar(unit) && access.SolarModuleEnabled(SolarPlanModules.Radar))
                commercial.Add(new("/relatorios/comercial", SolarSales.RadarTitle));
            if (unit.Can(Permission.Finance))
            {
                commercial.Add(new("/consumo", "Consumo, tarifa e premissas"));
                commercial.Add(new("/propostas", "Propostas e versões"));
                if (unit.Administrator) commercial.Add(new(SolarEngineering.ProposalDefaultsPath, SolarEngineering.ProposalDefaultsTitle));
                commercial.Add(new("/aceite", "Aceite e conversão em projeto"));
            }
            groups.Add(new("Comercial", commercial));
            var engineering = new List<NavigationLink> { new("/catalogo", "Módulos, inversores e serviços"),
                new("/irradiancia", "Fontes de geração e irradiação"), new("/dimensionamento", "Dimensionamento fotovoltaico"),
                new("/projeto-tecnico", "Desenho e arranjo do sistema") };
            if (unit.Can(Permission.Finance) && access.SolarModuleEnabled(SolarPlanModules.Comparison))
                engineering.Add(new("/cenarios", "Comparação de cenários"));
            groups.Add(new("Engenharia e geração", engineering));
            var deployment = new List<NavigationLink> { new("/projetos", "Projetos fotovoltaicos"), new("/instalacao", "Agenda de instalação"),
                new("/documentos", "Documentação técnica do projeto"), new("/homologacao", "Homologação de conexão"),
                new(SolarEngineering.DeliveryPath, SolarEngineering.DeliveryTitle) };
            if (unit.Administrator) deployment.Add(new(SolarEngineering.HandoverTermSettingsPath, SolarEngineering.HandoverTermSettingsTitle));
            groups.Add(new("Implantação e homologação", deployment));
        }
        if (unit.Can(Permission.Operations) && mayUseField) groups.Add(new("Trabalho de campo", FieldScreens.Links));
        if (product.Slug == "seguranca" && unit.Can(Permission.Operations))
        {
            var security = new List<NavigationLink> { new("/unidades", "Unidades monitoradas"), new("/instalacoes", "Sistemas instalados"),
                new("/equipamentos", SecurityAssets.Title), new("/ocorrencias", "Ocorrências e chamados"),
                new("/pecas", "Estoque de peças e materiais"), new("/historico", "Histórico da unidade e dos ativos"),
                new("/agenda", "Agenda de instalações e manutenções"), new("/checklists", "Checklists por sistema"),
                new(SecurityServiceCatalog.Path, SecurityServiceCatalog.Title), new(SecurityFleet.Path, SecurityFleet.Title) };
            if (unit.Administrator) security.AddRange([new("/triagem", "Encaminhamento de ocorrências"), new("/integracao-central", "Entrada de eventos de monitoramento"),
                new("/preventivas", "Planos de manutenção")]);
            if (SecurityQuotes.CanManage(unit)) security.AddRange([new("/orcamentos", SecurityQuotes.Title), new("/contratos", SecurityContracts.Title)]);
            groups.Add(new("Monitoramento e atendimento", security));
        }
        if (product.Slug == "seguranca" && unit.Can(Permission.Reports))
        {
            operation.Add(new("/desempenho", "Atendimento por unidade e técnico"));
            operation.Add(new("/relatorios/ordens", "Relatório de ordens de serviço"));
        }
        if (product.Slug == "seguranca" && unit.Can(Permission.Finance)) operation.Add(new("/contas-a-receber", WorkshopReceivables.SecurityTitle));
        if (SolarPlanPortal.CanRead(unit, product.Slug))
            operation.Add(new(SolarPlanPortal.Path, SolarPlanPortal.TitleFor(product.Slug)));
        if (product.Slug == "seguranca" && SecuritySubscriptionPortal.CanRead(unit))
            operation.Add(new(SecuritySubscriptionPortal.Path, SecuritySubscriptionPortal.Title));
        if (product.Slug == "locacao" && unit.Can(Permission.Finance))
            groups.Add(new("Financeiro", [new("/financeiro", "Despesas, caixa e resultado"), new("/contas-a-receber", "Parcelas e recebimentos"),
                new("/contas-a-pagar", "Contas a pagar"), new(RentalCashAccounts.Path, "Contas de caixa"), new("/inadimplencia", "Inadimplência"),
                new("/fornecedores", "Fornecedores")]));
        if (product.Slug == "locacao" && RentalManagementReports.CanRead(unit))
            operation.Add(new(RentalManagementReports.Path, RentalManagementReports.Title));
        if (product.Slug == "locacao" && unit.Can(Permission.Operations) && unit.Can(Permission.Finance))
            groups.Add(new("Compras", [new("/compras", RentalPurchasing.Title)]));
        if (product.Slug == "locacao" && unit.Can(Permission.Operations))
            operation.Add(new("/lembretes", RentalReminders.Title));
        if (product.Slug == "dedetizacao" && unit.Can(Permission.Operations) && unit.Administrator)
        {
            operation.Add(new(PestIssuer.Path, PestIssuer.Title));
            var commercial = new List<NavigationLink> { new("/oportunidades", "Funil de oportunidades") };
            if (unit.Can(Permission.Finance)) commercial.Add(new("/orcamentos", "Orçamentos de serviço"));
            groups.Add(new("Comercial", commercial));
        }
        if (product.Slug == "dedetizacao" && unit.Can(Permission.Operations))
            groups.Add(new("Manejo de pragas", [new("/areas-pragas", "Áreas, pragas e pontos"), new("/mip", "Manejo Integrado de Pragas"),
                new("/produtos", "Produtos, lotes e depósitos"), new("/visitas", "Agenda e visitas"), new("/retornos", "Retornos e revisitas"),
                new("/rotas", "Roteiro de visitas"), new("/veiculos", "Veículos e equipes de campo"), new("/equipamentos", "Equipamentos e EPIs"),
                new("/laudos", "Laudos, contratos e documentos digitais")]));
        var stages = workflow.Where(stage => mayViewOrders && WorkService.CanViewStage(unit, stage))
            .Select(stage => new NavigationLink("/operacao/" + stage.Key, stage.Title)).ToArray();
        if (stages.Length > 0) groups.Add(new("Etapas da operação", stages));
        return product.Slug == "locacao" ? ForRentalModules(groups, access) : groups;
    }

    public static IReadOnlyList<NavigationGroup> ForRentalModules(IEnumerable<NavigationGroup> groups, Access access) => groups
        .Select(group => group with { Links = group.Links.Where(link => RentalModules.CanNavigate(access, link.Path)).ToArray() })
        .Where(group => group.Links.Count != 0).ToArray();
}
