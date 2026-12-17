using System.Security.Cryptography;
using System.Text.Json;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterPublicLinkInput(string? Reference, string? Placement, Guid? Client, Guid[]? Products, int Version = 0);
public sealed record WaterPublicLinkRow(Guid Id, string Code, string Reference, string Placement, string Key, long Visits, bool Active,
    Guid? ClientId, string? ClientName, int Version);
public sealed record WaterPublicLinkDetails(WaterPublicLinkRow Link, IReadOnlyList<Guid> Products);
public sealed record WaterPublicDirectory<T>(IReadOnlyList<T> Items, bool More);
public sealed record WaterPublicProduct(Guid Id, string Name, string? Packaging, bool Available);
public sealed record WaterPublicCatalog(string Reference, IReadOnlyList<WaterPublicProduct> Products);
public sealed record WaterPublicInput(Guid Operation, Guid Product, int Quantity, string? Customer, string? Phone, string? PostalCode,
    string? Street, string? Number, string? District, string? City, string? State, string? Mode, string? Payment);
public sealed record WaterPublicQuote(string Product, int Quantity, string District, string Mode, WaterPriceTotals Amounts, string Revision);
public sealed record WaterPublicRequestRow(Guid Id, string Code, Guid LinkId, string Reference, string Customer, string Product,
    int Quantity, decimal Total, DateTimeOffset ReceivedAt, string Status, Guid? OrderId);
public sealed record WaterPublicRequestDetail(WaterPublicRequestRow Row, Guid? ClientId, string Phone, string PostalCode, string Street,
    string Number, string District, string City, string State, string Mode, string Payment, decimal UnitPrice, decimal Fee,
    DateOnly PriceStartsOn, int PriceVersion, string Reason, DateTimeOffset? Decided, int Version);

public sealed class WaterPublicOrders(TonniDb db, Access access, AccessService audit, Product product, WorkService work, ClientDirectory directory)
{
    public const string Title = "Link público de pedido";
    public const string Channel = "Link de pedido";
    public const int PageSize = 25;
    private const string LinkPrefix = "LP";
    private const string RequestPrefix = "PP";
    public static IReadOnlyList<string> Modes { get; } = [WaterOrderFields.Exchange, WaterOrderFields.WithoutExchange];
    public static IReadOnlyList<string> Payments { get; } = ["Pix", "Dinheiro", "Cartão"];

    public static bool CanManage(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Operations)
        && unit.Can(Permission.Finance) && unit.Can(Permission.Clients);

    private IQueryable<WaterPublicLink> Links => db.WaterPublicLinks.Where(InBranch<WaterPublicLink>());
    private IQueryable<WaterPublicRequest> Requests => db.WaterPublicRequests.Where(InBranch<WaterPublicRequest>());
    private IQueryable<WaterPublicLinkProduct> LinkProducts => db.WaterPublicLinkProducts.Where(InBranch<WaterPublicLinkProduct>());
    private IQueryable<StockItem> Stock => db.Stock.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private System.Linq.Expressions.Expression<Func<T, bool>> InBranch<T>() where T : IBranchRecord
    {
        var (company, branch) = (access.CompanyId, access.BranchId);
        return row => row.CompanyId == company && row.BranchId == branch;
    }

    public void Require()
    {
        EnsureProduct();
        if (!CanManage(access.Unit)) throw new AccessDenied();
    }

