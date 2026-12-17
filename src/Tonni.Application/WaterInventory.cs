using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterStockChoice(Guid Id, string Code, string Name, int Balance, bool Active);
public sealed record WaterMovementRow(WaterStockMovement Movement, string ProductCode, string ProductName, string Actor,
    string? OrderCode, string? PurchaseCode, CounterSaleReference? CounterSale = null)
{
    public string Code => RecordCode.Format(Movement.SequenceNumber, WaterInventory.Prefix);
}
public sealed record WaterMovementPage(IReadOnlyList<WaterMovementRow> Items, bool More);
public sealed record WaterMovementFilter(Guid? Product, Guid? Order, Guid? Purchase, Guid? Id, string? Kind, DateOnly? From, DateOnly? To, string? Search);
public sealed record WaterAdjustmentInput(Guid Operation, Guid ProductId, string? Direction, int Quantity, DateOnly Day, string? Reason,
    string? Confirmation = null);
public sealed record WaterAdjustmentPreview(int Before, int After, int Delta, string Signature);

public sealed class WaterInventory(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Prefix = "ME";
    public const string Opening = "Saldo inicial";
    public const string Purchase = "Compra";
    public const string Separation = "Separação";
    public const string Delivery = "Entrega";
    public const string Return = "Devolução";
    public const string Adjustment = "Ajuste";
    public const string CounterSale = "Venda de balcão";
    public const string CounterReturn = "Devolução de balcão";
    public const string Increase = "Entrada";
    public const string Decrease = "Saída";
    public const int PageSize = 25;
    public static IReadOnlyList<string> Kinds { get; } = [Purchase, Separation, Delivery, Return, Adjustment, Opening, CounterSale, CounterReturn];
    public bool MayAdjust => access.Unit.Administrator && access.Unit.Can(Permission.Operations);
    public bool MayReadPurchases => access.Unit.Can(Permission.Finance);

    internal IQueryable<T> Local<T>(IQueryable<T> set) where T : class, IBranchRecord =>
        set.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private IQueryable<WorkOrder> VisibleOrders => Local(db.Orders).Where(row => access.Unit.Administrator || row.AssignedId == access.User.Id);

    public void Require(bool manage = false)
    {
        if (product.Slug != "agua-e-gas") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    internal async Task LockAsync(CancellationToken ct)
    {
        Require(manage: true);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    public async Task<IReadOnlyList<WaterStockChoice>> ProductsAsync(bool activeOnly, CancellationToken ct)
    {
        Require();
        return await Local(db.Stock).AsNoTracking().Where(row => !activeOnly || row.Active).OrderBy(row => row.Code)
            .Select(row => new WaterStockChoice(row.Id, row.Code, row.Name, row.Balance, row.Active)).ToListAsync(ct);
    }

    public async Task<WaterMovementPage> ListAsync(WaterMovementFilter filter, int page, CancellationToken ct)
    {
        Require();
        if (filter.From > filter.To) throw new InvalidData("Informe um período válido.");
        if (!string.IsNullOrWhiteSpace(filter.Kind) && !Kinds.Contains(filter.Kind))
            throw new InvalidData("Selecione um tipo de movimento válido.");
        if (filter.Order is Guid orderId && !await VisibleOrders.AnyAsync(row => row.Id == orderId, ct)) throw new MissingRecord();
        if (filter.Purchase is Guid purchaseId)
        {
            access.Require(Permission.Finance);
            if (!await Local(db.WaterPurchases).AnyAsync(row => row.Id == purchaseId, ct)) throw new MissingRecord();
        }
        var entries = Local(db.WaterMovements).AsNoTracking().Where(item => item.OrderId == null || VisibleOrders.Any(row => row.Id == item.OrderId));
        if (filter.Id.HasValue) entries = entries.Where(row => row.Id == filter.Id.Value);
        if (filter.Product.HasValue) entries = entries.Where(row => row.ProductId == filter.Product.Value);
        if (filter.Order.HasValue) entries = entries.Where(row => row.OrderId == filter.Order.Value);
        if (filter.Purchase.HasValue) entries = entries.Where(row => row.PurchaseId == filter.Purchase.Value);
        if (filter.From.HasValue) entries = entries.Where(row => row.Day >= filter.From.Value);
        if (filter.To.HasValue) entries = entries.Where(row => row.Day <= filter.To.Value);
        if (!string.IsNullOrWhiteSpace(filter.Kind)) entries = entries.Where(row => row.Kind == filter.Kind);

        var query = from item in entries
                    join stock in Local(db.Stock).AsNoTracking() on item.ProductId equals stock.Id
                    join order in VisibleOrders.AsNoTracking() on item.OrderId equals order.Id into orders
                    from order in orders.DefaultIfEmpty()
                    join purchase in Local(db.WaterPurchases).AsNoTracking() on item.PurchaseId equals purchase.Id into purchases
                    from purchase in purchases.DefaultIfEmpty()
                    join actor in db.Accounts.AsNoTracking() on item.ActorId equals actor.Id into authors
                    from actor in authors.DefaultIfEmpty()
                    select new { item, stock, order, purchase, actor };
        var search = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (search.Length > 0)
        {
            var number = RecordCode.Parse(search, Prefix).GetValueOrDefault();
            var orderNumber = RecordCode.Parse(search, RecordCode.OrderPrefix).GetValueOrDefault();
            var purchaseNumber = MayReadPurchases ? RecordCode.Parse(search, WaterPurchasing.Prefix).GetValueOrDefault() : (ushort)0;
            query = query.Where(row => row.item.SequenceNumber == number || row.stock.Code.Contains(search) || row.stock.Name.Contains(search)
                || row.order != null && row.order.SequenceNumber == orderNumber || row.purchase != null && row.purchase.SequenceNumber == purchaseNumber);
        }
        var records = await query.OrderByDescending(row => row.item.Day).ThenByDescending(row => row.item.Recorded)
            .ThenByDescending(row => row.item.Kind == Return).ThenByDescending(row => row.item.SequenceNumber)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToListAsync(ct);
        var canSeePurchases = MayReadPurchases;
        var counterMoves = records.Where(row => row.item.Kind is CounterSale or CounterReturn).Select(row => row.item.Id).ToArray();
        var counterLinks = canSeePurchases && counterMoves.Length > 0 ? await CounterLinksAsync(counterMoves, ct) : [];
        return new(records.Take(PageSize).Select(row =>
        {
            if (!canSeePurchases) row.item.PurchaseId = null;
            return new WaterMovementRow(row.item, row.stock.Code, row.stock.Name, row.actor?.Name ?? "Migração",
                row.order?.Number, canSeePurchases && row.purchase is { } purchase ? RecordCode.Format(purchase.SequenceNumber, WaterPurchasing.Prefix) : null,
                counterLinks.GetValueOrDefault(row.item.Id));
        }).ToArray(), records.Count > PageSize);
    }

    private async Task<Dictionary<Guid, CounterSaleReference>> CounterLinksAsync(Guid[] movements, CancellationToken ct)
    {
        var sales = await Local(db.WaterCounterSales).AsNoTracking().Where(row => access.Unit.Administrator || row.ActorId == access.User.Id)
            .Where(row => movements.Contains(row.StockMovementId) || row.ReturnMovementId != null && movements.Contains(row.ReturnMovementId.Value))
            .Select(row => new { row.Id, row.SequenceNumber, row.StockMovementId, row.ReturnMovementId }).ToListAsync(ct);
        var references = new Dictionary<Guid, CounterSaleReference>();
        foreach (var row in sales)
        {
            var link = new CounterSaleReference(row.Id, WaterCounterSales.Code(row.SequenceNumber));
            references[row.StockMovementId] = link;
            if (row.ReturnMovementId is Guid returned) references[returned] = link;
        }
        return references;
    }

    public async Task<WaterMovementRow> GetAsync(Guid id, CancellationToken ct) =>
        (await ListAsync(new(null, null, null, id, null, null, null, null), 1, ct)).Items.SingleOrDefault() ?? throw new MissingRecord();

    public async Task<WaterAdjustmentPreview> PreviewAsync(WaterAdjustmentInput input, CancellationToken ct)
    {
        Require(manage: true);
        var stock = await FindActiveStockAsync(input.ProductId, ct);
        return Prepare(input, stock);
    }

    public async Task<Guid> AdjustAsync(WaterAdjustmentInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var (delta, note) = AdjustmentValues(input);
        var recorded = await Local(db.WaterMovements).AsNoTracking()
            .SingleOrDefaultAsync(row => row.ActorId == access.User.Id && row.OperationId == input.Operation, ct);
        if (recorded is not null)
        {
            if (recorded.ProductId != input.ProductId || recorded.Delta != delta || recorded.Day != input.Day || recorded.Note != note)
                throw new ConcurrentEdit("Identificador já usado em outro ajuste de estoque.");
            return recorded.Id;
        }
        var stock = await FindActiveStockAsync(input.ProductId, ct);
        var preview = Prepare(input, stock);
        if (string.IsNullOrWhiteSpace(input.Confirmation)) throw new InvalidData("Calcule a prévia antes de confirmar o ajuste.");
        if (input.Confirmation != preview.Signature) throw new ConcurrentEdit("O saldo ou os dados mudaram. Calcule uma nova prévia.");
        var change = Apply(db, stock, Adjustment, input.Quantity, delta, access.User.Id, note, input.Day);
        change.OperationId = input.Operation;
        audit.Log(change.Id, "agua.estoque_ajustar");
        await db.SaveChangesAsync(ct);
        return change.Id;
    }

    internal async Task<StockItem> FindActiveStockAsync(Guid id, CancellationToken ct) =>
        await Local(db.Stock).SingleOrDefaultAsync(row => row.Id == id && row.Active, ct)
        ?? throw new InvalidData("Selecione um produto ativo da filial.");

    private static WaterAdjustmentPreview Prepare(WaterAdjustmentInput input, StockItem stock)
    {
        var (delta, note) = AdjustmentValues(input);
        var after = BalanceAfter(stock.Balance, delta);
        var signature = AccessService.Hash(JsonSerializer.Serialize(new { stock.Id, stock.Version, stock.Balance, input.Operation, input.Day, Note = note, Delta = delta }));
        return new(stock.Balance, after, delta, signature);
    }

    private static (int Delta, string Note) AdjustmentValues(WaterAdjustmentInput input)
    {
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique o ajuste de estoque.");
        if (input.Quantity <= 0) throw new InvalidData("Informe uma quantidade positiva.");
        if (input.Day.Year < 1000 || input.Day > WaterPricing.Today) throw new InvalidData("Informe uma data de ajuste até hoje.");
        var delta = input.Direction switch
        {
            Increase => input.Quantity,
            Decrease => -input.Quantity,
            _ => throw new InvalidData("Escolha entrada ou saída de estoque.")
        };
        return (delta, CompanyService.Text(input.Reason, "Motivo", 300));
    }

    internal static int BalanceAfter(int before, int delta)
    {
        var after = (long)before + delta;
        if (after < 0) throw new InvalidData("O movimento ultrapassa o saldo disponível.");
        if (after > int.MaxValue) throw new InvalidData("O movimento ultrapassa o saldo máximo aceito.");
        return (int)after;
    }

    internal static WaterStockMovement Apply(TonniDb db, StockItem stock, string kind, int quantity, int delta, Guid actor, string note = "",
        DateOnly? day = null, Guid? order = null, Guid? step = null, Guid? purchase = null)
    {
        var now = DateTimeOffset.UtcNow;
        var entry = new WaterStockMovement { CompanyId = stock.CompanyId, BranchId = stock.BranchId, ProductId = stock.Id, Kind = kind,
            Quantity = quantity, Delta = delta, Before = stock.Balance, After = BalanceAfter(stock.Balance, delta), Note = note,
            Day = day ?? ClimateAgenda.LocalDay(now), Recorded = now, ActorId = actor, OrderId = order, EventId = step, PurchaseId = purchase };
        if (delta != 0)
        {
            stock.Balance = entry.After;
            stock.Version++;
        }
        db.WaterMovements.Add(entry);
        return entry;
    }
}
