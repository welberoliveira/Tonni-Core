using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MySql.Data.MySqlClient;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateHardwareAddress(string? Recipient, string? PostalCode, string? Street, string? StreetNumber,
    string? Complement, string? District, string? City, string? State);
public sealed record ClimateHardwareSelection(Guid OfferId, int Quantity, decimal Amount);
public sealed record ClimateHardwareInput(Guid Operation, int Version, ClimateHardwareAddress? Address,
    IReadOnlyList<ClimateHardwareSelection>? Items);
public sealed record ClimateHardwareProduct(Guid Id, string Sku, string Name, string Description, decimal Amount,
    int Available, bool Published, int Version);
public sealed record ClimateHardwareItem(Guid OfferId, string Sku, string Name, int Quantity, decimal Amount);
public sealed record ClimateHardwareHistory(string Action, string Author, DateTimeOffset Created);
public sealed record ClimateHardwareOrderView(Guid Id, string Code, int Version, DateTimeOffset Created, string Situation,
    bool Pending, decimal Total, string? Carrier, string? Tracking, string? TrackingUrl, ClimateHardwareAddress Address,
    IReadOnlyList<ClimateHardwareItem> Items, IReadOnlyList<ClimateHardwareHistory> History);
public sealed record ClimateHardwareOrderSummary(Guid Id, string Code, DateTimeOffset Created, string Situation,
    decimal Total, string? Tracking, IReadOnlyList<ClimateHardwareItem> Items);
public sealed record ClimateHardwarePage<T>(IReadOnlyList<T> Rows, int Total, int Page, int Size);

public sealed class ClimateHardwareOrders(TonniDb db, Access access, AccessService audit)
{
    public const string Shop = "/loja-placas";
    public const string Orders = Shop + "/pedidos";
    public const string Prefix = "PL";
    public const string Pending = "aguardando-pagamento";
    public const string Paid = "pago";
    public const string Shipped = "enviado";
    public const string Delivered = "entregue";
    public const string Cancelled = "cancelado";
    private static readonly string[] States = "AC AL AP AM BA CE DF ES GO MA MT MS MG PA PB PR PE PI RJ RN RS RO RR SC SP SE TO".Split(' ');

    private IQueryable<ClimateHardwareOrder> LocalOrders => db.ClimateHardwareOrders
        .Where(order => order.CompanyId == access.CompanyId && order.BranchId == access.BranchId);

    public static bool CanRead(AllowedUnit unit) => unit.Active && unit.Can(Permission.Finance) &&
        (unit.Administrator || unit.Can(ClimatePermissions.FinanceReadOnly));
    public bool MayOrder => ClimatePermissions.CanManageFinance(access.Unit) && access.Unit.Can(Permission.Operations);

    public void RequireRead()
    {
        EnsureProduct(db);
        if (!CanRead(access.Unit)) throw new AccessDenied();
    }

    public void RequireWrite()
    {
        RequireRead();
        if (!MayOrder) throw new AccessDenied();
    }