    public async Task<WaterPublicDirectory<WaterPublicLinkRow>> LinksAsync(string? q, bool archived, int page, CancellationToken ct)
    {
        Require();
        var rows = Links.AsNoTracking().Where(row => row.Active == !archived);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = CompanyService.Text(q, "Busca", 150);
            var code = RecordCode.Parse(term, LinkPrefix);
            rows = rows.Where(row => row.Reference.Contains(term) || row.Placement.Contains(term) || row.SequenceNumber == code);
        }
        var clients = await directory.OptionsAsync(true, ct);
        var selection = await rows.OrderBy(row => row.Reference).ThenBy(row => row.SequenceNumber)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        return new(selection.Take(PageSize).Select(row => LinkRow(row, clients)).ToArray(), selection.Length > PageSize);
    }

    public async Task<WaterPublicLinkDetails> LinkAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Links.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var selected = await LinkProducts.Where(item => item.LinkId == id).Select(item => item.ProductId).ToArrayAsync(ct);
        return new(LinkRow(row, await directory.OptionsAsync(true, ct)), selected);
    }

    public async Task<IReadOnlyList<WaterPriceChoice>> StockChoicesAsync(CancellationToken ct)
    {
        Require();
        return await Stock.AsNoTracking().Where(row => row.Active).OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new WaterPriceChoice(row.Id, row.Code, row.Name)).ToArrayAsync(ct);
    }

    public async Task<Guid> SaveLinkAsync(Guid? id, WaterPublicLinkInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var selection = input.Products?.Distinct().ToArray() ?? [];
        if (selection.Length is < 1 or > 50 || await Stock.CountAsync(row => row.Active && selection.Contains(row.Id), ct) != selection.Length)
            throw new InvalidData("Selecione de 1 a 50 produtos ativos desta filial.");
        if (input.Client is Guid client && !await DbScope.ActiveClientAsync(db, access.CompanyId, access.BranchId, client, ct))
            throw new InvalidData("Selecione um cliente ativo desta filial.");
        var row = id.HasValue ? await FindLinkAsync(id.Value, ct) : new WaterPublicLink
        {
            CompanyId = access.CompanyId, BranchId = access.BranchId, Key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16))
        };
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (!row.Active) throw new InvalidData("Restaure o link antes de editar.");
        row.Reference = CompanyService.Text(input.Reference, "Referência", 150);
        row.Placement = CompanyService.Text(input.Placement, "Onde o link está publicado", 150, false);
        row.ClientUnitId = input.Client;
        if (id.HasValue) row.Version++;
        else db.WaterPublicLinks.Add(row);
        var previous = await LinkProducts.Where(item => item.LinkId == row.Id).ToArrayAsync(ct);
        db.WaterPublicLinkProducts.RemoveRange(previous.Where(item => !selection.Contains(item.ProductId)));
        db.WaterPublicLinkProducts.AddRange(selection.Except(previous.Select(item => item.ProductId)).Select(stock => new WaterPublicLinkProduct
        {
            CompanyId = row.CompanyId, BranchId = row.BranchId, LinkId = row.Id, ProductId = stock
        }));
        audit.Log(row.Id, id.HasValue ? "agua.link_editar" : "agua.link_criar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task SetLinkActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await FindLinkAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        audit.Log(id, active ? "agua.link_restaurar" : "agua.link_arquivar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<WaterPublicDirectory<WaterPublicRequestRow>> RequestsAsync(string? q, string? status, Guid? link, int page, CancellationToken ct)
    {
        Require();
        if (link.HasValue) await FindLinkAsync(link.Value, ct);
        var rows = Requests.AsNoTracking();
        if (link.HasValue) rows = rows.Where(row => row.LinkId == link.Value);
        rows = status switch
        {
            "pendentes" => rows.Where(row => row.Decided == null), "aceitos" => rows.Where(row => row.OrderId != null),
            "recusados" => rows.Where(row => row.Decided != null && row.OrderId == null), _ => rows
        };
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = CompanyService.Text(q, "Busca", 150);
            var code = RecordCode.Parse(term, RequestPrefix);
            rows = rows.Where(row => row.Customer.Contains(term) || row.ProductName.Contains(term) || row.SequenceNumber == code);
        }
        var selected = await (from request in rows
            join source in Links.AsNoTracking() on request.LinkId equals source.Id
            orderby request.Created descending, request.SequenceNumber descending
            select new { Request = request, source.Reference })
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        await LogAsync(link ?? access.BranchId, "agua.pedido_publico_listar", ct);
        return new(selected.Take(PageSize).Select(row => RequestRow(row.Request, row.Reference)).ToArray(), selected.Length > PageSize);
    }

    public async Task<WaterPublicRequestDetail> RequestAsync(Guid id, CancellationToken ct)
    {
        Require();
        var item = await Requests.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var link = await Links.AsNoTracking().SingleAsync(row => row.Id == item.LinkId, ct);
        await LogAsync(id, "agua.pedido_publico_consultar", ct);
        return new(RequestRow(item, link.Reference), item.ClientUnitId, item.Phone, item.PostalCode, item.Street,
            item.Number, item.District, item.City, item.State, item.Mode, item.Payment, item.UnitPrice, item.Fee,
            item.PriceStartsOn, item.PriceVersion, item.Reason, item.Decided, item.Version);
    }

    public async Task<Guid> AcceptAsync(Guid id, int version, Guid client, DateOnly due, CancellationToken ct)
    {
        await LockAsync(ct);
        if (due == default) throw new InvalidData("Informe a data prevista para a entrega.");
        var item = await FindRequestAsync(id, ct);
        if (item.OrderId is Guid existing && item.ClientUnitId == client
            && await db.Orders.AnyAsync(row => row.Id == existing && row.Due == WorkService.DueAt(due), ct)) return existing;
        RequirePending(item, version);
        if (item.ClientUnitId.HasValue && item.ClientUnitId != client)
            throw new InvalidData("Use o cliente vinculado ao link deste pedido.");
        if (!await DbScope.ActiveClientAsync(db, access.CompanyId, access.BranchId, client, ct))
            throw new InvalidData("Selecione um cliente ativo desta filial.");
        if (!await Stock.AnyAsync(row => row.Id == item.ProductId && row.Active && row.Balance >= item.Quantity, ct))
            throw new InvalidData("Confira o saldo do produto antes de encaminhar o pedido.");
        var address = await db.ClientAddresses.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
                && row.ClientUnitId == client && row.Active && row.PostalCode == item.PostalCode && row.Street == item.Street
                && row.Number == item.Number && row.District == item.District && row.City == item.City && row.State == item.State)
            .OrderBy(row => row.Id).Select(row => (Guid?)row.Id).FirstOrDefaultAsync(ct);
        var deliveryAddress = address ?? await directory.SaveAddressAsync(null, new(client, "Entrega " + Code(item), item.PostalCode,
            item.Street, item.Number, item.District, item.City, item.State), ct);
        var title = $"Pedido pelo link {Code(item)} · {item.ProductName}";
        var order = await work.CreateAsync(new(title, client, null, due), ct);
        item.ClientUnitId = client;
        item.AddressId = deliveryAddress;
        item.OrderId = order;
        item.DecidedBy = access.User.Id;
        item.Decided = DateTimeOffset.UtcNow;
        item.Version++;
        await LogAsync(id, "agua.pedido_publico_aceitar", ct);
        return item.OrderId.Value;
    }

    public async Task RejectAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        await LockAsync(ct);
        var item = await FindRequestAsync(id, ct);
        var explanation = CompanyService.Text(reason, "Motivo da recusa", 300);
        if (item.Decided.HasValue && item.OrderId is null && item.Reason == explanation) return;
        RequirePending(item, version);
        item.Decided = DateTimeOffset.UtcNow;
        item.DecidedBy = access.User.Id;
        item.Reason = explanation;
        item.Version++;
        await LogAsync(id, "agua.pedido_publico_recusar", ct);
    }

    public async Task<WaterPublicCatalog> CatalogAsync(string key, bool countVisit, CancellationToken ct)
    {
        var link = await PublicLinkAsync(key, ct);
        if (!await db.Branches.IgnoreQueryFilters().AnyAsync(row => row.Id == link.BranchId && row.CompanyId == link.CompanyId && row.Active, ct))
            throw new MissingRecord();
        if (countVisit)
            await db.WaterPublicLinks.Where(row => row.Id == link.Id && row.Active)
                .ExecuteUpdateAsync(update => update.SetProperty(row => row.Visits, row => row.Visits + 1), ct);
        var today = WaterPricing.Today;
        var rows = await (from item in db.WaterPublicLinkProducts.AsNoTracking()
            join stock in db.Stock.AsNoTracking() on item.ProductId equals stock.Id
            where item.LinkId == link.Id && stock.Active && db.WaterPrices.Any(price => price.ProductId == stock.Id && price.Active && price.StartsOn <= today)
            orderby stock.Name, stock.Id
            select new WaterPublicProduct(stock.Id, stock.Name, null, stock.Balance > 0)).ToArrayAsync(ct);
        if (rows.Length == 0) return new(link.Reference, rows);
        var visibleProducts = rows.Select(row => row.Id).ToArray();
        var packaging = await (from binding in db.WaterVesselProducts.AsNoTracking()
            join kind in db.WaterVesselTypes.AsNoTracking() on binding.TypeId equals kind.Id
            where visibleProducts.Contains(binding.ProductId)
            select new { binding.ProductId, kind.Name }).ToDictionaryAsync(row => row.ProductId, row => row.Name, ct);
        return new(link.Reference, rows.Select(row => row with { Packaging = packaging.GetValueOrDefault(row.Id) }).ToArray());
    }

    public async Task<WaterPublicQuote> PreviewAsync(string key, WaterPublicInput input, CancellationToken ct)
    {
        var link = await PublicLinkAsync(key, ct);
        if (!await db.Branches.IgnoreQueryFilters().AnyAsync(row => row.Id == link.BranchId && row.CompanyId == link.CompanyId && row.Active, ct))
            throw new MissingRecord();
        var (request, price, stamp) = await QuoteAsync(link, Normalize(input), ct);
        return new(request.ProductName, request.Quantity, request.District, request.Mode, price, stamp);
    }

    public async Task<string> SubmitAsync(string key, WaterPublicInput input, string revision, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var link = await PublicLinkAsync(key, ct);
        if (!await DbScope.LockActiveBranchAsync(db, link.CompanyId, link.BranchId, ct)) throw new MissingRecord();
        link = await PublicLinkAsync(key, ct);
        var cleaned = Normalize(input);
        var submission = Hash(cleaned);
        var previous = await db.WaterPublicRequests.AsNoTracking().SingleOrDefaultAsync(row => row.LinkId == link.Id && row.OperationId == cleaned.Operation, ct);
        if (previous is not null)
        {
            if (previous.Submission != submission) throw new ConcurrentEdit("A solicitação anterior já foi enviada. Abra um novo pedido.");
            return Code(previous);
        }
        if (link.ClientUnitId is Guid client && !await DbScope.ActiveClientAsync(db, link.CompanyId, link.BranchId, client, ct))
            throw new MissingRecord();
        var (request, _, current) = await QuoteAsync(link, cleaned, ct);
        if (current != revision) throw new ConcurrentEdit("O pedido ou o preço mudou. Calcule uma nova prévia antes de enviar.");
        request.Submission = submission;
        db.WaterPublicRequests.Add(request);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Code(request);
    }

    private async Task<(WaterPublicRequest Request, WaterPriceTotals Price, string Revision)> QuoteAsync(WaterPublicLink link,
        WaterPublicInput data, CancellationToken ct)
    {
        var stock = await (from item in db.WaterPublicLinkProducts.AsNoTracking()
            join chosen in db.Stock.AsNoTracking() on item.ProductId equals chosen.Id
            where item.LinkId == link.Id && item.ProductId == data.Product && chosen.Active
            select chosen).SingleOrDefaultAsync(ct);
        if (stock is null || stock.Balance < data.Quantity) throw new InvalidData("O produto ou a quantidade selecionada não está disponível.");
        var prices = db.WaterPrices.AsNoTracking().Where(row => row.CompanyId == link.CompanyId && row.BranchId == link.BranchId && row.ProductId == stock.Id);
        var rate = await WaterPricing.CurrentRateAsync(prices, WaterPricing.DistrictKey(data.District!), ct)
            ?? throw new InvalidData("Este produto não tem preço de entrega vigente para o bairro informado.");
        var price = WaterPricing.Calculate(rate, data.Mode, data.Quantity);
        var request = new WaterPublicRequest
        {
            CompanyId = link.CompanyId, BranchId = link.BranchId, LinkId = link.Id, ProductId = stock.Id, ProductName = stock.Name,
            OperationId = data.Operation, Customer = data.Customer!, Phone = data.Phone!, PostalCode = data.PostalCode!, Street = data.Street!,
            Number = data.Number!, District = data.District!, City = data.City!, State = data.State!, Quantity = data.Quantity,
            Mode = data.Mode!, Payment = data.Payment!, UnitPrice = price.UnitPrice, Fee = price.Fee, Total = price.Total,
            PriceId = rate.Id, PriceVersion = rate.Version, PriceStartsOn = rate.StartsOn, ClientUnitId = link.ClientUnitId,
            Created = DateTimeOffset.UtcNow
        };
        return (request, price, Hash(new { Link = link.Id, link.Version, Rate = rate.Id, RateVersion = rate.Version, data, price }));
    }

    private static WaterPublicInput Normalize(WaterPublicInput data)
    {
        if (data.Operation == Guid.Empty || data.Product == Guid.Empty || data.Quantity is < 1 or > 1000)
            throw new InvalidData("Selecione um produto e informe de 1 a 1.000 unidades.");
        if (!Modes.Contains(data.Mode) || !Payments.Contains(data.Payment))
            throw new InvalidData("Selecione a opção de troca e o meio de pagamento previsto.");
        var phone = CompanyService.Text(data.Phone, "Telefone", 30);
        if (phone.Count(char.IsAsciiDigit) is < 10 or > 15 || phone.Any(ch => !char.IsAsciiDigit(ch) && ch is not (' ' or '+' or '-' or '(' or ')')))
            throw new InvalidData("Informe o telefone com DDD.");
        var state = CompanyService.Text(data.State, "UF", 2).ToUpperInvariant();
        if (!ClientDirectory.States.Contains(state)) throw new InvalidData("Selecione uma UF válida.");
        return data with
        {
            Customer = CompanyService.Text(data.Customer, "Nome", 150), Phone = phone,
            PostalCode = ClientDirectory.NormalizePostalCode(data.PostalCode), Street = CompanyService.Text(data.Street, "Logradouro", 150),
            Number = CompanyService.Text(data.Number, "Número", 20), District = CompanyService.Text(data.District, "Bairro", 100),
            City = CompanyService.Text(data.City, "Cidade", 100), State = state
        };
    }

    private async Task<WaterPublicLink> PublicLinkAsync(string key, CancellationToken ct)
    {
        EnsureProduct();
        if (key.Length != 32 || !key.All(ch => char.IsAsciiDigit(ch) || ch is >= 'a' and <= 'f')) throw new MissingRecord();
        // O identificador do endereço público autoriza apenas o catálogo publicado por este link.
        var link = await db.WaterPublicLinks.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row => row.Key == key && row.Active, ct)
            ?? throw new MissingRecord();
        DbScope.Context(db, link.CompanyId, [link.BranchId], null);
        return link;
    }

    private void EnsureProduct()
    {
        if (product.Slug != "agua-e-gas") throw new MissingRecord();
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task LogAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }

    private async Task<WaterPublicLink> FindLinkAsync(Guid id, CancellationToken ct) =>
        await Links.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private async Task<WaterPublicRequest> FindRequestAsync(Guid id, CancellationToken ct) =>
        await Requests.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private static WaterPublicLinkRow LinkRow(WaterPublicLink row, IReadOnlyList<ClientOption> clients) => new(row.Id,
        RecordCode.Format(row.SequenceNumber, LinkPrefix), row.Reference, row.Placement, row.Key, row.Visits, row.Active, row.ClientUnitId,
        clients.FirstOrDefault(client => client.LocalId == row.ClientUnitId)?.Name, row.Version);

    private static WaterPublicRequestRow RequestRow(WaterPublicRequest row, string reference) => new(row.Id, Code(row), row.LinkId,
        reference, row.Customer, row.ProductName, row.Quantity, row.Total, row.Created,
        row.OrderId.HasValue ? "Aceito" : row.Decided.HasValue ? "Recusado" : "Pendente", row.OrderId);

    internal static string Code(WaterPublicRequest row) => RecordCode.Format(row.SequenceNumber, RequestPrefix);
    internal static string Address(WaterPublicRequest row) => $"{row.Street}, {row.Number} · {row.City}/{row.State}";
    private static string Hash<T>(T value) => AccessService.Hash(JsonSerializer.Serialize(value));

    private static void RequirePending(WaterPublicRequest row, int version)
    {
        if (row.Version != version || row.Decided.HasValue) throw new ConcurrentEdit();
    }
}
