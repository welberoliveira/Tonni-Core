using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopMaterialPrices(decimal? SalePrice, decimal? PurchasePrice);
public sealed record WorkshopMaterialInput(string? Code, string? Name, string? Category, string? Batch,
    string? Unit, string? Location, string? Supplier, decimal? OpeningBalance = null, int Version = 0, string? Brand = null, decimal? UnitCost = null, WorkshopMaterialPrices? Prices = null, string? ProductType = null);
public sealed record WorkshopStockInput(Guid Operation, string? Kind, decimal Quantity, string? Reason, int Version);
public sealed record WorkshopStockRow(Guid Id, string Code, string Name, string Category, string Batch, string Unit, string Location,
    string? Supplier, decimal Balance, bool Active, int Version, string? Brand = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? StockValue = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WorkshopMaterialPrices? Prices = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ProductType = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? UnitCost => WorkshopInventory.Rate(StockValue, Balance);
}
public sealed record WorkshopStockEntry(Guid Id, string Kind, decimal Quantity, decimal Balance, string Reason, DateTimeOffset Created,
    string Actor, Guid? OrderId, string? Serial, Guid MaterialId, string Code, string Material, string Batch, string Unit,
    string? OrderNumber, Guid? InventoryId, string? InventoryNumber, Guid? PurchaseId, string? PurchaseNumber, string? ReceiptNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? UnitCost = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CostAmount = null);
internal readonly record struct WorkshopStockCost(decimal? Rate, decimal? Amount);

public sealed partial class WorkshopInventory(TonniDb db, Access access, AccessService audit, Product product)
{
    internal const decimal MaxBalance = 999_999_999m;
    private const string Valuation = "Valoração do lote";
    public static IReadOnlyList<string> Categories { get; } = ["Peça", "Consumível", "Selo"];
    public bool MayManage => access.Unit.Administrator;
    public bool MayReadCosts => access.Unit.Can(Permission.Finance);

    public void Require(bool manage = false)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    private IQueryable<WorkshopMaterial> Materials => db.WorkshopMaterials.AsNoTracking()
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private static IQueryable<WorkshopStockRow> ForDisplay(IQueryable<WorkshopMaterial> rows, bool includeCost, bool includePrices) =>
        rows.Select(row => new WorkshopStockRow(row.Id, row.Code, row.Name, row.Category, row.Batch, row.Unit, row.Location,
            row.Supplier, row.Balance, row.Active, row.Version, row.Brand, includeCost ? row.StockValue : null,
            includePrices && (row.SalePrice.HasValue || row.PurchasePrice.HasValue) ? new(row.SalePrice, row.PurchasePrice) : null, row.ProductType));