    internal static void EnsureProduct(TonniDb db)
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
    }

    internal static string Label(string situation) => situation switch
    {
        Pending => "Aguardando pagamento",
        Paid => "Pago",
        Shipped => "Enviado",
        Delivered => "Entregue",
        Cancelled => "Cancelado",
        _ => throw new InvalidData("Selecione uma situação válida.")
    };

    internal static string Situation(ClimateHardwareOrder order) => Label(order.Cancelled.HasValue ? Cancelled :
        order.Delivered.HasValue ? Delivered : order.Shipped.HasValue ? Shipped : order.Paid.HasValue ? Paid : Pending);

    public async Task<ClimateHardwarePage<ClimateHardwareProduct>> CatalogAsync(string? search, int page, CancellationToken ct)
    {
        RequireRead();
        var filter = CompanyService.Text(search, "Busca", 120, false);
        var rows = db.ClimateHardwareOffers.AsNoTracking().Where(offer => offer.Published);
        if (filter.Length > 0) rows = rows.Where(offer => offer.Name.Contains(filter) || offer.Sku.Contains(filter));
        const int size = 24;
        page = Math.Clamp(page, 1, 10000);
        var products = await rows.OrderBy(offer => offer.Name).ThenBy(offer => offer.Sku).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        return new(products.Select(Product).ToArray(), await rows.CountAsync(ct), page, size);
    }

    public async Task<IReadOnlyList<ClimateHardwareProduct>> ChoicesAsync(Guid? order, CancellationToken ct)
    {
        RequireWrite();
        var existing = order.HasValue ? await LinesAsync((await FindAsync(order.Value, ct)), ct) : [];
        var reserved = existing.ToDictionary(item => item.OfferId, item => item.Quantity);
        var keys = reserved.Keys.ToArray();
        var choices = await db.ClimateHardwareOffers.AsNoTracking().Where(offer => offer.Published && offer.Available > 0 || keys.Contains(offer.Id))
            .OrderBy(offer => offer.Name).ThenBy(offer => offer.Sku).ToArrayAsync(ct);
        return choices.Select(offer => Product(offer) with { Available = offer.Available + reserved.GetValueOrDefault(offer.Id) }).ToArray();
    }

    internal static ClimateHardwareProduct Product(ClimateHardwareOffer offer) =>
        new(offer.Id, offer.Sku, offer.Name, offer.Description, offer.Amount, offer.Available, offer.Published, offer.Version);

    public async Task<ClimateHardwarePage<ClimateHardwareOrderSummary>> ListAsync(string? search, string? situation, int page, int size, CancellationToken ct)
    {
        RequireRead();
        var rows = LocalOrders.AsNoTracking();
        var filter = CompanyService.Text(search, "Busca", 120, false);
        if (filter.Length > 0)
        {
            var code = RecordCode.Parse(filter, Prefix);
            rows = rows.Where(order => order.Number == code || order.Tracking != null && order.Tracking.Contains(filter)
                || db.ClimateHardwareLines.Any(line => line.OrderId == order.Id && line.Revision == order.Revision &&
                    (line.Name.Contains(filter) || line.Sku.Contains(filter))));
        }
        rows = Filter(rows, situation);
        page = Math.Clamp(page, 1, 10000);
        size = size is 10 or 25 or 50 or 100 ? size : 25;
        var orders = await rows.OrderByDescending(order => order.Number).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        var ids = orders.Select(order => order.Id).ToArray();
        var lines = await db.ClimateHardwareLines.AsNoTracking().Where(line => ids.Contains(line.OrderId)
            && db.ClimateHardwareOrders.Any(order => order.Id == line.OrderId && order.Revision == line.Revision))
            .OrderBy(line => line.Name).ThenBy(line => line.Sku).ToListAsync(ct);
        var items = lines.ToLookup(line => line.OrderId, Item);
        var result = new ClimateHardwarePage<ClimateHardwareOrderSummary>(orders.Select(order => new ClimateHardwareOrderSummary(order.Id,
            RecordCode.Format(order.Number, Prefix), order.Created, Situation(order), order.Total, order.Tracking, items[order.Id].ToArray())).ToArray(),
            await rows.CountAsync(ct), page, size);
        audit.Log(access.BranchId, "clima.loja_pedidos_listar");
        await db.SaveChangesAsync(ct);
        return result;
    }

    internal static IQueryable<ClimateHardwareOrder> Filter(IQueryable<ClimateHardwareOrder> rows, string? situation) => situation switch
    {
        null or "" => rows,
        Pending => rows.Where(order => order.Paid == null && order.Cancelled == null),
        Paid => rows.Where(order => order.Paid != null && order.Shipped == null && order.Cancelled == null),
        Shipped => rows.Where(order => order.Shipped != null && order.Delivered == null && order.Cancelled == null),
        Delivered => rows.Where(order => order.Delivered != null && order.Cancelled == null),
        Cancelled => rows.Where(order => order.Cancelled != null),
        _ => throw new InvalidData("Selecione uma situação válida.")
    };

    public async Task<ClimateHardwareOrderView> GetAsync(Guid id, CancellationToken ct)
    {
        RequireRead();
        var order = await FindAsync(id, ct);
        var history = await db.ClimateHardwareEvents.AsNoTracking().Where(entry => entry.OrderId == order.Id)
            .OrderByDescending(entry => entry.Created).ThenBy(entry => entry.Id).ToArrayAsync(ct);
        var result = View(order, await LinesAsync(order, ct), history);
        audit.Log(order.Id, "clima.loja_pedido_consultar");
        await db.SaveChangesAsync(ct);
        return result;
    }

    private Task<ClimateHardwareOrder> FindAsync(Guid id, CancellationToken ct) =>
        FindInAsync(LocalOrders.AsNoTracking(), id, ct);

    internal static async Task<ClimateHardwareOrder> FindInAsync(IQueryable<ClimateHardwareOrder> source, Guid id, CancellationToken ct) =>
        await source.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    internal static ClimateHardwareOrderView View(ClimateHardwareOrder row, IEnumerable<ClimateHardwareLine> lines,
        IEnumerable<ClimateHardwareEvent> entries) => new(row.Id, RecordCode.Format(row.Number, Prefix), row.Version, row.Created,
        Situation(row), row.Pending, row.Total, row.Carrier, row.Tracking, row.TrackingUrl,
        new(row.Recipient, row.PostalCode, row.Street, row.StreetNumber, row.Complement, row.District, row.City, row.State),
        lines.Select(Item).ToArray(), entries.Select(entry => new ClimateHardwareHistory(entry.Action,
            entry.Action is "Pagamento confirmado" or "Pedido enviado" or "Entrega registrada" or "Cancelado pela Tonni" or "Rastreio atualizado" ? "Equipe Tonni" : entry.Actor,
            entry.Created)).ToArray());

    private static ClimateHardwareItem Item(ClimateHardwareLine row) => new(row.OfferId, row.Sku, row.Name, row.Quantity, row.Amount);

    private async Task<ClimateHardwareLine[]> LinesAsync(ClimateHardwareOrder order, CancellationToken ct) =>
        await QueryLines(db, order).OrderBy(line => line.Name).ThenBy(line => line.Sku).ToArrayAsync(ct);

    internal static IQueryable<ClimateHardwareLine> QueryLines(TonniDb db, ClimateHardwareOrder order) =>
        db.ClimateHardwareLines.IgnoreQueryFilters().AsNoTracking().Where(line => line.OrderId == order.Id && line.CompanyId == order.CompanyId
            && line.BranchId == order.BranchId && line.Revision == order.Revision);

    public async Task<Guid> SaveAsync(Guid? id, ClimateHardwareInput input, CancellationToken ct)
    {
        RequireWrite();
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique o envio do pedido.");
        var address = CheckAddress(input.Address);
        var items = CheckItems(input.Items);
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { address, items })));
        await using var transaction = await BeginAsync(db, ct);
        await LockBuyerAsync(ct);
        var previous = await LockOrderAsync(db, access.CompanyId, access.BranchId, key, ct);
        if (id is null && previous is not null)
        {
            if (previous.CreationFingerprint == fingerprint) return key;
            throw new ConcurrentEdit("Este envio já foi usado para outro pedido.");
        }
        if (id.HasValue && previous is null) throw new MissingRecord();
        if (previous is not null)
        {
            CheckVersion(previous, input.Version);
            if (!previous.Pending) throw new ConcurrentEdit("Apenas pedidos aguardando pagamento podem ser editados.");
        }
        ClimateHardwareLine[] oldLines = previous is null ? [] : await LinesAsync(previous, ct);
        var held = oldLines.ToDictionary(line => line.OfferId, line => line.Quantity);
        var requested = items.ToDictionary(item => item.OfferId);
        var offers = await LockOffersAsync(db, held.Keys.Concat(requested.Keys), ct);
        foreach (var item in items)
        {
            var offer = offers[item.OfferId];
            var available = offer.Available + held.GetValueOrDefault(offer.Id);
            if (item.Amount != offer.Amount) throw new ConcurrentEdit("O preço de uma placa mudou. Confira o valor e revise o pedido.");
            if ((!offer.Published && item.Quantity > held.GetValueOrDefault(offer.Id)) || item.Quantity > available)
                throw new ConcurrentEdit("A quantidade pedida ultrapassa o estoque disponível ou a placa foi retirada da loja.");
        }
        foreach (var offer in offers.Values)
        {
            requested.TryGetValue(offer.Id, out var item);
            var balance = offer.Available + held.GetValueOrDefault(offer.Id) - (item?.Quantity ?? 0);
            if (balance == offer.Available) continue;
            offer.Available = balance;
            offer.Version++;
        }

        var order = previous;
        if (order is null)
        {
            var last = await LocalOrders.MaxAsync(row => (int?)row.Number, ct) ?? 0;
            if (last == ushort.MaxValue) throw new InvalidData("A sequência de pedidos desta filial atingiu o limite.");
            order = new ClimateHardwareOrder { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId,
                AuthorId = access.User.Id, Number = (ushort)(last + 1), Created = DateTimeOffset.UtcNow, CreationFingerprint = fingerprint };
            db.ClimateHardwareOrders.Add(order);
        }
        else
        {
            order.Revision++;
            order.Version++;
        }
        order.Recipient = address.Recipient!;
        order.PostalCode = address.PostalCode!;
        order.Street = address.Street!;
        order.StreetNumber = address.StreetNumber!;
        order.Complement = address.Complement!;
        order.District = address.District!;
        order.City = address.City!;
        order.State = address.State!;
        order.Total = items.Sum(item => item.Quantity * offers[item.OfferId].Amount);
        db.ClimateHardwareLines.AddRange(items.Select(item => new ClimateHardwareLine
        {
            CompanyId = order.CompanyId, BranchId = order.BranchId, OrderId = order.Id, OfferId = item.OfferId,
            Revision = order.Revision, Sku = offers[item.OfferId].Sku, Name = offers[item.OfferId].Name, Quantity = item.Quantity,
            Amount = offers[item.OfferId].Amount
        }));
        AddEvent(db, order, previous is null ? "Pedido criado" : "Pedido atualizado", access.User.Name);
        audit.Log(key, previous is null ? "clima.loja_pedido_criar" : "clima.loja_pedido_editar");
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException error) when (error.InnerException is MySqlException { Number: 1062 })
        { throw new ConcurrentEdit("O envio do pedido já está identificado. Atualize a tela para conferir."); }
        if (transaction is not null) await transaction.CommitAsync(ct);
        return key;
    }

    public async Task CancelAsync(Guid id, int version, CancellationToken ct)
    {
        RequireWrite();
        await using var transaction = await BeginAsync(db, ct);
        await LockBuyerAsync(ct);
        var order = await LockOrderAsync(db, access.CompanyId, access.BranchId, id, ct) ?? throw new MissingRecord();
        if (order.Cancelled.HasValue) return;
        CheckVersion(order, version);
        await CancelOrderAsync(db, order, "Cancelado pelo cliente", access.User.Name, ct);
        audit.Log(id, "clima.loja_pedido_cancelar");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    internal static async Task CancelOrderAsync(TonniDb db, ClimateHardwareOrder order, string action, string actor, CancellationToken ct)
    {
        if (!order.Pending) throw new ConcurrentEdit("Somente pedidos aguardando pagamento podem ser cancelados por esta operação.");
        var lines = await QueryLines(db, order).ToArrayAsync(ct);
        var offers = await LockOffersAsync(db, lines.Select(line => line.OfferId), ct);
        foreach (var line in lines)
        {
            var offer = offers[line.OfferId];
            offer.Available += line.Quantity;
            offer.Version++;
        }
        order.Cancelled = DateTimeOffset.UtcNow;
        order.Version++;
        AddEvent(db, order, action, actor);
    }

    private async Task LockBuyerAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var sql = $"SELECT * FROM `{db.Table("vinculo")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND account_id = {{2}} AND active = TRUE FOR SHARE";
        var rows = await db.Memberships.FromSqlRaw(sql, access.CompanyId.ToString("D"), access.BranchId.ToString("D"), access.User.Id.ToString("D"))
            .IgnoreQueryFilters().AsNoTracking().ToArrayAsync(ct);
        var member = rows.SingleOrDefault();
        if (member is null) throw new AccessDenied();
        var unit = new AllowedUnit(member.CompanyId, "", member.BranchId, "", member.Role, member.Permissions, false);
        if (!ClimatePermissions.CanManageFinance(unit) || !unit.Can(Permission.Operations)) throw new AccessDenied();
    }

    internal static async Task<ClimateHardwareOrder?> LockOrderAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("loja_placa_pedido")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND id = {{2}} FOR UPDATE";
        var rows = await db.ClimateHardwareOrders.FromSqlRaw(sql, company.ToString("D"), branch.ToString("D"), id.ToString("D"))
            .IgnoreQueryFilters().ToArrayAsync(ct);
        return rows.SingleOrDefault();
    }

    internal static async Task<Dictionary<Guid, ClimateHardwareOffer>> LockOffersAsync(TonniDb db, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var result = new Dictionary<Guid, ClimateHardwareOffer>();
        var sql = $"SELECT * FROM `{db.Table("loja_placa_oferta")}` WHERE id = {{0}} FOR UPDATE";
        foreach (var id in ids.Distinct().Order())
        {
            var rows = await db.ClimateHardwareOffers.FromSqlRaw(sql, id.ToString("D")).ToArrayAsync(ct);
            result.Add(id, rows.SingleOrDefault() ?? throw new InvalidData("Uma placa selecionada está indisponível."));
        }
        return result;
    }

    internal static async Task<IDbContextTransaction?> BeginAsync(TonniDb db, CancellationToken ct) =>
        db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;

    internal static void CheckVersion(ClimateHardwareOrder order, int version)
    {
        if (order.Version != version) throw new ConcurrentEdit();
    }

    internal static void AddEvent(TonniDb db, ClimateHardwareOrder order, string action, string actor) => db.ClimateHardwareEvents.Add(new()
    {
        CompanyId = order.CompanyId, BranchId = order.BranchId, OrderId = order.Id, Created = DateTimeOffset.UtcNow, Action = action, Actor = actor
    });

    private static ClimateHardwareSelection[] CheckItems(IReadOnlyList<ClimateHardwareSelection>? items)
    {
        if (items is null || items.Count is < 1 or > 20 || items.Any(item => item is null || item.OfferId == Guid.Empty ||
            item.Quantity is < 1 or > 99 || item.Amount <= 0) || items.Select(item => item.OfferId).Distinct().Count() != items.Count)
            throw new InvalidData("Informe uma quantidade de 1 a 99 para cada placa e use até 20 produtos diferentes.");
        return items.OrderBy(item => item.OfferId).ToArray();
    }

    private static ClimateHardwareAddress CheckAddress(ClimateHardwareAddress? input)
    {
        if (input is null) throw new InvalidData("Preencha o endereço de entrega.");
        var postal = CompanyService.Text(input.PostalCode, "CEP", 9);
        if (postal.Length == 9 && postal[5] == '-') postal = postal.Remove(5, 1);
        if (postal.Length != 8 || !postal.All(char.IsAsciiDigit)) throw new InvalidData("Informe um CEP com oito dígitos.");
        var state = CompanyService.Text(input.State, "UF", 2).ToUpperInvariant();
        if (!States.Contains(state, StringComparer.Ordinal)) throw new InvalidData("Informe uma UF brasileira válida.");
        return new(AppearanceService.SingleLine(input.Recipient, "Destinatário", 150, true), postal,
            AppearanceService.SingleLine(input.Street, "Logradouro", 150, true),
            AppearanceService.SingleLine(input.StreetNumber, "Número", 24, true),
            AppearanceService.SingleLine(input.Complement, "Complemento", 100, false),
            AppearanceService.SingleLine(input.District, "Bairro", 100, true),
            AppearanceService.SingleLine(input.City, "Cidade", 100, true), state);
    }
}
