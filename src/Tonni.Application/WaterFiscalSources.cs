using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record FiscalSource(string Key, string Code, string Label, string Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DocumentKind = null);
public sealed record FiscalLine(string Description, decimal Quantity, decimal UnitPrice, decimal Total);
public sealed record FiscalItem(string Source, string SourceCode, DateOnly Date, string Client, string? ClientTaxId, string Product,
    int Quantity, decimal UnitPrice, decimal DeliveryFee, decimal Total, string? DeliveryAddress, DateOnly? Period,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<FiscalLine>? Lines = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Discount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ClimateBillId = null);

public sealed partial class FiscalDocuments
{
    public const string OrderSource = "pedido";
    public const string SaleSource = "balcao";
    public const string SupplySource = "contrato";
    public const string BillingSource = "cobranca";
    public const string Goods = "NF-e de produto";
    public const string Services = "NFS-e";

    public async Task<IReadOnlyList<FiscalSource>> SourcesAsync(string? search, string? selected, CancellationToken ct)
    {
        RequireIssue();
        var term = CompanyService.Text(search, "Busca de origem", 100, false);
        return IsClimate ? await ClimateSourcesAsync(term, selected, ct)
            : IsWorkshop ? await WorkshopSourcesAsync(term, selected, ct) : await WaterSourcesAsync(term, selected, ct);
    }

    private async Task<IReadOnlyList<FiscalSource>> WaterSourcesAsync(string term, string? selected, CancellationToken ct)
    {
        var deliveries = Local(db.WorkEvents).Where(row => row.Stage == "entregas" && !row.Held);
        var orders = Local(db.Orders).AsNoTracking().Where(row => !row.Archived && deliveries.Any(entry => entry.OrderId == row.Id));
        var sales = Local(db.WaterCounterSales).AsNoTracking().Where(row => row.Cancelled == null);
        var recurring = Local(db.WaterSupplyCharges);
        var charges = Local(db.WorkshopReceivables).AsNoTracking().Where(row => row.CancelledAt == null
            && recurring.Any(charge => charge.ReceivableId == row.Id));
        if (term.Length > 0)
        {
            var orderCode = RecordCode.Parse(term, RecordCode.OrderPrefix).GetValueOrDefault();
            var saleCode = RecordCode.Parse(term, WaterCounterSales.Prefix).GetValueOrDefault();
            var chargeCode = RecordCode.Parse(term, WorkshopReceivables.Prefix).GetValueOrDefault();
            orders = orders.Where(row => row.SequenceNumber == orderCode || row.Title.Contains(term));
            sales = sales.Where(row => row.SequenceNumber == saleCode || row.ClientName.Contains(term) || row.ProductName.Contains(term));
            charges = charges.Where(row => row.SequenceNumber == chargeCode || row.ClientName.Contains(term) || row.Reference.Contains(term));
        }
        var orderChoices = await orders.OrderByDescending(row => row.SequenceNumber).Take(20).Select(row => new { row.Id, row.SequenceNumber, row.Title }).ToArrayAsync(ct);
        var saleChoices = await sales.OrderByDescending(row => row.SequenceNumber).Take(20).Select(row => new { row.Id, row.SequenceNumber, row.ClientName }).ToArrayAsync(ct);
        var chargeChoices = await charges.OrderByDescending(row => row.SequenceNumber).Take(20).Select(row => new { row.Id, row.SequenceNumber, row.ClientName }).ToArrayAsync(ct);
        List<FiscalSource> result = [
            .. orderChoices.Select(row => Choice(OrderSource, row.Id, row.SequenceNumber, RecordCode.OrderPrefix, row.Title)),
            .. saleChoices.Select(row => Choice(SaleSource, row.Id, row.SequenceNumber, WaterCounterSales.Prefix, row.ClientName)),
            .. chargeChoices.Select(row => Choice(SupplySource, row.Id, row.SequenceNumber, WorkshopReceivables.Prefix, row.ClientName))];
        if (selected is { Length: > 0 } && TryKey(selected, out var sourceKind, out var id) && !result.Any(item => item.Key == selected))
        {
            try
            {
                var item = await ResolveWaterAsync(sourceKind, id, ct);
                result.Insert(0, new(item.Source, item.SourceCode, item.Client, sourceKind));
            }
            catch (InvalidData) { }
        }
        return result;
    }

    private static FiscalSource Choice(string sourceKind, Guid id, ushort sequence, string prefix, string label) =>
        new(Key(sourceKind, id), RecordCode.Format(sequence, prefix), label, sourceKind);

    private static string Key(string kind, Guid id) => $"{kind}:{id:D}";

    private static bool TryKey(string? value, out string kind, out Guid id)
    {
        var parts = value?.Split(':', 2);
        kind = parts is { Length: 2 } ? parts[0] : "";
        id = Guid.Empty;
        return (kind is OrderSource or SaleSource or SupplySource or BillingSource or ClimateOrderSource or ClimateContractSource or ClimateClosingSource)
            && Guid.TryParse(parts![1], out id) && id != Guid.Empty;
    }

