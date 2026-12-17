using Tonni.Modules;

namespace Tonni.Application;

public static class ClimatePermissions
{
    public const string ClientsDefault = "clima-clientes-padrao";
    public const string ClientsReadOnly = "clima-clientes-consulta";
    public const string ClientsDenied = "clima-clientes-bloqueado";
    public const string QuotesDefault = "clima-orcamentos-padrao";
    public const string QuotesReadOnly = "clima-orcamentos-consulta";
    public const string QuotesDenied = "clima-orcamentos-bloqueado";
    public const string StockDefault = "clima-estoque-padrao";
    public const string StockReadOnly = "clima-estoque-consulta";
    public const string StockWithdrawal = "clima-estoque-baixa";
    public const string StockDenied = "clima-estoque-bloqueado";
    public const string IoTDefault = "clima-iot-padrao";
    public const string IoTCustom = "clima-iot-personalizado";
    internal const string OwnAccountInstallation = "clima-conta-propria-instalacao";
    public const string ModulesRead = "clima-iot-modulos-visualizar";
    public const string ModulesPair = "clima-iot-modulos-parear";
    public const string ModulesConfigure = "clima-iot-modulos-configurar";
    public const string DevicesRead = "clima-iot-dispositivos-visualizar";
    public const string DevicesConfigure = "clima-iot-dispositivos-configurar";
    public const string DevicesRetire = "clima-iot-dispositivos-descomissionar";
    public const string AlarmsRead = "clima-iot-alertas-visualizar";
    public const string AlarmsManage = "clima-iot-alertas-gerenciar";
    public const string FinanceDefault = "clima-financeiro-padrao";
    public const string FinanceReadOnly = "clima-financeiro-consulta";
    public const string TeamDefault = "clima-equipe-padrao";
    public const string TeamCustom = "clima-equipe-personalizada";
    public const string TeamRead = "clima-equipe-visualizar";
    public const string TeamManage = "clima-equipe-gerenciar";
    public const string TeamRoles = "clima-equipe-papeis";
    public const string AuditDefault = "clima-auditoria-padrao";
    public const string AuditRead = "clima-auditoria-consulta";
    public const string AuditDenied = "clima-auditoria-bloqueada";
    public const string SettingsDefault = "clima-configuracoes-padrao";
    public const string SettingsReadOnly = "clima-configuracoes-consulta";
    public const string SettingsDenied = "clima-configuracoes-bloqueadas";
    public const string SubscriptionDefault = "clima-assinatura-padrao";
    public const string SubscriptionReadOnly = "clima-assinatura-consulta";
    public const string SubscriptionDenied = "clima-assinatura-bloqueada";
    public const string FiscalDefault = "clima-fiscal-padrao";
    public const string FiscalCustom = "clima-fiscal-personalizado";
    public const string FiscalRead = "clima-fiscal-visualizar";
    public const string FiscalConfigure = "clima-fiscal-configurar";
    public const string FiscalIssue = "clima-fiscal-emitir";
    public const string AssetsDefault = "clima-ativos-padrao";
    public const string AssetsDenied = "clima-ativos-bloqueado";
    public const string AssetsReadOnly = "clima-ativos-consulta";
    public const string OrdersDefault = "clima-ordens-padrao";
    public const string OrdersCustom = "clima-ordens-personalizado";
    public const string OrdersRead = "clima-ordens-visualizar";
    public const string OrdersCreate = "clima-ordens-criar";
    public const string OrdersEdit = "clima-ordens-editar";
    public const string OrdersArchive = "clima-ordens-arquivar";
    public const string OrdersAssign = "clima-ordens-atribuir";
    public const string AgendaDefault = "clima-agenda-padrao";
    public const string AgendaManage = "clima-agenda-gerenciar";
    public const string AgendaReadOnly = "clima-agenda-consulta";
    public const string AgendaDenied = "clima-agenda-bloqueada";
    public const string PmocApprovalDefault = "clima-pmoc-aprovacao-padrao";
    public const string PmocApprovalAllowed = "clima-pmoc-aprovar";
    public const string PmocApprovalDenied = "clima-pmoc-aprovacao-bloqueada";

