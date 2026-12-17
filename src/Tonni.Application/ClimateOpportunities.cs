using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateOpportunityInput(Guid Operation, Guid ClientId, string? Title, string? Demand, string? Origin, string? Contact,
    string? Urgency, DateOnly? FollowUp, decimal? Estimate, int Version = 0, Guid? SourceOrderId = null);
public sealed record ClimateCommercialFilter(string? Search = null, string? Status = null, Guid? ClientId = null, int Page = 1);
public sealed record ClimateCommercialPage<T>(IReadOnlyList<T> Rows, bool More);
public sealed record ClimateOpportunityView
{
    public Guid Id { get; init; }
    public Guid ClientId { get; init; }
    public Guid? SourceOrderId { get; init; }
    public ushort Number { get; init; }
    public string Code => RecordCode.Format(Number, ClimateCommercial.OpportunityPrefix);
    public string Client { get; init; } = "";
    public string Title { get; init; } = "";
    public string Demand { get; init; } = "";
    public string Origin { get; init; } = "";
    public string Contact { get; init; } = "";
    public string Urgency { get; init; } = "";
    public DateOnly? FollowUp { get; init; }
    public decimal? Estimate { get; init; }
    public string? LossReason { get; init; }
    public string Status { get; init; } = "";
    public DateTimeOffset Created { get; init; }
    public int Version { get; init; }
}
public sealed record ClimateOpportunityCount(string Status, int Count, decimal? Estimate);

