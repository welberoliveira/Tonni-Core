using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestOpportunityInput(Guid Operation, Guid Client, string? Contact, string? Origin, string? Site, string? Target,
    string? Demand, DateOnly? FollowUp, int Version = 0, Guid? SellerId = null, Guid? AddressId = null, string? Phone = null);
public sealed record PestQuoteInput(Guid Operation, Guid Client, Guid? Opportunity, string? Site, string? Services, string? Frequency,
    decimal? Amount, DateOnly? ValidUntil, int Version = 0, Guid? SellerId = null, Guid? AddressId = null,
    decimal? EstimatedCost = null, bool UpdateEstimatedCost = false);
public sealed record PestCommercialDecision(int Version, string? Reason);
public sealed record PestConversionInput(Guid Operation, int Version, DateOnly Due, Guid? Technician);
public sealed class PestOpportunityView
{
    public required PestOpportunity Record { get; init; }
    public required string Status { get; init; }
    public bool Captured { get; init; }
    public string Code => RecordCode.Format(Record.Number, PestCommercial.OpportunityPrefix);
}
public sealed record PestQuoteView(PestQuote Record, string? OpportunityCode, string? OrderCode)
{
    public string Code => RecordCode.Format(Record.Number, PestCommercial.QuotePrefix);
    public decimal? EstimatedCost => Record.EstimatedCost;
    public bool Expired => Record.ValidUntil < PestMonitoring.Today && Record.Status is PestCommercial.Draft or PestCommercial.Approved;
}
public sealed record PestConversionPreview(PestQuoteView Quote, DateOnly Due, string? Technician, int? Interval);

public sealed partial class PestCommercial(TonniDb db, Access access, AccessService audit, Product product, PestMonitoring monitoring, WorkService work)
{
    public const string OpportunityPrefix = "OC";
    public const string QuotePrefix = "OR";
    public const string NewContact = "Novo contato";
    public const string InProposal = "Em proposta";
    public const string InContracting = "Em contratação";
    public const string Contracted = "Contratada";
    public const string Lost = "Perdida";
    public const string Draft = "Rascunho";
    public const string Approved = "Aprovado";
    public const string Rejected = "Reprovado";
    public const string Cancelled = "Cancelado";
    public const string Converted = "Convertido";
    public const int PageSize = 25;
    public const string FormOrigin = "Formulário";
    public const string WhatsAppOrigin = "WhatsApp";
    public static IReadOnlyList<string> Origins { get; } = ["Indicação", "Telefone", FormOrigin, WhatsAppOrigin];
    public static IReadOnlyList<string> OpportunityStates { get; } = [NewContact, InProposal, InContracting, Contracted, Lost];
    public static IReadOnlyList<string> QuoteStates { get; } = [Draft, Approved, Rejected, Cancelled, Converted];
    public static IReadOnlyList<string> Frequencies { get; } = ["Única", "Mensal", "Trimestral", "Semestral"];
    public bool MayManageOrders => access.Current is { } unit && unit.Administrator && unit.Can(Permission.Operations);
    public bool MayReadQuotes => MayManageOrders && access.Unit.Can(Permission.Finance);

