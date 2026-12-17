using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Infrastructure;
using Tonni.Modules;
using static Tonni.Application.ClimateHardwareOrders;

namespace Tonni.Application;

public sealed record ClimateHardwareOfferInput(string? Sku, string? Name, string? Description, decimal Amount,
    int Available, bool Published, int Version);
public sealed record ClimateHardwareSettlement(string? Reference, decimal Amount);
public sealed record ClimateHardwareShipment(string? Carrier, string? Tracking, string? TrackingUrl);
public sealed record ClimateHardwareFulfillmentSummary(Guid Company, Guid Branch, Guid Order, string Code, string Situation,
    decimal Total, int Version, DateTimeOffset Created);
public sealed record ClimateHardwareFulfillmentDetail(Guid Company, Guid Branch, ClimateHardwareOrderView Order);

public sealed class ClimateHardwareFulfillment(TonniDb db)
{
    public async Task<IReadOnlyList<ClimateHardwareProduct>> OffersAsync(CancellationToken ct)
    {
        EnsureProduct(db);
        var records = await db.ClimateHardwareOffers.AsNoTracking().OrderBy(offer => offer.Sku).ToArrayAsync(ct);
        return records.Select(Product).ToArray();
    }

    public async Task<IReadOnlyList<ClimateHardwareOfferRevision>> HistoryAsync(Guid offer, CancellationToken ct)
    {
        EnsureProduct(db);
        if (!await db.ClimateHardwareOffers.AsNoTracking().AnyAsync(row => row.Id == offer, ct)) throw new MissingRecord();
        return await db.ClimateHardwareOfferRevisions.AsNoTracking().Where(row => row.OfferId == offer)
            .OrderByDescending(row => row.Version).ToArrayAsync(ct);
    }

