using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class FiscalDocuments
{
    private IQueryable<WorkshopCounterSale> WorkshopSales => Local(db.WorkshopCounterSales).AsNoTracking()
        .Where(row => row.Posted != null && row.Cancelled == null);

    private IQueryable<WorkshopReceivable> WorkshopCharges
    {
        get
        {
            var bills = Local(db.WorkEvents).Where(row => row.Stage == "cobranca" && !row.Held);
            return Local(db.WorkshopReceivables).AsNoTracking().Where(row => row.CancelledAt == null && row.Amount > 0
                && bills.Any(bill => bill.Id == row.BillingEventId && bill.OrderId == row.OrderId));
        }
    }

    public Task<IReadOnlyDictionary<Guid, Guid>> WorkshopAgendaChargesAsync(IEnumerable<ExtinguisherAppointmentRow> appointments, CancellationToken ct) =>
        WorkshopChargesForCompletedOrdersAsync(appointments.Where(row => row.CanOpenOrder && row.Completed && row.Appointment.Cancelled is null)
            .Select(row => row.Appointment.OrderId).OfType<Guid>(), ct);

    public async Task<IReadOnlyDictionary<Guid, Guid>> WorkshopChargesForCompletedOrdersAsync(IEnumerable<Guid> orders, CancellationToken ct)
    {
        if (!IsWorkshop || !CanManage(access.Unit)) return new Dictionary<Guid, Guid>();
        var ids = orders.Distinct().ToArray();
        if (ids.Length == 0) return new Dictionary<Guid, Guid>();
        var matched = await WorkshopCharges.Where(row => row.OrderId.HasValue && ids.Contains(row.OrderId.Value))
            .Select(row => new { row.OrderId, row.Id }).ToArrayAsync(ct);
        return matched.ToDictionary(row => row.OrderId!.Value, row => row.Id);
    }

    private async Task<IReadOnlyList<FiscalSource>> WorkshopSourcesAsync(string term, string? selected, CancellationToken ct)
    {
        var sales = WorkshopSales;
        var charges = WorkshopCharges;
        var items = Local(db.WorkshopCounterItems);
        var orders = Local(db.Orders);
        if (term.Length > 0)
        {
            var saleCode = WorkshopCounter.SearchCode(term).GetValueOrDefault();
            var chargeCode = RecordCode.Parse(term, WorkshopReceivables.Prefix).GetValueOrDefault();
            var orderCode = RecordCode.Parse(term, RecordCode.OrderPrefix).GetValueOrDefault();
            sales = sales.Where(row => row.SequenceNumber == saleCode || row.Client.Contains(term) || row.Reference.Contains(term)
                || items.Any(item => item.SaleId == row.Id && (item.MaterialCode.Contains(term) || item.Description.Contains(term))));
            charges = charges.Where(row => row.SequenceNumber == chargeCode || row.ClientName.Contains(term) || row.Description.Contains(term)
                || orders.Any(order => order.Id == row.OrderId && order.SequenceNumber == orderCode));
        }
        var saleChoices = await sales.OrderByDescending(row => row.SequenceNumber).Take(20).Select(row => new
        {
            row.Id, row.SequenceNumber, row.Client, HasGoods = items.Any(item => item.SaleId == row.Id && item.MaterialId != null)
        }).ToArrayAsync(ct);
        var chargeChoices = await charges.OrderByDescending(row => row.SequenceNumber).Take(20)
            .Select(row => new { row.Id, row.SequenceNumber, row.ClientName }).ToArrayAsync(ct);
        List<FiscalSource> result =
        [
            .. saleChoices.Select(row => new FiscalSource(Key(SaleSource, row.Id), WorkshopCounter.Code(row.SequenceNumber), row.Client,
                SaleSource, row.HasGoods ? Goods : Services)),
            .. chargeChoices.Select(row => Choice(BillingSource, row.Id, row.SequenceNumber, WorkshopReceivables.Prefix, row.ClientName)
                with { DocumentKind = Services })
        ];
        if (!TryKey(selected, out var kind, out var id) || result.Any(item => item.Key == selected)) return result;
        if (kind == SaleSource && await WorkshopSales.SingleOrDefaultAsync(row => row.Id == id, ct) is { } sale)
        {
            var hasGoods = await items.AnyAsync(row => row.SaleId == id && row.MaterialId != null, ct);
            result.Insert(0, new(Key(kind, id), WorkshopCounter.Code(sale.SequenceNumber), sale.Client, kind, hasGoods ? Goods : Services));
        }
        else if (kind == BillingSource && await WorkshopCharges.SingleOrDefaultAsync(row => row.Id == id, ct) is { } bill)
            result.Insert(0, Choice(kind, id, bill.SequenceNumber, WorkshopReceivables.Prefix, bill.ClientName) with { DocumentKind = Services });
        return result;
    }

    private Task<FiscalItem> ResolveWorkshopAsync(string source, Guid id, string kind, CancellationToken ct) => source switch
    {
        SaleSource => FromWorkshopSaleAsync(id, kind, ct),
        BillingSource when kind == Services => FromWorkshopChargeAsync(id, ct),
        BillingSource => throw new InvalidData("A cobrança por ordem é uma origem de serviços."),
        _ => throw new InvalidData("Selecione uma venda confirmada ou uma cobrança por ordem nesta filial.")
    };

    private async Task<FiscalItem> FromWorkshopSaleAsync(Guid id, string kind, CancellationToken ct)
    {
        var sale = await Local(db.WorkshopCounterSales).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (sale.Cancelled.HasValue || sale.SaleDay is not DateOnly day)
            throw new InvalidData("A venda de origem precisa estar confirmada e ativa.");
        var lines = await Local(db.WorkshopCounterItems).AsNoTracking().Where(row => row.SaleId == id).OrderBy(row => row.Number).ToArrayAsync(ct);
        if (lines.Sum(row => row.Total) != sale.Subtotal || sale.Subtotal <= 0 || sale.Total != sale.Subtotal - sale.Discount)
            throw new InvalidData("Confira os totais da venda antes de preparar o documento.");
        var products = lines.Where(row => row.MaterialId.HasValue).Sum(row => row.Total);
        var productDiscount = WorkshopCounter.ProductDiscount(sale.Discount, sale.Subtotal, products);
        var isGoods = kind == Goods;
        var entries = lines.Where(row => row.MaterialId.HasValue == isGoods).Select(row => new FiscalLine(
            isGoods ? $"{row.MaterialCode} · {row.Description}" : row.Description, row.Quantity, row.UnitPrice, row.Total)).ToArray();
        if (entries.Length == 0)
            throw new InvalidData(isGoods ? "A venda não contém produtos para NF-e." : "A venda não contém serviços para NFS-e.");
        var discount = isGoods ? productDiscount : sale.Discount - productDiscount;
        var total = entries.Sum(row => row.Total) - discount;
        var identifier = sale.ClientUnitId is Guid client ? (await CustomerAsync(client, ct)).TaxId : null;
        return new(Key(SaleSource, id), WorkshopCounter.Code(sale.SequenceNumber), day, sale.Client, identifier,
            isGoods ? "Produtos de balcão" : "Serviços de balcão", 1, total, 0, total, null, null, entries, discount);
    }

    private async Task<FiscalItem> FromWorkshopChargeAsync(Guid id, CancellationToken ct)
    {
        var bill = await WorkshopCharges.SingleOrDefaultAsync(row => row.Id == id, ct);
        if (bill is null)
        {
            if (!await Local(db.WorkshopReceivables).AnyAsync(row => row.Id == id, ct)) throw new MissingRecord();
            throw new InvalidData("Confira se a cobrança está ativa e se foi gerada pela ordem de serviço.");
        }
        var customer = await CustomerAsync(bill.ClientUnitId, ct);
        return new(Key(BillingSource, id), RecordCode.Format(bill.SequenceNumber, WorkshopReceivables.Prefix), bill.IssuedOn,
            bill.ClientName, customer.TaxId, bill.Description, 1, bill.Amount, 0, bill.Amount, null, null,
            [new(bill.Description, 1, bill.Amount, bill.Amount)], 0);
    }
}