    public static IReadOnlyList<string> OrderActions { get; } = [OrdersRead, OrdersCreate, OrdersEdit, OrdersArchive, OrdersAssign];
    public static IReadOnlyList<string> OrderOptions { get; } = [OrdersDefault, OrdersCustom, .. OrderActions];
    public static IReadOnlyList<string> AssetModes { get; } = [AssetsDefault, AssetsReadOnly, AssetsDenied];
    public static IReadOnlyList<string> AgendaModes { get; } = [AgendaDefault, AgendaManage, AgendaReadOnly, AgendaDenied];
    public static IReadOnlyList<string> PmocApprovalModes { get; } = [PmocApprovalDefault, PmocApprovalAllowed, PmocApprovalDenied];
    public static IReadOnlyList<string> ClientModes { get; } = [ClientsDefault, ClientsReadOnly, ClientsDenied];
    public static IReadOnlyList<string> QuoteModes { get; } = [QuotesDefault, QuotesReadOnly, QuotesDenied];
    public static IReadOnlyList<string> StockModes { get; } = [StockDefault, StockReadOnly, StockWithdrawal, StockDenied];
    public static IReadOnlyList<string> IoTActions { get; } = [ModulesRead, ModulesPair, ModulesConfigure,
        DevicesRead, DevicesConfigure, DevicesRetire, AlarmsRead, AlarmsManage];
    public static IReadOnlyList<string> IoTOptions { get; } = [IoTDefault, IoTCustom, .. IoTActions];
    public static IReadOnlyList<string> TeamActions { get; } = [TeamRead, TeamManage, TeamRoles];
    public static IReadOnlyList<string> TeamOptions { get; } = [TeamDefault, TeamCustom, .. TeamActions];
    public static IReadOnlyList<string> AuditModes { get; } = [AuditDefault, AuditRead, AuditDenied];
    public static IReadOnlyList<string> SettingsModes { get; } = [SettingsDefault, SettingsReadOnly, SettingsDenied];
    public static IReadOnlyList<string> SubscriptionModes { get; } = [SubscriptionDefault, SubscriptionReadOnly, SubscriptionDenied];
    public static IReadOnlyList<string> FinanceModes { get; } = [FinanceDefault, FinanceReadOnly];
    public static IReadOnlyList<string> FiscalActions { get; } = [FiscalRead, FiscalConfigure, FiscalIssue];
    public static IReadOnlyList<string> FiscalOptions { get; } = [FiscalDefault, FiscalCustom, .. FiscalActions];
    public static IReadOnlyList<string> Options { get; } = [.. ClientModes, .. QuoteModes, .. StockModes, .. IoTOptions, .. FinanceModes, .. TeamOptions, .. SettingsModes, .. AuditModes, .. SubscriptionModes, .. FiscalOptions, .. AssetModes, .. OrderOptions, .. AgendaModes, .. PmocApprovalModes];

    public static bool CanReadClients(AllowedUnit unit) =>
        unit.Can(Permission.Clients) && !unit.Can(ClientsDenied);

    public static bool CanManageClients(AllowedUnit unit) =>
        CanReadClients(unit) && !unit.Can(ClientsReadOnly);

    public static bool CanReadQuotes(AllowedUnit unit) =>
        unit.Can(Permission.Operations) && unit.Can(Permission.Finance) && !unit.Can(QuotesDenied)
        && (unit.Administrator || unit.Can(QuotesReadOnly));

    public static bool CanManageQuotes(AllowedUnit unit) =>
        unit.Administrator && CanReadQuotes(unit) && !unit.Can(QuotesReadOnly);

    public static bool CanReadStock(AllowedUnit unit) =>
        unit.Can(Permission.Operations) && !unit.Can(StockDenied);

    public static bool CanConsumeStock(AllowedUnit unit) =>
        CanReadStock(unit) && !unit.Can(StockReadOnly);

    public static bool CanWithdrawStock(AllowedUnit unit) =>
        CanConsumeStock(unit) && (unit.Administrator || unit.Can(StockWithdrawal));

    public static bool CanManageStock(AllowedUnit unit) =>
        CanWithdrawStock(unit) && unit.Administrator && !unit.Can(StockWithdrawal);

    internal static void RequireStockConsumption(AllowedUnit unit)
    {
        if (!CanConsumeStock(unit)) throw new AccessDenied();
    }

    private static string IoTReadAction(string action) => action switch
    {
        ModulesPair or ModulesConfigure => ModulesRead,
        DevicesConfigure or DevicesRetire => DevicesRead,
        AlarmsManage => AlarmsRead,
        _ => action
    };