    public async Task<ClimateHardwareProduct> PublishAsync(ClimateHardwareOfferInput input, string actor, CancellationToken ct)
    {
        EnsureProduct(db);
        var label = Actor(actor);
        var sku = CompanyService.Text(input.Sku, "Código do produto", 40).ToUpperInvariant();
        var name = AppearanceService.SingleLine(input.Name, "Nome do produto", 120, true);
        var description = CompanyService.Text(input.Description, "Descrição", 600, false);
        if (!sku.All(character => char.IsAsciiLetterOrDigit(character) || character == '-') ||
            input.Amount <= 0 || input.Amount > 1_000_000m || input.Amount != decimal.Round(input.Amount, 2) ||
            input.Available is < 0 or > 1_000_000)
            throw new InvalidData("Confira o código, o valor unitário e o estoque disponível.");
        await using var transaction = await BeginAsync(db, ct);
        var sql = $"SELECT * FROM `{db.Table("loja_placa_oferta")}` WHERE sku = {{0}} FOR UPDATE";
        var offers = await db.ClimateHardwareOffers.FromSqlRaw(sql, sku).ToArrayAsync(ct);
        var offer = offers.SingleOrDefault();
        if ((offer?.Version ?? 0) != input.Version) throw new ConcurrentEdit("Confira a versão e o saldo atual da oferta.");
        if (offer is null)
        {
            offer = new ClimateHardwareOffer { Sku = sku };
            db.ClimateHardwareOffers.Add(offer);
        }
        else offer.Version++;
        offer.Name = name;
        offer.Description = description;
        offer.Amount = input.Amount;
        offer.Available = input.Available;
        offer.Published = input.Published;
        db.ClimateHardwareOfferRevisions.Add(new ClimateHardwareOfferRevision
        {
            OfferId = offer.Id, Version = offer.Version, Name = offer.Name, Description = offer.Description,
            Amount = offer.Amount, Available = offer.Available, Published = offer.Published, Actor = label, Created = DateTimeOffset.UtcNow
        });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException error) when (Duplicate(error)) { throw new ConcurrentEdit("O código já pertence a uma oferta."); }
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Product(offer);
    }

    public async Task<ClimateHardwarePage<ClimateHardwareFulfillmentSummary>> QueueAsync(Guid? company, string? situation, int page, CancellationToken ct)
    {
        EnsureProduct(db);
        var rows = db.ClimateHardwareOrders.IgnoreQueryFilters().AsNoTracking();
        if (company is Guid scope) rows = rows.Where(row => row.CompanyId == scope);
        rows = Filter(rows, situation);
        page = Math.Clamp(page, 1, 10000);
        const int size = 50;
        var batch = await rows.OrderByDescending(row => row.Created).ThenBy(row => row.Id).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        return new(batch.Select(row => new ClimateHardwareFulfillmentSummary(row.CompanyId, row.BranchId, row.Id,
            RecordCode.Format(row.Number, Prefix), Situation(row), row.Total, row.Version, row.Created)).ToArray(), await rows.CountAsync(ct), page, size);
    }

    public async Task<ClimateHardwareFulfillmentDetail> GetAsync(Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        EnsureProduct(db);
        var order = await FindInAsync(db.ClimateHardwareOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.CompanyId == company && row.BranchId == branch), id, ct);
        var lines = await QueryLines(db, order).OrderBy(line => line.Name).ThenBy(line => line.Sku).ToArrayAsync(ct);
        var history = await db.ClimateHardwareEvents.IgnoreQueryFilters().AsNoTracking().Where(entry =>
            entry.OrderId == id && entry.CompanyId == company && entry.BranchId == branch)
            .OrderByDescending(entry => entry.Created).ThenBy(entry => entry.Id).ToArrayAsync(ct);
        return new(company, branch, View(order, lines, history));
    }

    public Task<int> ConfirmAsync(Guid company, Guid branch, Guid id, int version, ClimateHardwareSettlement payment, string actor, CancellationToken ct) =>
        ChangeAsync(company, branch, id, version, actor, async order =>
        {
            var reference = AppearanceService.SingleLine(payment.Reference, "Referência do pagamento", 100, true).ToUpperInvariant();
            if (order.Paid.HasValue && order.PaymentReference == reference && order.Total == payment.Amount) return null;
            CheckVersion(order, version);
            if (!order.Pending) throw new ConcurrentEdit("O pedido já foi atualizado.");
            if (payment.Amount != order.Total) throw new InvalidData("Confira o valor integral do pagamento recebido.");
            if (await db.ClimateHardwareOrders.IgnoreQueryFilters().AnyAsync(row => row.PaymentReference == reference, ct))
                throw new ConcurrentEdit("Essa referência já foi usada para um pedido.");
            order.Paid = DateTimeOffset.UtcNow;
            order.PaymentReference = reference;
            return "Pagamento confirmado";
        }, ct);

    public Task<int> ShipAsync(Guid company, Guid branch, Guid id, int version, ClimateHardwareShipment shipment, string actor, CancellationToken ct) =>
        ChangeAsync(company, branch, id, version, actor, order =>
        {
            var carrier = AppearanceService.SingleLine(shipment.Carrier, "Transportadora", 100, true);
            var tracking = AppearanceService.SingleLine(shipment.Tracking, "Código de rastreio", 80, true);
            var url = AppearanceService.SingleLine(shipment.TrackingUrl, "Endereço de rastreio", 512, false);
            if (url.Length > 0 && (!Uri.TryCreate(url, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps ||
                address.Host.Length == 0 || address.UserInfo.Length > 0))
                throw new InvalidData("O endereço do rastreio deve usar HTTPS.");
            string? link = url.Length == 0 ? null : url;
            if (order.Shipped.HasValue && order.Carrier == carrier && order.Tracking == tracking && order.TrackingUrl == link)
                return Task.FromResult<string?>(null);
            CheckVersion(order, version);
            if (order.Paid is null || order.Cancelled.HasValue || order.Delivered.HasValue)
                throw new ConcurrentEdit("O envio exige pagamento confirmado e pedido ainda aberto.");
            var action = order.Shipped.HasValue ? "Rastreio atualizado" : "Pedido enviado";
            order.Shipped ??= DateTimeOffset.UtcNow;
            order.Carrier = carrier;
            order.Tracking = tracking;
            order.TrackingUrl = link;
            return Task.FromResult<string?>(action);
        }, ct);

    public Task<int> DeliverAsync(Guid company, Guid branch, Guid id, int version, string actor, CancellationToken ct) =>
        ChangeAsync(company, branch, id, version, actor, order =>
        {
            if (order.Delivered.HasValue) return Task.FromResult<string?>(null);
            CheckVersion(order, version);
            if (order.Shipped is null || order.Cancelled.HasValue) throw new ConcurrentEdit("Registre o envio antes da entrega.");
            order.Delivered = DateTimeOffset.UtcNow;
            return Task.FromResult<string?>("Entrega registrada");
        }, ct);

    public async Task CancelAsync(Guid company, Guid branch, Guid id, int version, string actor, CancellationToken ct)
    {
        EnsureProduct(db);
        var label = Actor(actor);
        await using var transaction = await BeginAsync(db, ct);
        var order = await OpenAsync(company, branch, id, ct);
        if (order.Cancelled.HasValue) return;
        CheckVersion(order, version);
        await CancelOrderAsync(db, order, "Cancelado pela Tonni", label, ct);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    private async Task<int> ChangeAsync(Guid company, Guid branch, Guid id, int version, string actor,
        Func<ClimateHardwareOrder, Task<string?>> change, CancellationToken ct)
    {
        EnsureProduct(db);
        var label = Actor(actor);
        if (version < 1) throw new InvalidData("Informe a versão do pedido.");
        await using var transaction = await BeginAsync(db, ct);
        var order = await OpenAsync(company, branch, id, ct);
        var action = await change(order);
        if (action is null) return order.Version;
        order.Version++;
        AddEvent(db, order, action, label);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException error) when (Duplicate(error)) { throw new ConcurrentEdit("A referência do pagamento já foi usada."); }
        if (transaction is not null) await transaction.CommitAsync(ct);
        return order.Version;
    }

    private async Task<ClimateHardwareOrder> OpenAsync(Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, company, branch, ct, shared: true)) throw new MissingRecord();
        return await LockOrderAsync(db, company, branch, id, ct) ?? throw new MissingRecord();
    }

    private static string Actor(string actor) => AppearanceService.SingleLine(actor, "Operador Tonni", 150, true);
    private static bool Duplicate(DbUpdateException error) => error.InnerException is MySqlException { Number: 1062 };
}