    public async Task<IReadOnlyList<WorkshopStockRow>> ListAsync(string? search, string? category, bool archived, int page, int size,
        CancellationToken ct, string? brand = null)
    {
        Require();
        var rows = SearchMaterials(ScopedMaterials(archived, ReadScope(category, brand)), CompanyService.Text(search, "Busca", 150, false));
        var limit = Math.Clamp(size, 1, 100);
        var display = await ForDisplay(rows.OrderBy(row => row.Name).ThenBy(row => row.Code)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * limit).Take(limit), false, MayReadCosts).ToListAsync(ct);
        await AuditCostsAsync(access.BranchId, "oficina.material_precos_listar", ct);
        return display;
    }

    private static IQueryable<WorkshopMaterial> SearchMaterials(IQueryable<WorkshopMaterial> rows, string text) =>
        text.Length == 0 ? rows : rows.Where(row => row.Code.Contains(text) || row.Name.Contains(text) || row.Batch.Contains(text));

    public async Task<IReadOnlyList<string>> BrandsAsync(bool archived, CancellationToken ct)
    {
        Require();
        return await Materials.Where(row => row.Active != archived && row.Brand != null)
            .Select(row => row.Brand!).Distinct().OrderBy(brand => brand).ToArrayAsync(ct);
    }

    public Task<string[]> BrandOptionsAsync(CancellationToken ct)
    {
        Require();
        return WorkshopAuxiliaries.ActiveNamesAsync(db, access, WorkshopAuxiliaries.Brands, ct);
    }

    public Task<string[]> ProductTypeOptionsAsync(CancellationToken ct)
    {
        Require();
        return WorkshopAuxiliaries.ActiveNamesAsync(db, access, WorkshopAuxiliaries.ProductTypes, ct);
    }

    internal static (string? Category, string? Brand) ReadScope(string? category, string? brand)
    {
        var type = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
        if (type is not null && !Categories.Contains(type)) throw new InvalidData("Selecione uma categoria de material válida.");
        return (type, OptionalBrand(brand));
    }

    internal IQueryable<WorkshopMaterial> ScopedMaterials(bool archived, (string? Category, string? Brand) scope)
    {
        var rows = Materials.Where(row => row.Active != archived);
        if (scope.Category is not null) rows = rows.Where(row => row.Category == scope.Category);
        if (scope.Brand is not null) rows = rows.Where(row => row.Brand == scope.Brand);
        return rows;
    }

    private static string? OptionalBrand(string? value)
    {
        var brand = CompanyService.Text(value, "Marca", 100, false);
        return brand.Length == 0 ? null : brand;
    }

    public async Task<WorkshopStockRow> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await ForDisplay(Materials.Where(row => row.Id == id), MayReadCosts, MayReadCosts).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await AuditCostsAsync(id, "oficina.material_custo_consultar", ct);
        return row;
    }

    public async Task<IReadOnlyList<WorkshopStockEntry>> HistoryAsync(Guid id, int page, int size, CancellationToken ct)
    {
        Require();
        if (!await Materials.AnyAsync(row => row.Id == id, ct)) throw new MissingRecord();
        return await ReadMovementsAsync(id, null, null, page, size, ct);
    }

    public Task<IReadOnlyList<WorkshopStockEntry>> MovementsAsync(string? search, string? kind, int page, int size, CancellationToken ct)
    {
        Require();
        return ReadMovementsAsync(null, search, kind, page, size, ct);
    }

    private async Task<IReadOnlyList<WorkshopStockEntry>> ReadMovementsAsync(Guid? id, string? search, string? kind, int page, int size, CancellationToken ct)
    {
        var records = db.WorkshopMaterialMovements.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
        if (id.HasValue) records = records.Where(row => row.MaterialId == id);
        records = kind switch
        {
            null or "" => records,
            "Entrada" => records.Where(row => row.Kind == "Entrada" || row.Kind == "Saldo inicial" || row.Kind == WorkshopPurchasing.ReceiptMovement
                || row.Kind == WorkshopCounter.StockReturn),
            "Saída" => records.Where(row => row.Kind == "Saída" || row.Kind == "Baixa em serviço" || row.Kind == "Aplicação de selo"
                || row.Kind == WorkshopCounter.StockSale),
            "Ajuste" => records.Where(row => row.Kind == "Ajuste" || row.Kind == WorkshopCounting.MovementKind || row.Kind == Valuation),
            _ => throw new InvalidData("Selecione um tipo de movimentação válido.")
        };
        var entries = from movement in records
                      join item in Materials on movement.MaterialId equals item.Id
                      join actor in db.Accounts.AsNoTracking() on movement.ActorId equals actor.Id
                      join order in db.Orders.AsNoTracking() on movement.OrderId equals (Guid?)order.Id into orders
                      from order in orders.DefaultIfEmpty()
                      join asset in db.ExtinguisherReceiptItems.AsNoTracking()
                        on new { movement.CompanyId, movement.BranchId, movement.OrderId, movement.AssetId }
                        equals new { asset.CompanyId, asset.BranchId, OrderId = (Guid?)asset.OrderId, AssetId = (Guid?)asset.AssetId } into devices
                      from asset in devices.DefaultIfEmpty()
                      join count in db.WorkshopCounts.AsNoTracking() on movement.InventoryId equals (Guid?)count.Id into counts
                      from count in counts.DefaultIfEmpty()
                      join receipt in db.WorkshopPurchaseReceipts.AsNoTracking() on movement.PurchaseReceiptId equals (Guid?)receipt.Id into receipts
                      from receipt in receipts.DefaultIfEmpty()
                      join purchase in db.WorkshopPurchases.AsNoTracking() on receipt!.PurchaseId equals purchase.Id into purchases
                      from purchase in purchases.DefaultIfEmpty()
                      where access.Unit.Administrator || movement.OrderId == null || (order != null && order.AssignedId == access.User.Id)
                      select new { Movement = movement, Item = item, Actor = actor.Name, Serial = asset == null ? null : asset.Serial,
                          OrderSequence = order == null ? (ushort?)null : order.SequenceNumber,
                          CountSequence = count == null ? (ushort?)null : count.SequenceNumber, PurchaseId = purchase == null ? (Guid?)null : purchase.Id,
                          PurchaseSequence = purchase == null ? (ushort?)null : purchase.SequenceNumber,
                          ReceiptSequence = receipt == null ? (ushort?)null : receipt.SequenceNumber };
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var order = RecordCode.Parse(term, RecordCode.OrderPrefix).GetValueOrDefault();
            var count = RecordCode.Parse(term, WorkshopCounting.Prefix).GetValueOrDefault();
            var purchase = RecordCode.Parse(term, WorkshopPurchasing.Prefix).GetValueOrDefault();
            var receipt = RecordCode.Parse(term, WorkshopPurchasing.ReceiptPrefix).GetValueOrDefault();
            entries = entries.Where(row => row.Item.Code.Contains(term) || row.Item.Name.Contains(term) || row.Item.Batch.Contains(term)
                || row.Movement.Reason.Contains(term) || row.Serial != null && row.Serial.Contains(term)
                || row.OrderSequence == order || row.CountSequence == count || row.PurchaseSequence == purchase || row.ReceiptSequence == receipt);
        }
        var sorted = id.HasValue ? entries.OrderByDescending(row => row.Movement.MaterialVersion) : entries.OrderByDescending(row => row.Movement.Created);
        var limit = Math.Clamp(size, 1, 100);
        var rows = await sorted.ThenBy(row => row.Movement.Id).Skip((Math.Clamp(page, 1, 10000) - 1) * limit).Take(limit).ToListAsync(ct);
        var finance = MayReadCosts;
        await AuditCostsAsync(id ?? access.BranchId, "oficina.material_custos_movimentos", ct);
        return rows.Select(row => new WorkshopStockEntry(row.Movement.Id, row.Movement.Kind, row.Movement.Quantity, row.Movement.BalanceAfter,
            row.Movement.Reason, row.Movement.Created, row.Actor, row.Movement.OrderId, row.Serial, row.Item.Id, row.Item.Code, row.Item.Name, row.Item.Batch,
            row.Item.Unit, row.OrderSequence.HasValue ? RecordCode.Format(row.OrderSequence.Value, RecordCode.OrderPrefix) : null,
            row.Movement.InventoryId, row.CountSequence.HasValue ? RecordCode.Format(row.CountSequence.Value, WorkshopCounting.Prefix) : null,
            row.PurchaseId, row.PurchaseSequence.HasValue ? RecordCode.Format(row.PurchaseSequence.Value, WorkshopPurchasing.Prefix) : null,
            row.ReceiptSequence.HasValue ? RecordCode.Format(row.ReceiptSequence.Value, WorkshopPurchasing.ReceiptPrefix) : null,
            finance ? row.Movement.UnitCost : null, finance ? row.Movement.CostAmount : null)).ToArray();
    }

    public async Task<Guid> SaveAsync(Guid? id, WorkshopMaterialInput input, CancellationToken ct)
    {
        Require(manage: true);
        ValidateCost(input.UnitCost);
        var code = Code(input.Code);
        var name = CompanyService.Text(input.Name, "Nome do material", 150);
        var category = CompanyService.Text(input.Category, "Categoria", 30);
        if (!Categories.Contains(category)) throw new InvalidData("Selecione uma categoria de material válida.");
        var prices = input.Prices;
        if (prices is not null)
        {
            access.Require(Permission.Finance);
            if (prices.SalePrice is decimal salePrice)
            {
                if (category == "Selo") throw new InvalidData("Selos de controle não podem receber preço de venda.");
                WorkshopCounter.ValidateSalePrice(salePrice);
            }
            ValidateCost(prices.PurchasePrice, "um preço de compra");
        }
        var batch = CompanyService.Text(input.Batch, "Lote", 80);
        var unit = CompanyService.Text(input.Unit, "Unidade de medida", 20);
        var location = CompanyService.Text(input.Location, "Local de armazenamento", 150);
        var supplier = CompanyService.Text(input.Supplier, "Fornecedor", 150, false);
        var brand = OptionalBrand(input.Brand);
        var opening = input.OpeningBalance ?? 0;
        if (id.HasValue && input.OpeningBalance.HasValue) throw new InvalidData("Use uma movimentação para corrigir o saldo.");
        ValidQuantity(opening, 0, "Saldo inicial");
        if (category == "Selo" && opening != decimal.Truncate(opening))
            throw new InvalidData("Informe o saldo inicial de selos em unidades inteiras.");
        await LockAsync(ct);
        var row = id.HasValue ? await FindAsync(id.Value, ct) : new WorkshopMaterial { CompanyId = access.CompanyId, BranchId = access.BranchId };
        var productType = CompanyService.Text(input.ProductType, "Tipo de produto", 80, false);
        if (input.Brand is not null)
            brand = await WorkshopAuxiliaries.ResolveNameAsync(db, access, WorkshopAuxiliaries.Brands, brand, row.Brand, false, ct);
        var type = input.ProductType is null ? row.ProductType : await WorkshopAuxiliaries.ResolveNameAsync(db, access,
            WorkshopAuxiliaries.ProductTypes, productType.Length == 0 ? null : productType, row.ProductType, true, ct);
        var valuation = CostForQuantity(input.UnitCost, id.HasValue ? row.Balance : opening);
        if (id.HasValue)
        {
            Check(row, input.Version);
            if (row.Code != code || row.Batch != batch || row.Unit != unit || row.Category != category)
                throw new InvalidData("Código, lote, unidade e categoria identificam o material. Cadastre outro lote se esses dados mudarem.");
            row.Version++;
            if (input.UnitCost.HasValue)
            {
                if (row.StockValue != valuation.Amount)
                {
                    row.StockValue = valuation.Amount;
                    db.WorkshopMaterialMovements.Add(Entry(row, Guid.NewGuid(), access.User.Id, Valuation, 0,
                        "Custo do saldo confirmado pelo financeiro", valuation));
                    audit.Log(row.Id, "oficina.material_valorar");
                }
            }
        }
        else
        {
            if (await DbScope.WorkshopMaterialForUpdateAsync(db, access.CompanyId, access.BranchId, null, code, ct) is not null)
                throw new ConcurrentEdit("Este código de material já está cadastrado na filial.");
            row.Code = code;
            row.Category = category;
            row.Batch = batch;
            row.Unit = unit;
            row.Balance = opening;
            db.WorkshopMaterials.Add(row);
            if (opening > 0 || input.UnitCost.HasValue)
            {
                row.StockValue = valuation.Amount;
                db.WorkshopMaterialMovements.Add(Entry(row, Guid.NewGuid(), access.User.Id, "Saldo inicial", opening, "Abertura de estoque", valuation));
            }
        }
        row.Name = name;
        row.Location = location;
        row.Supplier = supplier;
        if (input.Brand is not null) row.Brand = brand;
        row.ProductType = type;
        if (prices is not null && (row.SalePrice != prices.SalePrice || row.PurchasePrice != prices.PurchasePrice))
        {
            row.SalePrice = prices.SalePrice;
            row.PurchasePrice = prices.PurchasePrice;
            audit.Log(row.Id, "oficina.material_precos_atualizar");
        }
        audit.Log(row.Id, id.HasValue ? "oficina.material_editar" : "oficina.material_cadastrar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        Require(manage: true);
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (!active && row.Balance != 0) throw new InvalidData("Registre a destinação do saldo antes de arquivar.");
        if (!active && await DbScope.WorkshopHasPendingPurchaseAsync(db, access.CompanyId, access.BranchId, row.Id, false, ct))
            throw new InvalidData("Conclua ou cancele as compras pendentes deste lote antes de arquivar.");
        row.Active = active;
        row.Version++;
        audit.Log(id, active ? "oficina.material_restaurar" : "oficina.material_arquivar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> MoveAsync(Guid id, WorkshopStockInput input, CancellationToken ct)
    {
        Require(manage: true);
        if (input.Kind is not ("Entrada" or "Saída" or "Ajuste") || input.Operation == Guid.Empty || input.Quantity == 0)
            throw new InvalidData("Selecione o tipo de movimentação e informe uma quantidade diferente de zero.");
        ValidQuantity(input.Quantity, input.Kind == "Ajuste" ? -MaxBalance : 0, "Quantidade");
        var quantity = input.Kind == "Saída" ? -input.Quantity : input.Quantity;
        var reason = CompanyService.Text(input.Reason, "Motivo", 350);
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (await DbScope.WorkshopMaterialMovementAsync(db, access.CompanyId, access.BranchId, input.Operation, ct) is { } replay)
        {
            if (replay.MaterialId != id || replay.ActorId != access.User.Id || replay.Kind != input.Kind
                || replay.Quantity != quantity || replay.Reason != reason) throw new ConcurrentEdit("Identificador de movimentação já utilizado.");
            return replay.Id;
        }
        Check(row, input.Version);
        db.WorkshopMaterialMovements.Add(RecordMovement(row, input.Operation, access.User.Id, input.Kind, quantity, reason));
        audit.Log(row.Id, "oficina.material_movimentar");
        await db.SaveChangesAsync(ct);
        return input.Operation;
    }

    internal void ValidateCost(decimal? cost, string label = "um custo unitário")
    {
        if (!cost.HasValue) return;
        access.Require(Permission.Finance);
        if (cost.Value is < 0 or > 999_999_999m || cost.Value != decimal.Round(cost.Value, 4))
            throw new InvalidData($"Informe {label} de zero a 999.999.999 reais, com até quatro casas decimais.");
    }

    private static void ChangeBalance(WorkshopMaterial row, decimal quantity)
    {
        var balance = row.Balance + quantity;
        if (!row.Active || balance < 0 || balance > MaxBalance)
            throw new InvalidData($"Material {row.Code}. Confira se o lote está ativo e se a quantidade cabe no saldo.");
        if (row.Category == "Selo" && balance != decimal.Truncate(balance))
            throw new InvalidData($"Lote {row.Code}. O saldo dos selos deve ficar em unidades inteiras.");
        row.Balance = balance;
        row.Version++;
    }

    internal static WorkshopMaterialMovement RecordMovement(WorkshopMaterial row, Guid id, Guid actor, string kind, decimal quantity, string reason,
        WorkshopStockCost? incoming = null)
    {
        var previousBalance = row.Balance;
        var previousValue = row.StockValue;
        ChangeBalance(row, quantity);
        var rate = Rate(previousValue, previousBalance);
        // Derive the value directly from the remaining cents. A complete withdrawal consumes the residual cents too.
        var cost = incoming ?? new(rate, previousBalance > 0
            ? Money(previousValue * Math.Abs(quantity) / previousBalance) : null);
        row.StockValue = row.Balance == 0 ? 0 : previousBalance == 0 ? cost.Amount
            : previousValue + Math.Sign(quantity) * cost.Amount;
        return Entry(row, id, actor, kind, quantity, reason, cost);
    }

    internal static WorkshopStockCost CostForQuantity(decimal? rate, decimal quantity)
    {
        if (rate.HasValue && quantity <= 0) throw new InvalidData("Informe um saldo positivo antes de atribuir custo ao lote.");
        return new(rate, Money(rate * quantity));
    }

    internal static decimal? Rate(decimal? value, decimal quantity) => value.HasValue && quantity > 0
        ? decimal.Round(value.Value / quantity, 4, MidpointRounding.AwayFromZero) : null;

    private static decimal? Money(decimal? value) => value.HasValue
        ? decimal.Round(value.Value, 2, MidpointRounding.AwayFromZero) : null;

    private async Task AuditCostsAsync(Guid target, string action, CancellationToken ct)
    {
        if (!MayReadCosts) return;
        audit.Log(target, action);
        await db.SaveChangesAsync(ct);
    }

    private static WorkshopMaterialMovement Entry(WorkshopMaterial row, Guid id, Guid actor, string kind, decimal quantity, string reason,
        WorkshopStockCost cost) => new()
    {
        Id = id, CompanyId = row.CompanyId, BranchId = row.BranchId, MaterialId = row.Id, ActorId = actor, Kind = kind, Reason = reason,
        Quantity = quantity, BalanceAfter = row.Balance, MaterialVersion = row.Version, Created = DateTimeOffset.UtcNow,
        UnitCost = cost.Rate, CostAmount = cost.Amount
    };

    internal static string Code(string? value)
    {
        var code = CompanyService.Text(value, "Código do material", 40).ToUpperInvariant();
        if (!code.All(letter => char.IsAsciiLetterOrDigit(letter) || letter is '-' or '_' or '.'))
            throw new InvalidData("Use letras, números, ponto, hífen ou sublinhado no código do material.");
        return code;
    }

    internal static void ValidQuantity(decimal value, decimal minimum, string field)
    {
        if (value < minimum || value > MaxBalance || value != decimal.Round(value, 3))
            throw new InvalidData($"{field}. Informe uma quantidade dentro do limite, com até três casas decimais.");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task<WorkshopMaterial> FindAsync(Guid id, CancellationToken ct) =>
        await DbScope.WorkshopMaterialForUpdateAsync(db, access.CompanyId, access.BranchId, id, null, ct) ?? throw new MissingRecord();

    private static void Check(WorkshopMaterial material, int version)
    {
        if (material.Version != version) throw new ConcurrentEdit();
        if (!material.Active) throw new InvalidData("Restaure o material antes de movimentar ou editar.");
    }
}