public sealed partial class ClimateCommercial(TonniDb db, Access access, AccessService audit, Product product, WorkService work, ClimatePlans plans,
    CompanyService company, ClimateQuotePayments? payments = null)
{
    public const string OpportunityPrefix = "OC";
    public const string QuotePrefix = "OR";
    public const string Open = "Aberta";
    public const string InProposal = "Em orçamento";
    public const string Won = "Ganha";
    public const string Lost = "Perdida";
    public const int PageSize = 25;
    public static IReadOnlyList<string> Urgencies { get; } = ["Baixa", "Normal", "Alta", "Urgente"];
    public static IReadOnlyList<string> OpportunityStates { get; } = [Open, InProposal, Won, Lost];
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    private static DateOnly Today => ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private Guid Actor => access.User.Id;
    public bool MayReadQuotes => ClimatePermissions.CanReadQuotes(access.Unit);
    public bool MayManageQuotes => ClimatePermissions.CanManageQuotes(access.Unit);
    public bool MayOpenContract => access.Unit.Administrator;
    public bool MayLookupStock => ClimatePermissions.CanReadStock(access.Unit);
    public bool MayOpenOrder => ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersRead);
    public bool MayCreateQuoteContract => MayManageQuotes && plans.MayManageFinance;
    public bool MayCreateQuoteOrder => MayManageQuotes && ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersCreate);
    public bool MayAssignQuoteOrder => MayCreateQuoteOrder && ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersAssign);
    public bool Finance => access.Unit.Can(Permission.Finance);
    public bool Reports => access.Unit.Administrator && access.Unit.Can(Permission.Reports);

    public void Require()
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        access.Require(Permission.Operations);
    }

    public void RequireQuotes(bool manage = false)
    {
        Require();
        if (!(manage ? MayManageQuotes : MayReadQuotes)) throw new AccessDenied();
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<ClimateOpportunity> Opportunities => Local(db.ClimateOpportunities);
    private IQueryable<ClimateOpportunity> Visible => access.Unit.Administrator ? Opportunities : Opportunities.Where(row => row.AuthorId == Actor);
    private IQueryable<ClimateQuote> Quotes => Local(db.ClimateQuotes);
    private IQueryable<ClimateQuote> OpenQuotes => Quotes.Where(row => row.Status == Draft || row.Status == Presented || row.Status == Approved || row.Status == Converted);

    private IQueryable<ClimateOpportunityView> OpportunityViews(ClimateCommercialFilter filter)
    {
        var finance = Finance;
        var query = Visible.AsNoTracking().Select(row => new ClimateOpportunityView
        {
            Id = row.Id, ClientId = row.ClientUnitId, SourceOrderId = row.SourceOrderId, Number = row.Number, Client = row.Client,
            Title = row.Title, Demand = row.Demand, Origin = row.Origin, Contact = row.Contact, Urgency = row.Urgency,
            FollowUp = row.FollowUp, Estimate = finance ? row.Estimate : null, LossReason = row.LossReason, Created = row.Created, Version = row.Version,
            Status = row.LossReason != null ? Lost : OpenQuotes.Any(quote => quote.OpportunityId == row.Id && quote.Status == Converted) ? Won
                : OpenQuotes.Any(quote => quote.OpportunityId == row.Id) ? InProposal : Open
        });
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var sequence = RecordCode.Parse(term, OpportunityPrefix);
            query = query.Where(row => row.Number == sequence || row.Title.Contains(term) || row.Client.Contains(term) || row.Demand.Contains(term));
        }
        if (filter.ClientId.HasValue) query = query.Where(row => row.ClientId == filter.ClientId);
        if (OpportunityStates.Contains(filter.Status)) query = query.Where(row => row.Status == filter.Status);
        return query;
    }

    public async Task<ClimateCommercialPage<ClimateOpportunityView>> OpportunitiesAsync(ClimateCommercialFilter filter, CancellationToken ct)
    {
        Require();
        var query = OpportunityViews(filter).OrderByDescending(row => row.Number);
        return await PageAsync(query, filter.Page, ct);
    }

    public async Task<ClimateOpportunityView> OpportunityAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await OpportunityViews(new()).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<IReadOnlyList<ClimateOpportunityCount>> OpportunitySummaryAsync(ClimateCommercialFilter filter, CancellationToken ct)
    {
        Require();
        if (!Reports) throw new AccessDenied();
        var groups = await OpportunityViews(filter).GroupBy(row => row.Status)
            .Select(group => new ClimateOpportunityCount(group.Key, group.Count(), group.Sum(row => row.Estimate))).ToListAsync(ct);
        return groups.Select(row => row with { Estimate = Finance ? row.Estimate : null }).ToArray();
    }

    public async Task<ClimateCommercialPage<ClientOption>> UnservedClientsAsync(string? search, DateOnly? since, int page, CancellationToken ct)
    {
        Require();
        if (!Reports) throw new AccessDenied();
        ValidateDate(since, "Informe uma data inicial válida.");
        var floor = since.HasValue ? ClimateAgenda.At(since.Value, TimeOnly.MinValue) : (DateTimeOffset?)null;
        var orders = Local(db.Orders);
        var events = Local(db.WorkEvents).Where(row => !row.Held && row.Stage == "ordens" && (!floor.HasValue || row.Created >= floor));
        var term = CompanyService.Text(search, "Busca", 150, false);
        var query = from unit in Local(db.ClientUnits).AsNoTracking()
                    join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                    where unit.Active && (term.Length == 0 || client.Name.Contains(term))
                        && !orders.Any(order => order.ClientUnitId == unit.Id && events.Any(entry => entry.OrderId == order.Id))
                    orderby client.Name, unit.Id
                    select new ClientOption(unit.Id, client.Name);
        return await PageAsync(query, page, ct);
    }

    public async Task<Guid> SaveOpportunityAsync(Guid? id, ClimateOpportunityInput input, CancellationToken ct)
    {
        await LockAsync(false, ct);
        var key = Operation(id ?? input.Operation);
        var row = await Visible.SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id.HasValue && row is null || row is null && await Opportunities.AnyAsync(row => row.Id == key, ct)) throw new MissingRecord();
        var title = CompanyService.Text(input.Title, "Título", 120);
        var demand = CompanyService.Text(input.Demand, "Necessidade", 1800);
        var origin = CompanyService.Text(input.Origin, "Origem", 80, false);
        var contact = CompanyService.Text(input.Contact, "Contato local", 150, false);
        if (!Urgencies.Contains(input.Urgency)) throw new InvalidData("Selecione a urgência.");
        ValidateDate(input.FollowUp, "Informe uma previsão válida.");
        var estimate = Finance ? input.Estimate : row?.Estimate;
        if (!Finance && input.Estimate.HasValue) throw new AccessDenied();
        if (estimate.HasValue) CheckMoney(estimate.Value, "Valor estimado");
        if (!id.HasValue && row is not null)
        {
            if (row.ClientUnitId == input.ClientId && row.SourceOrderId == input.SourceOrderId && row.Title == title && row.Demand == demand
                && row.Origin == origin && row.Contact == contact && row.Urgency == input.Urgency && row.FollowUp == input.FollowUp && row.Estimate == estimate)
                return key;
            throw new ConcurrentEdit("Este cadastro já foi utilizado.");
        }
        if (row is not null && (row.Version != input.Version || row.LossReason is not null)) throw new ConcurrentEdit();
        if (row is not null && (row.ClientUnitId != input.ClientId || row.SourceOrderId != input.SourceOrderId))
            throw new InvalidData("Mantenha o cliente e a ordem de origem da oportunidade.");
        var client = await ActiveClientAsync(input.ClientId, ct);
        if (input.SourceOrderId is Guid source && row is null && !await Local(db.Orders).AnyAsync(order => order.Id == source
            && order.ClientUnitId == input.ClientId && (access.Unit.Administrator || order.AssignedId == Actor), ct))
            throw new InvalidData("Selecione uma ordem autorizada desse cliente.");
        if (row is null)
        {
            row = new() { Id = key, CompanyId = Company, BranchId = Branch, ClientUnitId = input.ClientId, SourceOrderId = input.SourceOrderId,
                AuthorId = Actor, Number = Next(await Opportunities.MaxAsync(row => (ushort?)row.Number, ct)), Created = DateTimeOffset.UtcNow };
            db.ClimateOpportunities.Add(row);
        }
        else
        {
            if (await Quotes.AnyAsync(quote => quote.OpportunityId == key && quote.Status == Converted, ct))
                throw new InvalidData("A oportunidade já originou um atendimento ou contrato.");
            row.Version++;
        }
        row.Client = client;
        row.Title = title;
        row.Demand = demand;
        row.Origin = origin;
        row.Contact = contact;
        row.Urgency = input.Urgency!;
        row.FollowUp = input.FollowUp;
        row.Estimate = estimate;
        audit.Log(key, id.HasValue ? "clima.oportunidade_editar" : "clima.oportunidade_cadastrar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task SetOpportunityLostAsync(Guid id, int version, bool lost, string? reason, CancellationToken ct)
    {
        await LockAsync(false, ct);
        var row = await Visible.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (lost == (row.LossReason is not null)) return;
        if (lost && await OpenQuotes.AnyAsync(quote => quote.OpportunityId == id, ct))
            throw new InvalidData("Encerre os orçamentos em aberto antes de registrar a perda.");
        if (!lost) await ActiveClientAsync(row.ClientUnitId, ct);
        row.LossReason = lost ? CompanyService.Text(reason, "Motivo da perda", 400) : null;
        row.Version++;
        audit.Log(id, lost ? "clima.oportunidade_perder" : "clima.oportunidade_reabrir");
        await db.SaveChangesAsync(ct);
    }

    public Task<IReadOnlyList<ClientOption>> ClientsAsync(CancellationToken ct)
    {
        Require();
        return company.OperationClientsAsync(ct);
    }

    public async Task<(Guid ClientId, string Title)> OpportunitySourceAsync(Guid id, CancellationToken ct)
    {
        Require();
        var order = await work.GetAsync(id, false, ct);
        return (order.Order.ClientUnitId, order.Order.Title);
    }

    private async Task<string> ActiveClientAsync(Guid id, CancellationToken ct)
    {
        var name = await (from unit in Local(db.ClientUnits).AsNoTracking() join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                          where unit.Id == id && unit.Active select client.Name).SingleOrDefaultAsync(ct);
        return name ?? throw new InvalidData("Selecione um cliente ativo nesta filial.");
    }

    private async Task LockAsync(bool quotes, CancellationToken ct)
    {
        if (quotes) RequireQuotes(manage: true);
        else Require();
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private static Guid Operation(Guid id) => id != Guid.Empty ? id : throw new InvalidData("Reabra o formulário e tente novamente.");
    private static ushort Next(ushort? previous) => previous == ushort.MaxValue
        ? throw new InvalidData("A sequência de protocolos desta filial atingiu o limite.") : (ushort)(previous.GetValueOrDefault() + 1);

    private static void ValidateDate(DateOnly? day, string error)
    {
        if (day is { Year: < 2000 or > 2100 }) throw new InvalidData(error);
    }

    private static decimal CheckMoney(decimal amount, string label)
    {
        if (amount < 0 || amount > 999999999999.99m || amount != decimal.Round(amount, 2))
            throw new InvalidData($"{label} deve ter até duas casas decimais e estar dentro do limite aceito.");
        return amount;
    }

    private static async Task<ClimateCommercialPage<T>> PageAsync<T>(IQueryable<T> query, int page, CancellationToken ct)
    {
        var rows = await query.Skip((Math.Clamp(page, 1, 3000) - 1) * PageSize).Take(PageSize + 1).ToListAsync(ct);
        return new(rows.Take(PageSize).ToArray(), rows.Count > PageSize);
    }
}
