using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record CatalogRow
{
    public Guid Id { get; init; }
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public string Detail { get; init; } = "";
    public bool Active { get; init; }
    public int Version { get; init; }
    public int? Balance { get; init; }
    public decimal? Price { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Category { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Packaging { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Capacity { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? MinimumStock { get; init; }
}
public sealed record WaterProductInput(string? Category, string? Packaging, string? Capacity, int? MinimumStock);
public sealed record CatalogInput(string Code, string Name, string? Detail, int? Balance, decimal? Price, WaterProductInput? WaterProduct = null);
public sealed record EditCatalog(string Name, string? Detail, int? Balance, decimal? Price, int Version, WaterProductInput? WaterProduct = null);

public sealed class CatalogService(TonniDb db, Access access, AccessService security, Product product)
{
    public CatalogDefinition Definition { get; } = CatalogDefinition.For(product);

    private IQueryable<CatalogItem> LocalCatalog => db.Catalog.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<StockItem> LocalStock => db.Stock.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private void Require(bool manage = false)
    {
        if (product.Slug == "climatizacao") ClimatePermissions.RequireAssets(access.Unit, manage);
        else access.Require(Permission.Operations);
        if (Definition.Stock) access.Require(Permission.Finance);
    }

    private IQueryable<CatalogRow> Rows()
    {
        if (product.Slug == "agua-e-gas")
            return from row in LocalStock.AsNoTracking()
                   join profile in db.WaterProductProfiles.AsNoTracking()
                       on new { row.CompanyId, row.BranchId, row.Id } equals new { profile.CompanyId, profile.BranchId, profile.Id } into profiles
                   from profile in profiles.DefaultIfEmpty()
                   select new CatalogRow
                   {
                       Id = row.Id, Code = row.Code, Name = row.Name, Active = row.Active, Version = row.Version,
                       Balance = row.Balance, Price = row.Price, Category = profile.Category, Packaging = profile.Packaging,
                       Capacity = profile.Capacity, MinimumStock = (int?)profile.MinimumStock
                   };
        return Definition.Stock
            ? LocalStock.AsNoTracking().Select(row => new CatalogRow { Id = row.Id, Code = row.Code, Name = row.Name, Detail = "",
            Active = row.Active, Version = row.Version, Balance = row.Balance, Price = row.Price })
            : LocalCatalog.AsNoTracking().Select(row => new CatalogRow { Id = row.Id, Code = row.Code, Name = row.Name, Detail = row.Detail,
            Active = row.Active, Version = row.Version, Balance = null, Price = null });
    }

    public async Task<IReadOnlyList<CatalogRow>> ListAsync(string? search, bool archived, int offset, int count, CancellationToken ct,
        string? category = null, bool belowMinimum = false)
    {
        Require();
        var rows = Rows().Where(row => row.Active != archived);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = "%" + search.Trim() + "%";
            rows = product.Slug == "agua-e-gas"
                ? rows.Where(row => EF.Functions.Like(row.Code, pattern) || EF.Functions.Like(row.Name, pattern)
                    || EF.Functions.Like(row.Category!, pattern) || EF.Functions.Like(row.Packaging!, pattern))
                : rows.Where(row => EF.Functions.Like(row.Code, pattern) || EF.Functions.Like(row.Name, pattern));
        }
        if (product.Slug == "agua-e-gas")
        {
            if (!string.IsNullOrWhiteSpace(category))
            {
                if (!WaterProductProfile.Categories.Contains(category)) throw new InvalidData("Selecione uma categoria de produto válida.");
                rows = rows.Where(row => row.Category == category);
            }
            if (belowMinimum) rows = rows.Where(row => row.Balance < row.MinimumStock);
        }
        return await rows.OrderBy(row => row.Code).ThenBy(row => row.Id).Skip(Math.Max(0, offset)).Take(Math.Clamp(count, 1, 100)).ToListAsync(ct);
    }

    public async Task<CatalogRow> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Rows().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<Guid> CreateAsync(CatalogInput input, CancellationToken ct)
    {
        Require(manage: true);
        var profile = NormalizeWaterProduct(input.WaterProduct);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var code = CompanyService.Text(input.Code, Definition.CodeLabel, 150).ToUpperInvariant();
        if (product.Slug == "locacao" && code.Contains(',')) throw new InvalidData("Use um código individual sem vírgulas.");
        var name = CompanyService.Text(input.Name, Definition.NameLabel, 150);
        Guid id;
        if (Definition.Stock)
        {
            var (balance, price) = StockValues(input.Balance, input.Price);
            var row = new StockItem { CompanyId = access.CompanyId, BranchId = access.BranchId, Code = code, Name = name, Price = price };
            db.Stock.Add(row);
            if (product.Slug == "agua-e-gas")
                WaterInventory.Apply(db, row, WaterInventory.Opening, balance, balance, access.User.Id, "Saldo informado no cadastro");
            else row.Balance = balance;
            if (profile is not null)
                db.WaterProductProfiles.Add(new()
                {
                    Id = row.Id, CompanyId = row.CompanyId, BranchId = row.BranchId, Category = profile.Category,
                    Packaging = profile.Packaging, Capacity = profile.Capacity, MinimumStock = profile.MinimumStock
                });
            id = row.Id;
        }
        else
        {
            var row = new CatalogItem { CompanyId = access.CompanyId, BranchId = access.BranchId, Code = code, Name = name,
                Detail = CompanyService.Text(input.Detail, Definition.DetailLabel, 300, required: false) };
            db.Catalog.Add(row);
            id = row.Id;
        }
        security.Log(id, "cadastro.criar");
        await db.SaveChangesAsync(ct);
        return id;
    }

    public async Task EditAsync(Guid id, EditCatalog input, CancellationToken ct)
    {
        Require(manage: true);
        var profile = NormalizeWaterProduct(input.WaterProduct);
        var name = CompanyService.Text(input.Name, Definition.NameLabel, 150);
        if (Definition.Stock)
        {
            if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
            var row = await LocalStock.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
            Check(row.Version, input.Version, row.Active);
            var (balance, price) = StockValues(input.Balance, input.Price);
            row.Name = name;
            row.Price = price;
            if (product.Slug == "agua-e-gas" && row.Balance != balance)
                WaterInventory.Apply(db, row, WaterInventory.Adjustment, Math.Abs(balance - row.Balance), balance - row.Balance,
                    access.User.Id, "Saldo alterado na ficha do produto");
            else
            {
                row.Balance = balance;
                row.Version++;
            }
            if (profile is not null)
            {
                var details = await db.WaterProductProfiles.SingleOrDefaultAsync(item => item.Id == id
                    && item.CompanyId == row.CompanyId && item.BranchId == row.BranchId, ct);
                if (details is null)
                {
                    details = new() { Id = id, CompanyId = row.CompanyId, BranchId = row.BranchId };
                    db.WaterProductProfiles.Add(details);
                }
                details.Category = profile.Category;
                details.Packaging = profile.Packaging;
                details.Capacity = profile.Capacity;
                details.MinimumStock = profile.MinimumStock;
            }
        }
        else
        {
            if (product.Slug is "sst" or "dedetizacao" or "energia-solar" or "extintores")
            {
                if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
                if (product.Slug == "sst") await RequireUnlinkedWorkerAsync(id, ct);
                if (product.Slug == "energia-solar") await RequireUnlinkedSolarUnitAsync(id, ct);
            }
            var row = await LocalCatalog.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
            Check(row.Version, input.Version, row.Active);
            var detail = CompanyService.Text(input.Detail, Definition.DetailLabel, 300, false);
            if (product.Slug == "extintores" && row.Detail != detail
                && await db.ExtinguisherAssetProfiles.AnyAsync(item => item.Id == id && item.CompanyId == row.CompanyId && item.BranchId == row.BranchId, ct)
                && await DbScope.WorkshopCustodyAsync(db, row.CompanyId, row.BranchId, row.Id, ct))
                throw new InvalidData("Registre a entrega antes de alterar o local do extintor na oficina.");
            row.Name = name;
            row.Detail = detail;
            row.Version++;
        }
        security.Log(id, "cadastro.editar");
        await db.SaveChangesAsync(ct);
    }

    public async Task SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        Require(manage: true);
        if (Definition.Stock)
        {
            if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
            var row = await LocalStock.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
            if (row.Version != version) throw new ConcurrentEdit();
            if (row.Active == active) return;
            row.Active = active;
            row.Version++;
        }
        else
        {
            if ((product.Slug is "locacao" or "extintores" or "climatizacao" or "sst" or "dedetizacao" or "energia-solar") && !await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
            if (product.Slug == "sst") await RequireUnlinkedWorkerAsync(id, ct);
            if (product.Slug == "energia-solar") await RequireUnlinkedSolarUnitAsync(id, ct);
            var row = await LocalCatalog.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
            if (row.Version != version) throw new ConcurrentEdit();
            if (row.Active == active) return;
            if (product.Slug == "climatizacao" && await db.ClimateEquipment.AnyAsync(item => item.Id == row.Id, ct))
                throw new InvalidData("Altere a situação pela ficha do equipamento em Climatização.");
            if (!active && product.Slug == "locacao" && await DbScope.ActiveAssetReservationsAsync(db, row.CompanyId, row.BranchId, row.Code, ct))
                throw new InvalidData("Libere as reservas do equipamento antes de arquivar.");
            if (!active && product.Slug == "locacao" && await RentalAvailability.HoldsDuring(db, row.CompanyId, row.BranchId,
                RentalAvailability.Today, new DateOnly(2000, 1, 1), new DateOnly(2101, 1, 1)).AnyAsync(item => item.Code == row.Code, ct))
                throw new InvalidData("Cancele o bloqueio provisório antes de arquivar o equipamento.");
            if (!active && product.Slug == "locacao" && await db.RentalMaintenance.AnyAsync(item => item.CompanyId == row.CompanyId
                && item.BranchId == row.BranchId && item.AssetId == row.Id && item.Finished == null, ct))
                throw new InvalidData("Encerre a manutenção do equipamento antes de arquivar.");
            if (!active && product.Slug == "extintores" && await DbScope.WorkshopCustodyAsync(db, row.CompanyId, row.BranchId, row.Id, ct))
                throw new InvalidData("Registre a entrega do extintor antes de arquivar.");
            if (!active && product.Slug == "extintores"
                && await db.ExtinguisherAssetProfiles.AnyAsync(item => item.Id == id && item.CompanyId == row.CompanyId && item.BranchId == row.BranchId, ct)
                && await ExtinguisherAssets.HasScheduleAsync(db, row.CompanyId, row.BranchId, row.Id, ct))
                throw new InvalidData("Encerre as recargas programadas e os compromissos em aberto antes de arquivar o extintor.");
            if (!active && product.Slug == "dedetizacao" && await db.PestStockLots.AnyAsync(lot => lot.CompanyId == row.CompanyId
                && lot.BranchId == row.BranchId && lot.ProductId == row.Id && lot.Active, ct))
                throw new InvalidData("Arquive os lotes ativos deste produto antes de arquivar o cadastro.");
            row.Active = active;
            row.Version++;
        }
        security.Log(id, active ? "cadastro.restaurar" : "cadastro.arquivar");
        await db.SaveChangesAsync(ct);
    }

    private static void Check(int actual, int expected, bool active)
    {
        if (actual != expected) throw new ConcurrentEdit();
        if (!active) throw new InvalidData("Restaure o registro antes de editar.");
    }

    private async Task RequireUnlinkedWorkerAsync(Guid id, CancellationToken ct)
    {
        if (await db.SstWorkers.AnyAsync(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.Id == id, ct))
            throw new InvalidData("Altere o trabalhador pela ficha vinculada de Medicina e SST.");
    }

    private async Task RequireUnlinkedSolarUnitAsync(Guid id, CancellationToken ct)
    {
        if (await db.SolarConsumers.AnyAsync(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.Id == id, ct))
            throw new InvalidData("Altere o registro pela ficha da unidade consumidora.");
    }

    private static (int Balance, decimal Price) StockValues(int? balance, decimal? price)
    {
        if (balance is null or < 0 || price is null or < 0 or > 999999999999m || price != decimal.Round(price.Value, 2))
            throw new InvalidData("Informe um saldo não negativo e um preço com até duas casas decimais.");
        return (balance.Value, price.Value);
    }

    private WaterProductDetails? NormalizeWaterProduct(WaterProductInput? input)
    {
        if (input is null) return null;
        if (product.Slug != "agua-e-gas") throw new InvalidData("A ficha de produto é exclusiva de Água e Gás.");
        var category = CompanyService.Text(input.Category, "Categoria", 20);
        if (!WaterProductProfile.Categories.Contains(category)) throw new InvalidData("Selecione uma categoria de produto válida.");
        var packaging = CompanyService.Text(input.Packaging, "Embalagem", 100);
        var capacity = CompanyService.Text(input.Capacity, "Volume ou capacidade", 50, false);
        if (input.MinimumStock < 0) throw new InvalidData("O estoque mínimo deve ser um número inteiro não negativo.");
        return new(category, packaging, capacity.Length == 0 ? null : capacity, input.MinimumStock ?? 0);
    }

    private sealed record WaterProductDetails(string Category, string Packaging, string? Capacity, int MinimumStock);
}