    private Task<FiscalItem> ResolveWaterAsync(string kind, Guid id, CancellationToken ct) => kind switch
    {
        OrderSource => FromOrderAsync(id, ct),
        SaleSource => FromSaleAsync(id, ct),
        SupplySource => FromSupplyAsync(id, ct),
        _ => throw new InvalidData("Selecione uma origem válida.")
    };

    private async Task<FiscalItem> FromOrderAsync(Guid id, CancellationToken ct)
    {
        var order = await Local(db.Orders).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (order.Archived) throw new InvalidData("O pedido de origem está arquivado.");
        var history = Local(db.WorkEvents).AsNoTracking().Where(row => row.OrderId == id && !row.Held);
        var delivered = await history.Where(row => row.Stage == "entregas").OrderByDescending(row => row.ResultVersion).FirstOrDefaultAsync(ct)
            ?? throw new InvalidData("Confirme a entrega antes de preparar o documento.");
        var stages = await history.Where(row => row.ResultVersion < delivered.ResultVersion && (row.Stage == "produtos" || row.Stage == "pedidos"))
            .OrderByDescending(row => row.ResultVersion).Select(row => new { row.Stage, row.Values }).ToListAsync(ct);
        var sale = WorkService.Parse(stages.FirstOrDefault(row => row.Stage == "pedidos")?.Values ?? "{}");
        var stock = WorkService.Parse(stages.FirstOrDefault(row => row.Stage == "produtos")?.Values ?? "{}");
        var qty = WorkService.Parse(delivered.Values).GetValueOrDefault("entregue");
        var price = sale.GetValueOrDefault("preco_unitario") ?? stock.GetValueOrDefault("preco");
        if (!int.TryParse(qty, NumberStyles.None, CultureInfo.InvariantCulture, out var quantity) || quantity <= 0
            || !decimal.TryParse(price, NumberStyles.Number, CultureInfo.InvariantCulture, out var unitPrice)
            || !decimal.TryParse(sale.GetValueOrDefault("taxa"), NumberStyles.Number, CultureInfo.InvariantCulture, out var fee)
            || stock.GetValueOrDefault("produto") is not { Length: > 0 } product || unitPrice < 0 || fee < 0
            || unitPrice * quantity + fee != order.Amount)
            throw new InvalidData("Confira o produto, a quantidade e os valores confirmados na entrega.");
        var customer = await CustomerAsync(order.ClientUnitId, ct);
        return new(Key(OrderSource, id), order.Number, ClimateAgenda.LocalDay(delivered.Created), customer.Name, customer.TaxId,
            product, quantity, unitPrice, fee, order.Amount, sale.GetValueOrDefault("destino_pedido"), null);
    }

    private async Task<FiscalItem> FromSaleAsync(Guid id, CancellationToken ct)
    {
        var sale = await Local(db.WaterCounterSales).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (sale.Cancelled.HasValue) throw new InvalidData("A venda de balcão de origem foi cancelada.");
        var taxId = sale.ClientUnitId is Guid client ? (await CustomerAsync(client, ct)).TaxId : null;
        return new(Key(SaleSource, id), RecordCode.Format(sale.SequenceNumber, WaterCounterSales.Prefix), sale.Day, sale.ClientName,
            taxId, $"{sale.ProductCode} · {sale.ProductName}", sale.Quantity, sale.UnitPrice, 0, sale.Total, null, null);
    }

    private async Task<FiscalItem> FromSupplyAsync(Guid id, CancellationToken ct)
    {
        var fiscal = await (from charge in Local(db.WaterSupplyCharges).AsNoTracking()
                            join title in Local(db.WorkshopReceivables).AsNoTracking() on charge.ReceivableId equals title.Id
                            where title.Id == id
                            select new { charge.Period, Title = title }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        if (fiscal.Title.CancelledAt.HasValue) throw new InvalidData("A cobrança de origem foi cancelada.");
        var customer = await CustomerAsync(fiscal.Title.ClientUnitId, ct);
        return new(Key(SupplySource, id), RecordCode.Format(fiscal.Title.SequenceNumber, WorkshopReceivables.Prefix), fiscal.Title.IssuedOn,
            fiscal.Title.ClientName, customer.TaxId, fiscal.Title.Description, 1, fiscal.Title.Amount, 0, fiscal.Title.Amount, null, fiscal.Period);
    }

    private async Task<(string Name, string? TaxId)> CustomerAsync(Guid id, CancellationToken ct)
    {
        var row = await (from unit in Local(db.ClientUnits).AsNoTracking()
                         join customer in db.Clients.AsNoTracking() on unit.ClientId equals customer.Id
                         where unit.Id == id && customer.CompanyId == access.CompanyId
                         select new { customer.Name, customer.TaxId }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        return (row.Name, row.TaxId);
    }
}
