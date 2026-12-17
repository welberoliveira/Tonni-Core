using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarCatalogInput(Guid Operation, string? Category, string? Name, string? Manufacturer, string? Model, string? Supplier,
    decimal? PowerWatts, decimal? Area, decimal? Price, int Version = 0);
public sealed class SolarCatalogView
{
    public Guid Id { get; init; }
    public ushort Number { get; init; }
    public string Code => RecordCode.Format(Number, "IT");
    public string Category { get; init; } = "";
    public string Name { get; init; } = "";
    public string Manufacturer { get; init; } = "";
    public string Model { get; init; } = "";
    public string Supplier { get; init; } = "";
    public decimal? PowerWatts { get; init; }
    public decimal? Area { get; init; }
    public decimal? Price { get; init; }
    public bool Active { get; init; }
    public int Version { get; init; }
}
public sealed record SolarEngineeringOption(Guid Id, string Label);

public sealed partial class SolarEngineering(TonniDb db, Access access, AccessService audit, Product product, WorkService work,
    ExternalEstimates estimates, IDataProtectionProvider protection, FileVerification verification)
{
    public const string Module = "Módulo";
    public const string Inverter = "Inversor";
    public const string Structure = "Estrutura";
    public const string Service = "Serviço";
    public const int PageSize = 25;
    public static IReadOnlyList<string> Categories { get; } = [Module, Inverter, Structure, Service];
    public bool Finance => access.Unit.Can(Permission.Finance);
    public bool Manage => access.Unit.Administrator && access.Unit.Can(Permission.Operations);
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private Guid Actor => access.User.Id;
    internal static DateOnly Today => DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)).Date);

    public void Require(bool manage = false)
    {
        if (product.Slug != "energia-solar") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    private IQueryable<T> Within<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    private async Task LockAsync(CancellationToken ct, bool manage = false)
    {
        Require(manage);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private IQueryable<SolarCatalogView> Items()
    {
        var finance = Finance;
        return Within(db.SolarCatalogItems).AsNoTracking().Select(row => new SolarCatalogView
        {
            Id = row.Id, Number = row.Number, Name = row.Name, Category = row.Category, Manufacturer = row.Manufacturer, Model = row.Model,
            Supplier = row.Supplier, PowerWatts = row.PowerWatts, Area = row.AreaSquareMeters, Price = finance ? row.ReferencePrice : null,
            Active = row.Active, Version = row.Version
        });
    }

    public async Task<SolarPage<SolarCatalogView>> ListItemsAsync(string? search, string? category, bool archived, int page, CancellationToken ct)
    {
        Require();
        var rows = Items().Where(row => row.Active != archived);
        if (Categories.Contains(category)) rows = rows.Where(row => row.Category == category);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length != 0)
        {
            var sequence = RecordCode.Parse(term, "IT");
            rows = rows.Where(row => row.Number == sequence || row.Name.Contains(term) || row.Manufacturer.Contains(term)
                || row.Supplier.Contains(term) || row.Model.Contains(term));
        }
        return await PageAsync(rows.OrderBy(row => row.Category).ThenBy(row => row.Name).ThenBy(row => row.Number), page, ct);
    }

    public async Task<SolarCatalogView> ReadItemAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Items().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<IReadOnlyList<SolarEngineeringOption>> ModulesAsync(CancellationToken ct)
    {
        Require();
        var options = await Within(db.SolarCatalogItems).AsNoTracking()
            .Where(row => row.Active && row.Category == Module && row.PowerWatts.HasValue && row.AreaSquareMeters.HasValue)
            .OrderBy(row => row.Name).ThenBy(row => row.Number).Select(row => new { row.Id, row.Number, row.Name, row.PowerWatts }).ToListAsync(ct);
        return options.Select(row => new SolarEngineeringOption(row.Id, $"{RecordCode.Format(row.Number, "IT")} · {row.Name} · {row.PowerWatts:0.##} W")).ToArray();
    }

    public async Task<Guid> SaveItemAsync(Guid? id, SolarCatalogInput input, CancellationToken ct)
    {
        await LockAsync(ct, manage: true);
        var key = Key(id ?? input.Operation);
        if (!Categories.Contains(input.Category)) throw new InvalidData("Selecione uma categoria do catálogo.");
        var category = input.Category!;
        var name = CompanyService.Text(input.Name, "Nome", 150);
        var manufacturer = CompanyService.Text(input.Manufacturer, "Fabricante", 100, false);
        var model = CompanyService.Text(input.Model, "Modelo", 100, false);
        var supplier = CompanyService.Text(input.Supplier, "Fornecedor", 150, false);
        var power = category is Module or Inverter ? Measure(input.PowerWatts, .01m, 99_999_999, 2, "a potência")
            : input.PowerWatts.HasValue ? throw new InvalidData("Informe potência apenas para módulos e inversores.") : (decimal?)null;
        var area = category == Module ? Measure(input.Area, .001m, 99_999, 3, "a área do módulo")
            : input.Area.HasValue ? throw new InvalidData("Informe área apenas para módulos.") : (decimal?)null;
        if (input.Price.HasValue && !Finance) throw new AccessDenied();
        var price = input.Price.HasValue ? Measure(input.Price, 0, 999_999_999_999m, 2, "o preço de referência") : (decimal?)null;
        var existing = await Within(db.SolarCatalogItems).SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id.HasValue && existing is null) throw new MissingRecord();
        var fingerprint = Fingerprint(new { category, name, manufacturer, model, supplier, power, area, price });
        if (existing is not null && !id.HasValue)
            return Replay(key, fingerprint, existing.CreateHash);
        if (existing is not null)
        {
            CheckVersion(existing.Version, input.Version);
            if (!existing.Active) throw new InvalidData("Restaure o item antes de editar.");
        }
        if (await Within(db.SolarCatalogItems).AnyAsync(row => row.Id != key && row.Category == category && row.Name == name
            && row.Manufacturer == manufacturer && row.Model == model && row.Supplier == supplier, ct))
            throw new ConcurrentEdit("Já existe um item com essa identificação na filial.");
        var item = existing ?? new SolarCatalogItem { Id = key, CompanyId = Company, BranchId = Branch, CreateHash = fingerprint };
        if (existing is null) db.SolarCatalogItems.Add(item);
        else item.Version++;
        item.Name = name;
        item.Category = category;
        item.Manufacturer = manufacturer;
        item.Model = model;
        item.Supplier = supplier;
        item.PowerWatts = power;
        item.AreaSquareMeters = area;
        if (Finance) item.ReferencePrice = price;
        audit.Log(key, id.HasValue ? "solar.item_editar" : "solar.item_cadastrar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task SetItemActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await LockAsync(ct, manage: true);
        var row = await Within(db.SolarCatalogItems).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        CheckVersion(row.Version, version);
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        audit.Log(id, active ? "solar.item_restaurar" : "solar.item_arquivar");
        await db.SaveChangesAsync(ct);
    }

    private static void CheckVersion(int actual, int given)
    {
        if (actual != given) throw new ConcurrentEdit();
    }

    private static Guid Key(Guid value) => value != Guid.Empty ? value : throw new InvalidData("Informe um identificador da operação.");
    private static Guid Replay(Guid id, string current, string previous) => current == previous ? id
        : throw new ConcurrentEdit("O identificador já foi usado com outros dados.");
    private static string Fingerprint<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    private static decimal Measure(decimal? value, decimal low, decimal high, int places, string label) =>
        value is decimal number && number >= low && number <= high && number == decimal.Round(number, places) ? number
            : throw new InvalidData($"Informe {label} de {low.ToString(CultureInfo.CurrentCulture)} a {high.ToString(CultureInfo.CurrentCulture)}, com até {places} casas decimais.");

    private static async Task<SolarPage<T>> PageAsync<T>(IQueryable<T> query, int page, CancellationToken ct)
    {
        var rows = await query.Skip((Math.Clamp(page, 1, 2000) - 1) * PageSize).Take(PageSize + 1).ToListAsync(ct);
        return new(rows.Take(PageSize).ToArray(), rows.Count > PageSize);
    }
}
