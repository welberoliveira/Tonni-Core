using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopStockFilter(string? Search = null, string? Category = null, string? Brand = null,
    string? ProductType = null, string? Quantity = null, string? Sort = null, bool Archived = false, int Page = 1, int Size = 25);
public sealed record WorkshopStockControlRow(WorkshopStockRow Material, decimal Incoming, decimal Outgoing);
public sealed record WorkshopStockValuation(decimal? RecordedCost, decimal? ExpectedSales, decimal? PotentialMargin,
    int MissingCosts, int MissingPrices, int MissingMarginData);
public sealed record WorkshopStockControlPage(WorkshopStockFilter Filter, int Count, int Pages, IReadOnlyList<WorkshopStockControlRow> Rows,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WorkshopStockValuation? Valuation);
public sealed record WorkshopStockForecastSource(Guid Id, string Number, DateOnly? Day, decimal Quantity);
public sealed record WorkshopStockForecastList(int Page, bool More, IReadOnlyList<WorkshopStockForecastSource> Rows);
public sealed record WorkshopStockForecast(decimal Incoming, decimal Outgoing, WorkshopStockForecastList Purchases,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WorkshopStockForecastList? Drafts);

public sealed partial class WorkshopInventory
{
    public const string PositiveStock = "positivos";
    public const string NoStock = "zerados-negativos";
    public static IReadOnlyDictionary<string, string> ControlSorts { get; } = new Dictionary<string, string>
    {
        ["nome"] = "Nome de A a Z", ["nome-desc"] = "Nome de Z a A",
        ["codigo"] = "Código crescente", ["codigo-desc"] = "Código decrescente",
        ["marca"] = "Marca de A a Z", ["marca-desc"] = "Marca de Z a A",
        ["saldo"] = "Menor saldo", ["saldo-desc"] = "Maior saldo"
    };
    private const int ForecastPageSize = 25;

    public async Task<WorkshopStockControlPage> ControlAsync(WorkshopStockFilter input, CancellationToken ct)
    {
        Require();
        var quantity = CompanyService.Text(input.Quantity, "Quantidade", 30, false);
        var sort = string.IsNullOrWhiteSpace(input.Sort) ? "nome" : input.Sort;
        if (quantity is not ("" or PositiveStock or NoStock)) throw new InvalidData("Selecione uma faixa de saldo válida.");
        if (!ControlSorts.ContainsKey(sort)) throw new InvalidData("Selecione uma ordenação válida para o estoque.");
        var (category, brand) = ReadScope(input.Category, input.Brand);
        var type = CompanyService.Text(input.ProductType, "Tipo de produto", 80, false);
        var search = CompanyService.Text(input.Search, "Busca", 150, false);
        var materials = SearchMaterials(ScopedMaterials(input.Archived, (category, brand)), search);
        if (type.Length > 0) materials = materials.Where(row => row.ProductType == type);
        materials = quantity switch
        {
            PositiveStock => materials.Where(row => row.Balance > 0),
            NoStock => materials.Where(row => row.Balance <= 0),
            _ => materials
        };
        var count = await materials.CountAsync(ct);
        var size = Math.Clamp(input.Size, 1, 100);
        var pages = count == 0 ? 1 : (count - 1) / size + 1;
        var page = Math.Clamp(input.Page, 1, pages);
        var sorted = sort switch
        {
            "nome-desc" => materials.OrderByDescending(row => row.Name),
            "codigo" => materials.OrderBy(row => row.Code),
            "codigo-desc" => materials.OrderByDescending(row => row.Code),
            "marca" => materials.OrderBy(row => row.Brand == null).ThenBy(row => row.Brand),
            "marca-desc" => materials.OrderBy(row => row.Brand == null).ThenByDescending(row => row.Brand),
            "saldo" => materials.OrderBy(row => row.Balance),
            "saldo-desc" => materials.OrderByDescending(row => row.Balance),
            _ => materials.OrderBy(row => row.Name)
        };
        var ordered = sorted.ThenBy(row => row.Code).ThenBy(row => row.Id).Skip((page - 1) * size).Take(size);
        var maySeeValues = MayReadCosts;
        var incoming = IncomingStock();
        var outgoing = OutgoingStock();
        var rows = await ordered.Select(material => new WorkshopStockControlRow(
            new WorkshopStockRow(material.Id, material.Code, material.Name, material.Category, material.Batch, material.Unit, material.Location,
                material.Supplier, material.Balance, material.Active, material.Version, material.Brand, null,
                maySeeValues && (material.SalePrice.HasValue || material.PurchasePrice.HasValue)
                    ? new(material.SalePrice, material.PurchasePrice) : null, material.ProductType),
            incoming.Where(row => row.MaterialId == material.Id).Sum(row => (decimal?)row.Quantity) ?? 0,
            outgoing.Where(row => row.MaterialId == material.Id).Sum(row => (decimal?)row.Quantity) ?? 0)).ToArrayAsync(ct);
        var valuation = maySeeValues ? await ValuationAsync(materials, ct) : null;
        audit.Log(access.BranchId, "oficina.estoque_controle_consultar");
        await db.SaveChangesAsync(ct);
        var filter = new WorkshopStockFilter(search, category, brand, type, quantity, sort, input.Archived, page, size);
        return new(filter, count, pages, rows, valuation);
    }

    public async Task<IReadOnlyList<string>> ProductTypesAsync(bool archived, CancellationToken ct)
    {
        Require();
        return await Materials.Where(row => row.Active != archived && row.ProductType != null)
            .Select(row => row.ProductType!).Distinct().OrderBy(row => row).ToArrayAsync(ct);
    }

