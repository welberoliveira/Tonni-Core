using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalRateInput(Guid Operation, Guid Asset, DateOnly? StartsOn, string? Daily, string? Weekly, string? Fortnightly,
    string? Monthly, string? Freight, int Version = 0);
public sealed record RentalPackage(int Days, string Label, int Count, decimal Price);
public sealed record RentalRateTotal(int Days, int ChargedDays, IReadOnlyList<RentalPackage> Packages, decimal Subtotal, decimal Freight);
public sealed class RentalRateView
{
    public RentalRate Rate { get; init; } = null!;
    public string AssetCode { get; init; } = "";
    public string AssetName { get; init; } = "";
    public string Code => RecordCode.Format(Rate.Number, "TP");
    public bool AssetActive { get; init; }
}
public sealed record RentalRatePage(IReadOnlyList<RentalRateView> Rows, int Page, bool More);

public sealed class RentalPricing(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Title = "Tabela de preços por período";
    internal const decimal Maximum = 999_999_999_999m;
    public bool Manage => access.Unit.Administrator && access.Unit.Can(Permission.Operations) && access.Unit.Can(Permission.Finance);
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private IQueryable<CatalogItem> Assets => db.Catalog.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<RentalRate> Local => db.RentalRates.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    public void Require(bool manage = false)
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        access.Require(Permission.Finance);
        if (manage) access.RequireAdmin();
    }

    public async Task<IReadOnlyList<RentalOption>> AssetsAsync(Guid? existing, CancellationToken ct)
    {
        Require();
        return await Assets.Where(row => row.Active || row.Id == existing).OrderBy(row => row.Name).ThenBy(row => row.Code)
            .Select(row => new RentalOption(row.Id, row.Code + " · " + row.Name)).ToListAsync(ct);
    }

    private IQueryable<RentalRateView> Views() => from row in Local.AsNoTracking()
        join asset in Assets on row.AssetId equals asset.Id
        select new RentalRateView { Rate = row, AssetCode = asset.Code, AssetName = asset.Name, AssetActive = asset.Active };

    public async Task<RentalRatePage> ListAsync(Guid? asset, string? search, bool archived, int page, CancellationToken ct)
    {
        Require();
        var rows = Views().Where(row => row.Rate.Active != archived);
        if (asset.HasValue) rows = rows.Where(row => row.Rate.AssetId == asset);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, "TP");
            rows = rows.Where(row => row.Rate.Number == number || row.AssetCode.Contains(term) || row.AssetName.Contains(term));
        }
        page = Math.Clamp(page, 1, 2200);
        var list = await rows.OrderByDescending(row => row.Rate.StartsOn).ThenByDescending(row => row.Rate.Number)
            .Skip((page - 1) * RentalAvailability.PageSize).Take(RentalAvailability.PageSize + 1).ToListAsync(ct);
        return new(list.Take(RentalAvailability.PageSize).ToArray(), page, list.Count > RentalAvailability.PageSize);
    }

    public async Task<RentalRateView> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Views().SingleOrDefaultAsync(row => row.Rate.Id == id, ct) ?? throw new MissingRecord();
    }

    internal static decimal? OptionalMoney(string? input, string label) => string.IsNullOrWhiteSpace(input) ? null : WaterPricing.Money(input, label);
    internal static string Hash<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    internal static IQueryable<RentalRate> EffectiveRates(TonniDb db, Guid company, Guid branch, DateOnly day, Guid[] assets)
    {
        var rates = db.RentalRates.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && row.Active
            && row.StartsOn <= day && assets.Contains(row.AssetId));
        return rates.Where(row => !rates.Any(newer => newer.AssetId == row.AssetId && newer.StartsOn > row.StartsOn));
    }

    private static RentalRate Prepare(RentalRateInput input)
    {
        if (input.StartsOn is not { Year: >= 2000 and <= 2100 } day) throw new InvalidData("Informe o início de vigência entre 2000 e 2100.");
        var row = new RentalRate { AssetId = input.Asset, StartsOn = day, Daily = OptionalMoney(input.Daily, "Diária"),
            Weekly = OptionalMoney(input.Weekly, "Semana"), Fortnightly = OptionalMoney(input.Fortnightly, "Quinzena"),
            Monthly = OptionalMoney(input.Monthly, "Mês"), Freight = OptionalMoney(input.Freight, "Frete") ?? 0 };
        if (row.Daily is null && row.Weekly is null && row.Fortnightly is null && row.Monthly is null)
            throw new InvalidData("Informe pelo menos uma tarifa para locação.");
        if (new[] { row.Daily, row.Weekly, row.Fortnightly, row.Monthly }.Any(value => value == 0))
            throw new InvalidData("As tarifas informadas devem ser maiores que zero.");
        return row;
    }

    public async Task<RentalRateTotal> PreviewAsync(RentalRateInput input, int days, CancellationToken ct)
    {
        Require(manage: true);
        if (!await Assets.AnyAsync(row => row.Id == input.Asset && row.Active, ct)) throw new MissingRecord();
        return Calculate(Prepare(input), days);
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require(manage: true);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    public async Task<Guid> SaveAsync(Guid? id, RentalRateInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique a operação de gravação.");
        var values = Prepare(input);
        var hash = Hash(new { values.AssetId, values.StartsOn, values.Daily, values.Weekly, values.Fortnightly, values.Monthly, values.Freight });
        var row = await Local.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id is null && row is not null) return row.CreateHash == hash ? key : throw new ConcurrentEdit("O identificador já foi usado.");
        if (id.HasValue && row is null) throw new MissingRecord();
        if (!await Assets.AnyAsync(item => item.Active && item.Id == input.Asset, ct)) throw new MissingRecord();
        if (await Local.AnyAsync(item => item.AssetId == input.Asset && item.StartsOn == values.StartsOn && item.Id != key, ct))
            throw new ConcurrentEdit("Já existe uma tabela para este equipamento e início de vigência.");
        if (row is null)
        {
            row = new() { Id = key, CompanyId = Company, BranchId = Branch, AssetId = values.AssetId, StartsOn = values.StartsOn, CreateHash = hash };
            db.RentalRates.Add(row);
        }
        else
        {
            if (row.Version != input.Version) throw new ConcurrentEdit();
            if (!row.Active || row.AssetId != values.AssetId || row.StartsOn != values.StartsOn)
                throw new InvalidData("Edite uma tabela ativa e mantenha o equipamento e o início de vigência. Para outra vigência, cadastre uma tabela.");
            row.Version++;
        }
        row.Daily = values.Daily;
        row.Weekly = values.Weekly;
        row.Fortnightly = values.Fortnightly;
        row.Monthly = values.Monthly;
        row.Freight = values.Freight;
        audit.Log(key, id.HasValue ? "locacao.tarifa_editar" : "locacao.tarifa_cadastrar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task SetActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Local.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (active && !await Assets.AnyAsync(item => item.Active && item.Id == row.AssetId, ct))
            throw new InvalidData("Restaure o equipamento antes de restaurar a tabela.");
        row.Active = active;
        row.Version++;
        audit.Log(id, active ? "locacao.tarifa_restaurar" : "locacao.tarifa_arquivar");
        await db.SaveChangesAsync(ct);
    }

    internal static RentalRateTotal Calculate(RentalRate row, int days)
    {
        if (days is < 1 or > 365) throw new InvalidData("Informe entre 1 e 365 dias.");
        var packages = new (int Days, string Name, decimal? Price)[]
            { (30, "Mês", row.Monthly), (15, "Quinzena", row.Fortnightly), (7, "Semana", row.Weekly), (1, "Diária", row.Daily) }
            .Where(item => item.Price.HasValue).ToArray();
        if (packages.Length == 0) throw new InvalidData("Cadastre pelo menos uma tarifa para este equipamento.");
        var totals = new (decimal Cost, int ChargedDays, int Packages, int Choice)[days + 1];
        for (var required = 1; required <= days; required++)
        {
            totals[required] = (decimal.MaxValue, int.MaxValue, int.MaxValue, 0);
            for (var index = 0; index < packages.Length; index++)
            {
                var package = packages[index];
                var previous = totals[Math.Max(0, required - package.Days)];
                var candidate = (Cost: previous.Cost + package.Price!.Value, ChargedDays: previous.ChargedDays + package.Days,
                    Packages: previous.Packages + 1, Choice: index);
                if ((candidate.Cost, candidate.ChargedDays, candidate.Packages).CompareTo((totals[required].Cost, totals[required].ChargedDays, totals[required].Packages)) < 0)
                    totals[required] = candidate;
            }
        }
        var used = new int[packages.Length];
        for (var remaining = days; remaining > 0; remaining -= packages[totals[remaining].Choice].Days) used[totals[remaining].Choice]++;
        var parts = packages.Select((item, index) => new RentalPackage(item.Days, item.Name, used[index], item.Price!.Value))
            .Where(item => item.Count > 0).ToArray();
        if (totals[days].Cost + row.Freight > Maximum) throw new InvalidData("O valor calculado excede o limite do orçamento.");
        return new(days, totals[days].ChargedDays, parts, totals[days].Cost, row.Freight);
    }
}
