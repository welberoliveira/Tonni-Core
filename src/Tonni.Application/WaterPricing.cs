using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterPriceInput(Guid ProductId, string? District, DateOnly StartsOn, string? Exchange, string? WithoutExchange,
    string? SingleSale, string? DeliveryFee, int Version = 0);
public sealed record WaterPriceRow
{
    public required WaterPrice Price { get; init; }
    public required string ProductCode { get; init; }
    public required string ProductName { get; init; }
    public bool ProductActive { get; init; }
}
public sealed record WaterPricePage(IReadOnlyList<WaterPriceRow> Rows, bool More);
public sealed record WaterPriceTotals(decimal UnitPrice, decimal Fee, decimal Subtotal, decimal Total);
public sealed record WaterPriceChoice(Guid Id, string Code, string Name);

public sealed class WaterPricing(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Title = "Preços, taxas e áreas atendidas";
    public const int PageSize = 25;
    private const decimal MaximumMoney = 999999999999m;

    public bool MayManage => product.Slug == "agua-e-gas" && access.Unit.Administrator
        && access.Unit.Can(Permission.Operations) && access.Unit.Can(Permission.Finance);
    public static DateOnly Today => ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);

    private IQueryable<WaterPrice> Local => db.WaterPrices.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<StockItem> Products => db.Stock.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<WaterPriceRow> Rows =>
        from price in Local.AsNoTracking()
        join stock in Products.AsNoTracking() on price.ProductId equals stock.Id
        select new WaterPriceRow { Price = price, ProductCode = stock.Code, ProductName = stock.Name, ProductActive = stock.Active };

    public async Task<WaterPricePage> ListAsync(string? search, Guid? productId, string? status, int page, CancellationToken ct)
    {
        RequireRead();
        var rows = Rows;
        if (productId.HasValue) rows = rows.Where(row => row.Price.ProductId == productId.Value);
        if (status is "ativa" or "arquivada") rows = rows.Where(row => row.Price.Active == (status == "ativa"));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = CompanyService.Text(search, "Busca", 150);
            var key = DistrictKey(term);
            rows = rows.Where(row => row.ProductCode.Contains(term) || row.ProductName.Contains(term) || row.Price.DistrictKey.Contains(key));
        }
        var result = await rows.OrderBy(row => row.Price.DistrictKey).ThenBy(row => row.ProductCode).ThenByDescending(row => row.Price.StartsOn)
            .ThenBy(row => row.Price.Id).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToListAsync(ct);
        return new(result.Take(PageSize).ToArray(), result.Count > PageSize);
    }

    public async Task<IReadOnlyList<WaterPriceChoice>> ProductsAsync(bool includeArchived, CancellationToken ct)
    {
        RequireRead();
        return await Products.AsNoTracking().Where(row => includeArchived || row.Active).OrderBy(row => row.Code)
            .Select(row => new WaterPriceChoice(row.Id, row.Code, row.Name)).ToArrayAsync(ct);
    }

    public async Task<WaterPriceRow> DetailAsync(Guid id, CancellationToken ct)
    {
        RequireRead();
        return await Rows.SingleOrDefaultAsync(row => row.Price.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<WaterPriceTotals> PreviewAsync(Guid? id, WaterPriceInput input, string? mode, int quantity, CancellationToken ct)
    {
        RequireManage();
        var row = await PrepareAsync(id, input, tracking: false, ct);
        return Calculate(row, mode, quantity);
    }

    public async Task<Guid> SaveAsync(Guid? id, WaterPriceInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await PrepareAsync(id, input, tracking: true, ct);
        if (await Local.AnyAsync(price => price.Id != row.Id && price.ProductId == row.ProductId
            && price.DistrictKey == row.DistrictKey && price.StartsOn == row.StartsOn, ct))
            throw new ConcurrentEdit("Já existe uma tabela para este produto, bairro e início de vigência.");
        if (id.HasValue) row.Version++;
        else db.WaterPrices.Add(row);
        audit.Log(row.Id, id.HasValue ? "preco_entrega.editar" : "preco_entrega.criar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Local.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (active && !await Products.AnyAsync(item => item.Id == row.ProductId && item.Active, ct))
            throw new InvalidData("Restaure o produto antes de restaurar a tabela de preços.");
        row.Active = active;
        row.Version++;
        audit.Log(id, active ? "preco_entrega.restaurar" : "preco_entrega.arquivar");
        await db.SaveChangesAsync(ct);
    }

    public void RequireManage()
    {
        RequireRead();
        if (!MayManage) throw new AccessDenied();
    }

    private void RequireRead()
    {
        if (product.Slug != "agua-e-gas") throw new MissingRecord();
        access.Require(Permission.Operations);
        access.Require(Permission.Finance);
    }

    private async Task LockAsync(CancellationToken ct)
    {
        RequireManage();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task<WaterPrice> PrepareAsync(Guid? id, WaterPriceInput input, bool tracking, CancellationToken ct)
    {
        var row = id.HasValue
            ? await (tracking ? Local : Local.AsNoTracking()).SingleOrDefaultAsync(item => item.Id == id.Value, ct) ?? throw new MissingRecord()
            : new WaterPrice { CompanyId = access.CompanyId, BranchId = access.BranchId };
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (!row.Active) throw new InvalidData("Restaure a tabela de preços antes de editá-la.");
        if (!await Products.AnyAsync(item => item.Id == input.ProductId && item.Active, ct))
            throw new InvalidData("Escolha um produto ativo da filial.");
        var district = CompanyService.Text(input.District, "Área ou bairro", 100);
        var key = DistrictKey(district);
        if (key.Length is 0 or > 100) throw new InvalidData("Informe uma área ou bairro válido.");
        if (input.StartsOn.Year < 1000) throw new InvalidData("Informe o início da vigência.");
        if (id.HasValue && (row.ProductId != input.ProductId || row.District != district || row.StartsOn != input.StartsOn))
            throw new InvalidData("Cadastre outra tabela para mudar o produto, a área ou o início de vigência.");
        row.ProductId = input.ProductId;
        row.District = district;
        row.DistrictKey = key;
        row.StartsOn = input.StartsOn;
        row.Exchange = Money(input.Exchange, "Preço com troca");
        row.WithoutExchange = Money(input.WithoutExchange, "Preço sem troca");
        row.SingleSale = Money(input.SingleSale, "Venda avulsa");
        row.DeliveryFee = Money(input.DeliveryFee, "Taxa de entrega");
        return row;
    }

    internal static string DistrictKey(string name)
    {
        var letters = name.Normalize(NormalizationForm.FormD).Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark);
        return string.Join(' ', new string(letters.ToArray()).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
    }

    internal static decimal Money(string? input, string label)
    {
        if (!decimal.TryParse(input?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            || value < 0 || value > MaximumMoney || value != decimal.Round(value, 2))
            throw new InvalidData($"{label}: informe um valor não negativo com até duas casas decimais.");
        return value;
    }

    internal static WaterPriceTotals Calculate(WaterPrice row, string? mode, int quantity)
    {
        if (quantity < 1) throw new InvalidData("Informe pelo menos uma unidade no pedido.");
        var unit = mode switch
        {
            WaterOrderFields.Exchange => row.Exchange,
            WaterOrderFields.WithoutExchange => row.WithoutExchange,
            WaterOrderFields.SingleSale => row.SingleSale,
            _ => throw new InvalidData("Selecione uma modalidade de venda.")
        };
        return Totals(unit, row.DeliveryFee, quantity);
    }

    internal static Task<WaterPrice?> CurrentRateAsync(IQueryable<WaterPrice> rates, string districtKey, CancellationToken ct)
    {
        var today = Today;
        return rates.Where(row => row.Active && row.DistrictKey == districtKey && row.StartsOn <= today)
            .OrderByDescending(row => row.StartsOn).FirstOrDefaultAsync(ct);
    }

    internal static WaterPriceTotals Totals(decimal unit, decimal fee, int quantity)
    {
        var subtotal = unit * quantity;
        var total = subtotal + fee;
        if (total > MaximumMoney) throw new InvalidData("O valor total do pedido excede o limite aceito.");
        return new(unit, fee, subtotal, total);
    }
}