    public async Task<WorkshopStockForecast> ForecastAsync(Guid material, int incomingPage, int outgoingPage, CancellationToken ct)
    {
        Require();
        if (!await Materials.AnyAsync(row => row.Id == material, ct)) throw new MissingRecord();
        var incoming = IncomingStock().Where(row => row.MaterialId == material);
        var outgoing = OutgoingStock().Where(row => row.MaterialId == material);
        var pending = await incoming.SumAsync(row => (decimal?)row.Quantity, ct) ?? 0;
        var drafted = await outgoing.SumAsync(row => (decimal?)row.Quantity, ct) ?? 0;
        var purchases = await ForecastListAsync(incoming, incomingPage, WorkshopPurchasing.Prefix, ct);
        var drafts = MayReadCosts ? await ForecastListAsync(outgoing, outgoingPage, WorkshopCounter.Prefix, ct) : null;
        audit.Log(material, "oficina.estoque_previsao_consultar");
        await db.SaveChangesAsync(ct);
        return new(pending, drafted, purchases, drafts);
    }

    private async Task<WorkshopStockValuation> ValuationAsync(IQueryable<WorkshopMaterial> materials, CancellationToken ct)
    {
        var amounts = await materials.Where(row => row.Balance > 0).GroupBy(_ => 1).Select(group => new
        {
            Recorded = group.Sum(row => row.StockValue ?? 0),
            KnownCosts = group.Count(row => row.StockValue != null),
            MissingCosts = group.Count(row => row.StockValue == null),
            Sales = group.Sum(row => row.Category != "Selo" && row.SalePrice != null ? row.Balance * row.SalePrice.Value : 0),
            Priced = group.Count(row => row.Category != "Selo" && row.SalePrice != null),
            MissingPrices = group.Count(row => row.Category != "Selo" && row.SalePrice == null),
            Margin = group.Sum(row => row.Category != "Selo" && row.SalePrice != null && row.StockValue != null
                ? row.Balance * row.SalePrice.Value - row.StockValue.Value : 0),
            Complete = group.Count(row => row.Category != "Selo" && row.SalePrice != null && row.StockValue != null),
            MissingMargin = group.Count(row => row.Category != "Selo" && (row.SalePrice == null || row.StockValue == null))
        }).SingleOrDefaultAsync(ct);
        if (amounts is null) return new(0, 0, 0, 0, 0, 0);

        static decimal? Money(decimal value, int known, int missing) => known == 0 && missing > 0
            ? null : decimal.Round(value, 2, MidpointRounding.AwayFromZero);

        return new(Money(amounts.Recorded, amounts.KnownCosts, amounts.MissingCosts),
            Money(amounts.Sales, amounts.Priced, amounts.MissingPrices),
            Money(amounts.Margin, amounts.Complete, amounts.MissingMargin),
            amounts.MissingCosts, amounts.MissingPrices, amounts.MissingMargin);
    }

    private sealed class ForecastLine
    {
        public Guid Id { get; init; }
        public Guid MaterialId { get; init; }
        public ushort Number { get; init; }
        public DateOnly? Day { get; init; }
        public decimal Quantity { get; init; }
    }

    private IQueryable<ForecastLine> IncomingStock() =>
        from line in db.WorkshopPurchaseLines.AsNoTracking()
        join purchase in db.WorkshopPurchases.AsNoTracking() on new { line.CompanyId, line.BranchId, Id = line.PurchaseId }
            equals new { purchase.CompanyId, purchase.BranchId, purchase.Id }
        where line.CompanyId == access.CompanyId && line.BranchId == access.BranchId
            && (purchase.Status == WorkshopPurchasing.Pending || purchase.Status == WorkshopPurchasing.Partial) && line.Ordered > line.Received
        select new ForecastLine { Id = purchase.Id, MaterialId = line.MaterialId, Number = purchase.SequenceNumber,
            Day = purchase.ExpectedOn, Quantity = line.Ordered - line.Received };

    private IQueryable<ForecastLine> OutgoingStock() =>
        from line in db.WorkshopCounterItems.AsNoTracking()
        join sale in db.WorkshopCounterSales.AsNoTracking() on new { line.CompanyId, line.BranchId, Id = line.SaleId }
            equals new { sale.CompanyId, sale.BranchId, sale.Id }
        where line.CompanyId == access.CompanyId && line.BranchId == access.BranchId && line.MaterialId != null
            && sale.Posted == null && sale.Cancelled == null
        select new ForecastLine { Id = sale.Id, MaterialId = line.MaterialId!.Value, Number = sale.SequenceNumber, Quantity = line.Quantity };

    private static async Task<WorkshopStockForecastList> ForecastListAsync(IQueryable<ForecastLine> query, int requestedPage, string prefix,
        CancellationToken ct)
    {
        var page = Math.Clamp(requestedPage, 1, 10000);
        var ordered = prefix == WorkshopPurchasing.Prefix
            ? query.OrderBy(row => row.Day == null).ThenBy(row => row.Day).ThenByDescending(row => row.Number)
            : query.OrderByDescending(row => row.Number);
        var results = await ordered.Skip((page - 1) * ForecastPageSize).Take(ForecastPageSize + 1).ToArrayAsync(ct);
        return new(page, results.Length > ForecastPageSize, results.Take(ForecastPageSize)
            .Select(row => new WorkshopStockForecastSource(row.Id, RecordCode.Format(row.Number, prefix), row.Day, row.Quantity)).ToArray());
    }
}
