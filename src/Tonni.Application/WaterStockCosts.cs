using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterCostInput(int Version, string? Total, string? Note);
public sealed record WaterCostRow
{
    public Guid Id { get; init; }
    public Guid ProductId { get; init; }
    public required string Code { get; init; }
    public required string Product { get; init; }
    public DateOnly Day { get; init; }
    public required string Kind { get; init; }
    public int Quantity { get; init; }
    public decimal? PurchaseCost { get; init; }
    public decimal? RecordedCost { get; init; }
    public string? Note { get; init; }
    public int Version { get; init; }
    public decimal? Total => PurchaseCost ?? RecordedCost;
    public bool CanRecord => PurchaseCost is null;
}

public sealed record WaterCostPage(int Total, int Page, IReadOnlyList<WaterCostRow> Rows);

public sealed class WaterStockCosts(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/estoque/custos";
    public const string Title = "Custos das entradas de estoque";
    public const int PageSize = 25;
    internal const decimal MaximumCost = 99_999_999_999_999.99m;

    public static bool CanRead(AllowedUnit unit) => unit.Can(Permission.Finance) &&
        (unit.Can(Permission.Operations) || unit.Can(Permission.Reports));
    public bool MayManage => access.Unit.Administrator && access.Unit.Can(Permission.Finance) && access.Unit.Can(Permission.Operations);

    private IQueryable<WaterCostRow> Entries() =>
        from movement in Local(db.WaterMovements)
        join material in Local(db.Stock) on movement.ProductId equals material.Id
        join purchase in Local(db.WaterPurchases) on movement.PurchaseId equals (Guid?)purchase.Id into purchases
        from purchase in purchases.DefaultIfEmpty()
        join cost in Local(db.WaterStockCosts) on movement.Id equals cost.Id into costs
        from cost in costs.DefaultIfEmpty()
        where movement.Delta > 0 && (movement.Kind == WaterInventory.Purchase ||
            movement.Kind == WaterInventory.Opening || movement.Kind == WaterInventory.Adjustment)
        select new WaterCostRow
        {
            Id = movement.Id, ProductId = material.Id, Code = material.Code, Product = material.Name, Day = movement.Day,
            Kind = movement.Kind, Quantity = movement.Delta, PurchaseCost = purchase == null ? null : purchase.Value,
            RecordedCost = cost == null ? null : cost.Total, Note = cost == null ? null : cost.Note, Version = cost == null ? 0 : cost.Version
        };

    public async Task<WaterCostPage> ReadAsync(string? search, bool pending, int page, CancellationToken ct)
    {
        Require();
        if (page is < 1 or > 10000) throw new InvalidData("Confira a página da consulta de custos.");
        var text = CompanyService.Text(search, "Busca", 150, false);
        var entries = Entries();
        if (pending) entries = entries.Where(row => row.PurchaseCost == null && row.RecordedCost == null);
        if (text.Length > 0) entries = entries.Where(row => row.Code.Contains(text) || row.Product.Contains(text));
        var total = await entries.CountAsync(ct);
        var items = await entries.OrderByDescending(row => row.Day).ThenBy(row => row.Product).ThenBy(row => row.Id)
            .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        audit.Log(access.BranchId, "agua.estoque_custo_consultar");
        await db.SaveChangesAsync(ct);
        return new(total, page, items);
    }

    public async Task<WaterCostRow> EntryAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Entries().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        audit.Log(id, "agua.estoque_custo_consultar");
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task SaveAsync(Guid id, WaterCostInput input, CancellationToken ct)
    {
        Require();
        if (!MayManage) throw new AccessDenied();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var row = await Entries().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (!row.CanRecord) throw new InvalidData("O custo desta entrada vem da compra recebida.");
        if (row.Version != input.Version) throw new ConcurrentEdit("O custo mudou. Confira o registro antes de salvar.");
        var amount = ParseCost(input.Total);
        var note = CompanyService.Text(input.Note, "Referência do custo", 300);
        var cost = await db.WaterStockCosts.SingleOrDefaultAsync(item => item.Id == id && item.CompanyId == access.CompanyId
            && item.BranchId == access.BranchId, ct);
        if (cost is null)
        {
            cost = new() { Id = id, CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.WaterStockCosts.Add(cost);
        }
        else cost.Version++;
        cost.Total = amount;
        cost.Note = note;
        cost.ActorId = access.User.Id;
        cost.Recorded = DateTimeOffset.UtcNow;
        audit.Log(id, "agua.estoque_custo_registrar");
        await db.SaveChangesAsync(ct);
    }

    private static decimal ParseCost(string? raw)
    {
        var text = raw?.Trim();
        if (string.IsNullOrEmpty(text) || !decimal.TryParse(text.Replace(',', '.'), System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture, out var value) || value > MaximumCost || value != decimal.Round(value, 2))
            throw new InvalidData("Informe o custo total da entrada, com até duas casas decimais.");
        return value;
    }

    private void Require()
    {
        if (product.Slug != "agua-e-gas") throw new MissingRecord();
        if (!CanRead(access.Unit)) throw new AccessDenied();
    }

    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        rows.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
}