    public static bool CanMonitor(AllowedUnit unit, string action)
    {
        var read = IoTReadAction(action);
        if (!unit.Can(Permission.Operations)) return false;
        if (action != read && !unit.Administrator &&
            !(unit.Can(OwnAccountInstallation) && action is ModulesPair or ModulesConfigure or DevicesConfigure))
            return false;
        return !unit.Can(IoTCustom) || unit.Can(read) && unit.Can(action);
    }

    public static bool CanManageFinance(AllowedUnit unit) =>
        unit.Administrator && unit.Can(Permission.Finance) && !unit.Can(FinanceReadOnly);

    public static bool CanTeam(AllowedUnit unit, string action)
    {
        if (!unit.Active || unit.ThirdPartyId.HasValue) return false;
        if (!unit.Can(TeamCustom)) return unit.Administrator;
        return unit.Can(TeamRead) && (action == TeamRead || unit.Administrator && unit.Can(action));
    }

    public static bool CanReadAudit(AllowedUnit unit) => unit.Active && !unit.Can(AuditDenied)
        && (unit.Administrator || unit.Can(AuditRead));

    public static bool CanReadSettings(AllowedUnit unit) => unit.Active && !unit.Can(SettingsDenied)
        && (unit.Administrator || unit.Can(SettingsReadOnly));

    public static bool CanManageSettings(AllowedUnit unit) => CanReadSettings(unit) && unit.Administrator && !unit.Can(SettingsReadOnly);

    public static bool CanReadSubscription(AllowedUnit unit) =>
        unit is { IsHeadquarters: true, Active: true } && unit.Can(Permission.Finance) && !unit.Can(SubscriptionDenied)
        && (unit.Administrator || unit.Can(SubscriptionReadOnly));

    public static bool CanManageSubscription(AllowedUnit unit) =>
        CanReadSubscription(unit) && CanManageFinance(unit) && !unit.Can(SubscriptionReadOnly);

    public static bool CanFiscal(AllowedUnit unit, string action)
    {
        if (!unit.Can(Permission.Finance) || !unit.Can(Permission.Operations) || action != FiscalRead && !unit.Administrator) return false;
        return unit.Can(FiscalCustom) ? unit.Can(FiscalRead) && unit.Can(action) : unit.Administrator;
    }

    public static bool CanReadAssets(AllowedUnit unit) =>
        unit.Can(Permission.Operations) && !unit.Can(AssetsDenied);

    public static bool CanManageAssets(AllowedUnit unit) =>
        CanReadAssets(unit) && !unit.Can(AssetsReadOnly);

    public static void RequireAssets(AllowedUnit unit, bool manage = false)
    {
        if (!(manage ? CanManageAssets(unit) : CanReadAssets(unit))) throw new AccessDenied();
    }

    public static bool CanConfigureAlarmOrders(AllowedUnit unit) => CanMonitor(unit, AlarmsManage)
        && CanOrder(unit, OrdersCreate) && CanOrder(unit, OrdersAssign);

    public static bool CanOrder(AllowedUnit unit, string action)
    {
        if (!unit.Can(Permission.Operations) || ((action is OrdersArchive or OrdersAssign) && !unit.Administrator)) return false;
        return !unit.Can(OrdersCustom) || unit.Can(OrdersRead) && unit.Can(action);
    }

    public static void RequireOrder(AllowedUnit unit, string action)
    {
        if (!CanOrder(unit, action)) throw new AccessDenied();
    }

    public static bool CanReadAgenda(AllowedUnit unit) =>
        unit.Can(Permission.Operations) && !unit.Can(AgendaDenied)
        && (unit.Can(AgendaReadOnly) || unit.Can(AgendaManage) || CanOrder(unit, OrdersRead));

    public static bool CanManageAgenda(AllowedUnit unit) =>
        unit.Administrator && CanReadAgenda(unit) && !unit.Can(AgendaReadOnly);

    public static bool CanPlanAgenda(AllowedUnit unit) =>
        CanManageAgenda(unit) && (CanOrder(unit, OrdersEdit) || CanOrder(unit, OrdersCreate) && CanOrder(unit, OrdersAssign));

    public static bool CanApprovePmoc(AllowedUnit unit) =>
        unit.Administrator && CanOrder(unit, OrdersRead) && !unit.Can(PmocApprovalDenied)
        && (unit.Can(PmocApprovalAllowed) || CanOrder(unit, OrdersEdit));

