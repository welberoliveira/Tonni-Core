using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed record DashboardBillingChartModel(string HeadingId, DateOnly Today, IReadOnlyList<DashboardBillingMonth> Months);
public sealed record ExtinguisherChartModel(string Id, string Title, string Note, bool Money, (string Label, decimal Value)[] Rows);
public sealed record ExtinguisherProductRankingModel(string Label, bool Open, IReadOnlyList<ExtinguisherProductRank> Rows);

public sealed class IndexModel(IServiceProvider services) : PageModel
{
    public Product? Product => services.GetService<Product>();
    public IEnumerable<Product> PublishedProducts => ExpansionProducts.Enabled(services.GetRequiredService<IConfiguration>()["Tonni:ExpansionMode"])
        ? Products.All.Concat(ExpansionProducts.All) : Products.All;
    public Access? Access => services.GetService<Access>();
    public AppearanceView? Appearance { get; private set; }
    public IReadOnlyList<ReportRow> Reports { get; private set; } = [];
    public SolarCommercialDashboard? Commercial { get; private set; }
    public string? CommercialError { get; private set; }
    public ExtinguisherDashboardView? WorkshopDashboard { get; private set; }
    public WaterDashboardView? DistributionDashboard { get; private set; }
    public IReadOnlyList<NavigationGroup> DistributionShortcuts { get; private set; } = [];
    public string? WorkshopPeriodError { get; private set; }
    public IReadOnlyList<NavigationGroup> WorkshopShortcuts { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(CancellationToken ct, string? mes = null, string? visao = null, DateOnly? inicio = null, DateOnly? fim = null)
    {
        if (Product is null) return Page();
        if (Access!.Current is null)
            return LocalRedirect(Product.Prefix + (Access.Support ? "/atendimento" : "/contexto"));
        if (ExpansionProducts.Includes(Product.Slug)) return LocalRedirect(Product.Prefix + "/gestao");
        if (Access.Unit.ThirdPartyId.HasValue) return LocalRedirect(Product.Prefix + SstThirdPartyAccess.Path);
        Appearance = await services.GetRequiredService<AppearanceService>().ReadAsync(ct);
        if (Product.Slug == "extintores")
        {
            var dashboard = services.GetRequiredService<ExtinguisherDashboard>();
            try
            {
                if (!ModelState.IsValid) throw new InvalidData("Confira as datas de início e fim.");
                WorkshopDashboard = await dashboard.ReadAsync(inicio, fim, ct);
            }
            catch (InvalidData error)
            {
                WorkshopPeriodError = error.Message;
                WorkshopDashboard = await dashboard.ReadAsync(ct);
                Response.StatusCode = StatusCodes.Status400BadRequest;
            }
            WorkshopShortcuts = ExtinguisherShortcuts(Product, Access, Appearance);
        }
        if (Product.Slug == "agua-e-gas")
        {
            DistributionDashboard = await services.GetRequiredService<WaterDashboard>().ReadAsync(ct);
            DistributionShortcuts = WaterShortcuts(Product, Access, Appearance, DistributionDashboard.Today);
        }
        if (Access.Unit.Can(Permission.Reports))
        {
            var today = WorkshopDashboard?.Today ?? DistributionDashboard?.Today ?? DateOnly.FromDateTime(DateTime.Today);
            Reports = await services.GetRequiredService<CompanyService>().ReportAsync(new DateOnly(today.Year, today.Month, 1), today, null, false, false, ct);
        }
        if (Product.Slug == "energia-solar" && services.GetRequiredService<SolarSales>() is { ShowRadar: true } sales)
        {
            try { Commercial = await sales.CommercialDashboardAsync(mes, visao, ct); }
            catch (InvalidData error)
            {
                CommercialError = error.Message;
                Commercial = await sales.CommercialDashboardAsync(null, null, ct);
                Response.StatusCode = StatusCodes.Status400BadRequest;
            }
        }
        return Page();
    }

    private static IReadOnlyList<NavigationGroup> WaterShortcuts(Product product, Access access, AppearanceView theme, DateOnly today)
    {
        var links = new Dictionary<string, NavigationLink>(Navigation.LinksByPath(Navigation.For(product, access.Unit,
            theme.FieldName, access.CanManageCompany, [], access)));
        if (links.ContainsKey("/rotas"))
        {
            links["/rotas-hoje"] = new("/rotas?data=" + today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "Rotas de entrega do dia");
            links["/operacao/entregas"] = new("/operacao/entregas", "Entregas e trocas");
        }

        return new[]
        {
            Group("Entregas e abastecimento", "/rotas-hoje", "/operacao/entregas", "/simulador", "/comodato", "/contratos", "/link-pedido", "/rotas", "/ferramentas"),
            Group("Operação e cadastros", "/ordens", "/separacao", "/clientes", "/compras/fornecedores", WorkshopEmployees.Path, OrderAttachments.Path, "/cadastros", "/estoque", "/campo"),
            Group("Financeiro e fiscal", "/balcao", "/contas-a-receber", "/contas-a-pagar", "/caixa", "/fechamentos", "/fiscal", "/relatorios"),
            Group("Gestão e suporte", "/equipe", WorkshopCompanyAccount.Path, SolarPlanPortal.Path, "/configuracao", "/chamados")
        }.Where(group => group.Links.Count > 0).ToArray();

        NavigationGroup Group(string title, params string[] paths) => new(title,
            paths.Where(links.ContainsKey).Select(path => links[path]).ToArray());
    }

    private static IReadOnlyList<NavigationGroup> ExtinguisherShortcuts(Product product, Access access, AppearanceView theme)
    {
        var links = Navigation.LinksByPath(Navigation.For(product, access.Unit, theme.FieldName,
            access.CanManageCompany, [], access));
        return new[]
        {
            Group("Operação", ExtinguisherBoard.Path, "/ordens", "/agenda", "/validade", "/cadastros", "/recargas-programadas",
                WorkshopCertificateLinks.Path, "/selos", "/rota-coleta", OrderAttachments.Path, "/campo"),
            Group("Cadastros e gestão", "/clientes", "/fornecedores", WorkshopEmployees.Path, WorkshopServiceCatalog.Path,
                "/estoque", "/equipe", "/relatorios", WorkshopCompanyAccount.Path, "/chamados", "/configuracao"),
            Group("Financeiro e fiscal", "/balcao", "/orcamentos", "/contas-a-receber", "/contas-a-pagar", "/caixa",
                "/fechamentos", "/fiscal", FiscalDocuments.WorkshopNfePath, WorkshopManagementReports.DrePath)
        }.Where(group => group.Links.Count > 0).ToArray();

        NavigationGroup Group(string title, params string[] paths) => new(title,
            paths.Where(links.ContainsKey).Select(path => links[path]).ToArray());
    }
}