    public void Require(bool quotes = false)
    {
        if (product.Slug != "dedetizacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        access.RequireAdmin();
        if (quotes) access.Require(Permission.Finance);
    }

    public Task<PestChoice[]> ClientsAsync(CancellationToken ct)
    {
        Require();
        return monitoring.ClientsAsync(ct);
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<PestOpportunity> Opportunities => Local(db.PestOpportunities);
    private IQueryable<PestQuote> Quotes => Local(db.PestQuotes);
    private IQueryable<PestQuote> ActiveQuotes => Quotes.Where(row => row.Status == Draft || row.Status == Approved || row.Status == Converted);

    private IQueryable<Account> ActiveSellers() =>
        from member in Local(db.Memberships).AsNoTracking()
        join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
        where member.Active && account.Active
        select account;

    public async Task<PestChoice[]> SellersAsync(Guid? recorded, string? name, CancellationToken ct)
    {
        Require();
        var choices = await ActiveSellers().OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new PestChoice(row.Id, row.Name, null, null)).ToArrayAsync(ct);
        return recorded is Guid id && name is not null && choices.All(row => row.Id != id)
            ? [.. choices, new PestChoice(id, name + " (vínculo inativo)")] : choices;
    }

    private async Task<(Guid? Id, string? Name)> ResolveSellerAsync(Guid? requested, Guid? recorded, string? name, CancellationToken ct)
    {
        if (requested is null || requested == recorded) return (recorded, name);
        if (requested == Guid.Empty) return (null, null);
        var seller = await ActiveSellers().Where(row => row.Id == requested)
            .Select(row => new PestChoice(row.Id, row.Name, null, null)).SingleOrDefaultAsync(ct)
            ?? throw new InvalidData("Escolha um vendedor com vínculo ativo nesta filial.");
        return (seller.Id, seller.Name);
    }

    internal IQueryable<PestOpportunityView> OpportunityViews()
    {
        var contracted = Local(db.WorkEvents).Where(row => row.Stage == "contratos" && !row.Held);
        return Opportunities.AsNoTracking().Select(row => new PestOpportunityView { Record = row,
            Captured = Local(db.PestIntakeRequests).Any(request => request.OpportunityId == row.Id), Status =
            row.LossReason != null ? Lost : ActiveQuotes.Any(quote => quote.OpportunityId == row.Id && quote.OrderId != null
                && contracted.Any(step => step.OrderId == quote.OrderId)) ? Contracted
            : ActiveQuotes.Any(quote => quote.OpportunityId == row.Id && quote.OrderId != null) ? InContracting
            : ActiveQuotes.Any(quote => quote.OpportunityId == row.Id) ? InProposal : NewContact });
    }

    public async Task<PestOpportunityView[]> OpportunitiesAsync(string? search, string? status, string? origin, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var code = RecordCode.Parse(term, OpportunityPrefix);
        var query = OpportunityViews();
        if (term.Length > 0) query = query.Where(row => row.Record.Number == code || row.Record.Client.Contains(term)
            || row.Record.Site.Contains(term) || row.Record.Contact.Contains(term) || row.Record.Demand.Contains(term)
            || row.Record.Phone != null && row.Record.Phone.Contains(term));
        if (!string.IsNullOrEmpty(origin)) query = query.Where(row => row.Record.Origin == origin);
        if (!string.IsNullOrEmpty(status)) query = query.Where(row => row.Status == status);
        return await query.OrderByDescending(row => row.Record.Number).Skip(Offset(page)).Take(PageSize + 1).ToArrayAsync(ct);
    }

    public async Task<PestOpportunityView> OpportunityAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await OpportunityViews().SingleOrDefaultAsync(row => row.Record.Id == id, ct) ?? throw new MissingRecord();
    }

    public Task<Guid> SaveOpportunityAsync(Guid? id, PestOpportunityInput input, CancellationToken ct) =>
        SaveOpportunityAsync(id, input, null, ct);

    internal Task<Guid> CaptureOpportunityAsync(PestOpportunityInput input, DateTimeOffset received, CancellationToken ct) =>
        SaveOpportunityAsync(null, input, received, ct);