    public static void RequireAgenda(AllowedUnit unit)
    {
        if (!CanReadAgenda(unit)) throw new AccessDenied();
    }

    internal static string[] Validate(string[] selected)
    {
        if (selected.Count(ClientModes.Contains) > 1)
            throw new InvalidData("Selecione um nível de acesso para os clientes.");
        if (selected.Count(QuoteModes.Contains) > 1)
            throw new InvalidData("Selecione um nível de acesso para os orçamentos.");
        if (selected.Count(StockModes.Contains) > 1)
            throw new InvalidData("Selecione um nível de acesso para o estoque.");
        if (selected.Count(AssetModes.Contains) > 1)
            throw new InvalidData("Selecione um nível de acesso para os ativos.");
        if (selected.Count(AgendaModes.Contains) > 1)
            throw new InvalidData("Selecione um nível de acesso para a agenda.");
        if (selected.Count(PmocApprovalModes.Contains) > 1)
            throw new InvalidData("Selecione um nível de acesso para a aprovação de execuções do PMOC.");
        var custom = selected.Contains(OrdersCustom);
        if ((custom && selected.Contains(OrdersDefault)) || (!custom && !selected.Contains(OrdersDefault) && selected.Any(OrderActions.Contains)))
            throw new InvalidData("Selecione como as permissões de ordens devem ser aplicadas.");
        if (custom && !selected.Contains(OrdersRead) && selected.Any(action => action != OrdersRead && OrderActions.Contains(action)))
            throw new InvalidData("Permita visualizar ordens antes de conceder ações sobre elas.");
        var customIoT = selected.Contains(IoTCustom);
        if (customIoT && selected.Contains(IoTDefault) || !customIoT && !selected.Contains(IoTDefault) && selected.Any(IoTActions.Contains))
            throw new InvalidData("Selecione como as permissões de monitoramento devem ser aplicadas.");
        if (customIoT && selected.Where(IoTActions.Contains).Any(action => !selected.Contains(IoTReadAction(action))))
            throw new InvalidData("Permita visualizar os módulos, dispositivos ou alertas antes de conceder ações sobre eles.");
        if (selected.Count(FinanceModes.Contains) > 1)
            throw new InvalidData("Selecione um nível de acesso para o financeiro.");
        var customTeam = selected.Contains(TeamCustom);
        if (customTeam && selected.Contains(TeamDefault) || !customTeam && !selected.Contains(TeamDefault) && selected.Any(TeamActions.Contains))
            throw new InvalidData("Selecione como as permissões de equipe devem ser aplicadas.");
        if (customTeam && !selected.Contains(TeamRead) && selected.Any(action => action != TeamRead && TeamActions.Contains(action)))
            throw new InvalidData("Permita visualizar usuários antes de conceder gestão de equipe ou perfis.");
        if (selected.Count(AuditModes.Contains) > 1)
            throw new InvalidData("Selecione um nível de acesso para a auditoria.");
        if (selected.Count(SettingsModes.Contains) > 1)
            throw new InvalidData("Selecione um nível de acesso para as configurações.");
        if (selected.Count(SubscriptionModes.Contains) > 1)
            throw new InvalidData("Selecione um nível de acesso para a assinatura.");
        var customFiscal = selected.Contains(FiscalCustom);
        if (customFiscal && selected.Contains(FiscalDefault) || !customFiscal && !selected.Contains(FiscalDefault) && selected.Any(FiscalActions.Contains))
            throw new InvalidData("Selecione como as permissões fiscais devem ser aplicadas.");
        if (customFiscal && selected.Any(action => action != FiscalRead && FiscalActions.Contains(action)) && !selected.Contains(FiscalRead))
            throw new InvalidData("Permita visualizar a área fiscal antes de conceder configuração ou emissão.");
        return selected.Where(value => value is not (TeamDefault or SettingsDefault or AuditDefault or SubscriptionDefault or FinanceDefault or FiscalDefault or IoTDefault or ClientsDefault or QuotesDefault or StockDefault or AssetsDefault or OrdersDefault or AgendaDefault or PmocApprovalDefault)
            && (custom || !OrderActions.Contains(value)) && (customIoT || !IoTActions.Contains(value))
            && (customTeam || !TeamActions.Contains(value)) && (customFiscal || !FiscalActions.Contains(value))).ToArray();
    }
}
