using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestReportFilter(string? View, DateOnly? From, DateOnly? To, string? Client, string? Origin, string? Service,
    string? Person, Guid? Order, Guid? SellerId = null, string? City = null, string? State = null, string? SiteType = null,
    string? Site = null, string? Status = null, string? DateBasis = null);
public sealed record PestReportTab(string Key, string Label);
public sealed record PestReportMetric(string Label, decimal? Value, string Format = "quantidade");
public sealed record PestReportGroup(string Group, string Name, int Count, decimal? Amount = null, string? Unit = null, decimal? Quantity = null);
public sealed record PestReportRow(Guid Id, DateOnly Day, string Kind, string Code, string Client, string Origin, string Service, string Site,
    string Person, string Status, Guid? Order = null, string? OrderCode = null, Guid? Lot = null, string? Item = null, string? Batch = null,
    decimal? Quantity = null, string? Unit = null, decimal? Amount = null, decimal? Paid = null, decimal? Balance = null, bool Return = false,
    string? Description = null, Guid? SellerId = null, string? SellerName = null, Guid? PlaceId = null,
    string? City = null, string? State = null, string? SiteType = null);
public sealed record PestReportOptions(string[] Cities, string[] States, string[] SiteTypes, string[] Sites, string[] Statuses);
public sealed record PestReport(string Company, string Branch, PestReportFilter Filter, IReadOnlyList<PestReportMetric> Metrics,
    IReadOnlyList<PestReportGroup> Groups, IReadOnlyList<PestReportRow> Rows, int Count, int Page, bool HasNext, IReadOnlyList<PestChoice> Sellers,
    PestReportOptions Options);

public sealed partial class PestReports(TonniDb db, Access access, AccessService audit, Product product, PestCommercial commercial)
{
    public const string Operations = "atendimento";
    public const string Commercial = "comercial";
    public const string Financial = "financeiro";
    public const string Stock = "produtos";
    public const string Visit = "Visita";
    public const string Inspection = "Inspeção de manejo";
    public const string Opportunity = "Oportunidade";
    public const string Quote = "Orçamento";
    public const string Revenue = "Receita faturada";
    public const string Expense = "Despesa";
    public const string ProductCost = "Custo de produto";
    public const string UnknownOrigin = "Sem origem informada";
    public const string UnknownSeller = "Sem vendedor informado";
    public const int PageSize = 25;
    public const string ScheduledDate = "agenda";
    public const string CompletedDate = "realizacao";
    private const int MaxRows = 10000;
    private static readonly CompareInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR").CompareInfo;
    private const CompareOptions Comparison = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    public bool CanOpenOperations => access.Unit.Can(Permission.Operations);
    public bool CanReadFinance => access.Unit.Can(Permission.Finance);
    public static bool ListsSellers(string? view) => view is Commercial or Financial;
    public static bool ListsPlaces(string? view) => view is Operations or Financial;

    public IReadOnlyList<PestReportTab> Tabs()
    {
        Require();
        var tabs = new List<PestReportTab> { new(Operations, "Atendimentos"), new(Stock, "Produtos e consumo") };
        if (commercial.MayManageOrders) tabs.Insert(1, new(Commercial, "Comercial"));
        if (CanReadFinance) tabs.Add(new(Financial, "Receitas e despesas"));
        return tabs;
    }