    private async Task<Guid> SaveOpportunityAsync(Guid? id, PestOpportunityInput input, DateTimeOffset? received, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        if (!id.HasValue && await Opportunities.Where(row => row.OperationId == input.Operation).Select(row => (Guid?)row.Id)
            .SingleOrDefaultAsync(ct) is Guid replay)
        {
            if (received.HasValue) throw new ConcurrentEdit("Esta solicitação já está vinculada a outra oportunidade.");
            return replay;
        }
        var row = id.HasValue ? await Opportunities.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord() : null;
        if (row is not null && (row.Version != input.Version || row.LossReason is not null)) throw new ConcurrentEdit();
        if (row is not null && row.ClientUnitId != input.Client) throw new InvalidData("O cliente é mantido ao editar a oportunidade.");
        if (row is not null && row.Origin != input.Origin && await Local(db.PestIntakeRequests).AnyAsync(request => request.OpportunityId == row.Id, ct))
            throw new InvalidData("A origem é mantida para oportunidades recebidas pela captação.");
        var client = await ActiveClientAsync(input.Client, ct);
        var contact = CompanyService.Text(input.Contact, "Contato local", 150, false);
        var phone = input.Phone is null ? row?.Phone : CompanyService.Text(input.Phone, "Telefone de contato", 35, false);
        if (!string.IsNullOrEmpty(phone) && (phone.Count(char.IsAsciiDigit) is < 8 or > 15
            || phone.Any(ch => !char.IsAsciiDigit(ch) && ch is not ('+' or '(' or ')' or '-' or '.' or ' '))))
            throw new InvalidData("Informe um telefone de contato válido.");
        var places = new PestPlaces(db, access);
        var place = await places.ResolveAsync(input.Client, input.AddressId, row?.PlaceId, ct);
        var site = place?.Name ?? CompanyService.Text(input.Site, "Local atendido", 240);
        var target = CompanyService.Text(input.Target, "Praga-alvo", 160, false);
        var demand = CompanyService.Text(input.Demand, "Demanda", 2400, false);
        if (!Origins.Contains(input.Origin) || !ValidDate(input.FollowUp)) throw new InvalidData("Confira a origem e a data da próxima ação.");
        var seller = await ResolveSellerAsync(input.SellerId, row?.SellerId, row?.SellerName, ct);
        if (row is null)
        {
            RequireOperation(input.Operation);
            row = new PestOpportunity { CompanyId = access.CompanyId, BranchId = access.BranchId, ClientUnitId = input.Client,
                OperationId = input.Operation, Number = NextNumber(await Opportunities.MaxAsync(item => (ushort?)item.Number, ct)),
                Created = received ?? DateTimeOffset.UtcNow };
            db.PestOpportunities.Add(row);
        }
        else row.Version++;
        row.Client = client;
        row.Contact = contact;
        row.Phone = string.IsNullOrEmpty(phone) ? null : phone;
        row.Origin = input.Origin!;
        var sellerChanged = row.SellerId != seller.Id;
        (row.SellerId, row.SellerName) = seller;
        row.Site = site;
        places.Apply(row, place);
        row.Target = target;
        row.Demand = demand;
        row.FollowUp = input.FollowUp;
        audit.Log(row.Id, id.HasValue ? "dedet.oportunidade_editar" : "dedet.oportunidade_cadastrar",
            detail: sellerChanged ? (seller.Name is null ? "Vendedor removido" : "Vendedor: " + seller.Name) : null);
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task SetOpportunityLostAsync(Guid id, bool lost, PestCommercialDecision input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await Opportunities.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != input.Version || lost == (row.LossReason is not null)) throw new ConcurrentEdit();
        if (lost && await ActiveQuotes.AnyAsync(quote => quote.OpportunityId == id, ct))
            throw new InvalidData("Encerre o orçamento em aberto antes de registrar a perda da oportunidade.");
        if (!lost) await ActiveClientAsync(row.ClientUnitId, ct);
        var reason = lost ? CompanyService.Text(input.Reason, "Motivo da perda", 400) : null;
        row.LossReason = reason;
        row.Version++;
        audit.Log(id, lost ? "dedet.oportunidade_perder" : "dedet.oportunidade_reabrir", detail: reason);
        await db.SaveChangesAsync(ct);
    }

    public Task<PestQuoteView[]> OpportunityQuotesAsync(Guid id, CancellationToken ct) => QuotesAsync(null, null, id, 1, ct);

    private static bool ValidDate(DateOnly? date) => date is null or { Year: >= 2000 and <= 2100 };
    private static int Offset(int page) => (Math.Clamp(page, 1, 3000) - 1) * PageSize;
    private static ushort NextNumber(ushort? previous) => previous < ushort.MaxValue || previous is null
        ? (ushort)(previous.GetValueOrDefault() + 1) : throw new InvalidData("A sequência de protocolos desta filial atingiu o limite.");
    private static void RequireOperation(Guid operation)
    {
        if (operation == Guid.Empty) throw new InvalidData("Identifique a operação antes de gravar.");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task<string> ActiveClientAsync(Guid id, CancellationToken ct)
    {
        if (!await DbScope.ActiveClientAsync(db, access.CompanyId, access.BranchId, id, ct))
            throw new InvalidData("Escolha um cliente ativo nesta filial.");
        return await (from unit in Local(db.ClientUnits).AsNoTracking() join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                       where unit.Id == id select client.Name).SingleAsync(ct);
    }

    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
}