    public void Require()
    {
        if (product.Slug != "dedetizacao") throw new MissingRecord();
        access.Require(Permission.Reports);
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<WorkOrder> Orders => Local(db.Orders);
    private IQueryable<WorkOrder> VisibleOrders => Orders.Where(row => access.Unit.Administrator || row.AssignedId == access.User.Id);
    private IQueryable<PestQuote> Quotes => Local(db.PestQuotes);
    private IQueryable<PestOpportunity> Opportunities => Local(db.PestOpportunities);

    public async Task<PestReport> ReadAsync(PestReportFilter input, int? page, bool export, CancellationToken ct)
    {
        Require();
        var view = input.View ?? Operations;
        if (view is not (Operations or Commercial or Financial or Stock)) throw new InvalidData("Selecione uma visão do relatório.");
        if (view == Commercial) commercial.Require();
        if (view == Financial) access.Require(Permission.Finance);
        var to = input.To ?? PestMonitoring.Today;
        if (to.Year is < 2000 or > 2100) throw new InvalidData("Informe um período entre 2000 e 2100.");
        var from = input.From ?? new DateOnly(to.Year, to.Month, 1);
        if (from.Year < 2000 || to < from || to.DayNumber - from.DayNumber > 365)
            throw new InvalidData("Escolha um período válido de até 366 dias.");
        var filter = new PestReportFilter(view, from, to, CompanyService.Text(input.Client, "Cliente", 150, false),
            CompanyService.Text(input.Origin, "Origem", 80, false), CompanyService.Text(input.Service, "Serviço", 150, false),
            CompanyService.Text(input.Person, "Responsável", 150, false), input.Order, ListsSellers(view) ? input.SellerId : null,
            ListsPlaces(view) ? CompanyService.Text(input.City, "Cidade", 100, false) : null,
            ListsPlaces(view) ? StateFilter(input.State) : null, ListsPlaces(view) ? PestPlaces.ValidateType(input.SiteType) : null,
            ListsPlaces(view) ? CompanyService.Text(input.Site, "Local", 300, false) : null,
            ListsPlaces(view) ? CompanyService.Text(input.Status, "Situação", 30, false) : null,
            view == Operations ? input.DateBasis ?? ScheduledDate : null);
        if (filter.DateBasis is not (null or ScheduledDate or CompletedDate)) throw new InvalidData("Selecione a data de referência do atendimento.");
        if (filter.Order is Guid order && !await VisibleOrders.AnyAsync(row => row.Id == order, ct)) throw new MissingRecord();
        var start = ClimateAgenda.At(from, TimeOnly.MinValue);
        var limit = ClimateAgenda.At(to.AddDays(1), TimeOnly.MinValue);

        var result = view switch
        {
            Operations => await OperationsAsync(filter, start, limit, ct),
            Commercial => await CommercialAsync(filter, start, limit, ct),
            Financial => await FinancialAsync(filter, ct),
            _ => await StockAsync(filter, start, limit, ct)
        };
        var filtered = result.Where(row => Matches(row.Client, filter.Client) && Matches(row.Origin, filter.Origin)
            && Matches(row.Service, filter.Service) && Matches(row.Person, filter.Person)).OrderByDescending(row => row.Day)
            .ThenBy(row => row.Kind, StringComparer.Ordinal).ThenBy(row => row.Code, StringComparer.Ordinal).ThenBy(row => row.Id).ToArray();
        if (ListsPlaces(view)) filtered = await WithPlacesAsync(filtered, ct);
        var options = new PestReportOptions(Options(filtered, row => row.City), Options(filtered, row => row.State), Options(filtered, row => row.SiteType),
            Options(filtered, row => row.Site), Options(filtered, row => row.Status));
        var sellers = filtered.Where(row => row.SellerId.HasValue).DistinctBy(row => row.SellerId)
            .Select(row => new PestChoice(row.SellerId!.Value, row.SellerName!)).OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var matching = filtered.Where(row => Same(row.City, filter.City) && Same(row.State, filter.State) && Same(row.SiteType, filter.SiteType)
            && Same(row.Site, filter.Site) && Same(row.Status, filter.Status)
            && (!filter.SellerId.HasValue || (row.SellerId ?? Guid.Empty) == filter.SellerId)).ToArray();
        if (matching.Length > MaxRows) throw new InvalidData("Reduza o período ou os filtros para consultar até 10.000 registros.");
        var (metrics, groups) = Summarize(view, matching);
        var index = Math.Clamp(page ?? 1, 1, 10000);
        audit.Log(filter.Order ?? Guid.Empty, export ? "dedet.indicadores_exportar" : "dedet.indicadores_consultar", detail: view switch
        {
            Operations => "Atendimentos", Commercial => "Comercial", Financial => "Receitas e despesas", _ => "Produtos e consumo"
        });
        await db.SaveChangesAsync(ct);
        return new(access.Unit.Company, access.Unit.Branch, filter, metrics, groups,
            export ? matching : matching.Skip((index - 1) * PageSize).Take(PageSize).ToArray(),
            matching.Length, index, !export && matching.Length > index * PageSize, sellers, options);
    }

    private static bool Matches(string source, string? term) =>
        string.IsNullOrEmpty(term) || Portuguese.IndexOf(source, term, Comparison) >= 0;

    private static bool Same(string? source, string? term) => string.IsNullOrEmpty(term) || Portuguese.Compare(source, term, Comparison) == 0;

    private static string[] Options<T>(IEnumerable<T> rows, Func<T, string?> key) => rows.Select(key).OfType<string>()
        .Where(value => value.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();

    private static string? StateFilter(string? input)
    {
        var state = CompanyService.Text(input, "UF", 2, false).ToUpperInvariant();
        if (state.Length == 0) return null;
        return ClientDirectory.States.Contains(state) ? state : throw new InvalidData("Selecione uma UF válida.");
    }

    private async Task<PestReportRow[]> WithPlacesAsync(PestReportRow[] rows, CancellationToken ct)
    {
        var ids = rows.Select(row => row.PlaceId).OfType<Guid>().Distinct().ToArray();
        if (ids.Length == 0) return rows;
        var places = await new PestPlaces(db, access).Rows.Where(row => ids.Contains(row.Id)).ToDictionaryAsync(row => row.Id, ct);
        return rows.Select(row => row.PlaceId is Guid id && places.TryGetValue(id, out var place)
            ? row with { City = place.City, State = place.State, SiteType = place.Type } : row).ToArray();
    }

    private static async Task<T[]> ReadRowsAsync<T>(IQueryable<T> query, CancellationToken ct)
    {
        var rows = await query.Take(MaxRows + 1).ToArrayAsync(ct);
        if (rows.Length > MaxRows) throw new InvalidData("Reduza o período para consultar uma base de até 10.000 registros por origem.");
        return rows;
    }

    private sealed record OrderSource(Guid Id, string Number, string Client, string Origin, string Service, string Site, string Person,
        Guid? SellerId, string? SellerName, Guid? PlaceId, string? Frequency);

    private async Task<Dictionary<Guid, OrderSource>> OrderSourcesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var keys = ids.Distinct().ToArray();
        if (keys.Length == 0) return [];
        var events = Local(db.WorkEvents).Where(row => row.Stage == "contratos" && !row.Held);
        var appointments = await Local(db.PestVisits).Where(row => keys.Contains(row.OrderId) && row.Kind == PestVisits.Appointment
            && row.Cancelled == null).Select(row => new { row.OrderId, row.Number, row.Site, row.PlaceId }).ToArrayAsync(ct);
        var byOrder = appointments.GroupBy(row => row.OrderId).ToDictionary(rows => rows.Key, rows => rows.MaxBy(row => row.Number)!);
        var rows = await (from order in Orders
            join local in Local(db.ClientUnits) on order.ClientUnitId equals local.Id
            join client in db.Clients.AsNoTracking() on local.ClientId equals client.Id
            join quote in Quotes on (Guid?)order.Id equals quote.OrderId into proposals
            from quote in proposals.DefaultIfEmpty()
            join opportunity in Opportunities on quote.OpportunityId equals (Guid?)opportunity.Id into origins
            from opportunity in origins.DefaultIfEmpty()
            join account in db.Accounts.AsNoTracking() on order.AssignedId equals (Guid?)account.Id into technicians
            from account in technicians.DefaultIfEmpty()
            where keys.Contains(order.Id)
            select new
            {
                order.Id, order.SequenceNumber, order.Title, Client = client.Name, quote.Services, quote.Site, opportunity.Origin, quote.SellerId, quote.SellerName, quote.PlaceId,
                quote.Frequency,
                Person = account.Name, Contract = events.Where(row => row.OrderId == order.Id).OrderByDescending(row => row.ResultVersion)
                    .Select(row => row.Values).FirstOrDefault()
            }).ToArrayAsync(ct);
        return rows.Select(row =>
        {
            var service = row.Services;
            var appointment = byOrder.GetValueOrDefault(row.Id);
            var terms = row.Contract is null ? null : WorkService.Parse(row.Contract);
            if (string.IsNullOrWhiteSpace(service)) service = terms?.GetValueOrDefault("servicos");
            var frequency = row.Frequency ?? (terms?.GetValueOrDefault("frequencia") switch
            {
                "30" => "Mensal", "90" => "Trimestral", "180" => "Semestral", _ => null
            });
            return new OrderSource(row.Id, RecordCode.Format(row.SequenceNumber, RecordCode.OrderPrefix), row.Client, row.Origin ?? UnknownOrigin,
                string.IsNullOrWhiteSpace(service) ? row.Title : service, appointment?.Site ?? row.Site ?? "", row.Person ?? "", row.SellerId, row.SellerName,
                appointment is null ? row.PlaceId : appointment.PlaceId, frequency);
        }).ToDictionary(row => row.Id);
    }
}
