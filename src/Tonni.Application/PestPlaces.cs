using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestAddressOption(Guid Id, Guid Client, string Name, string City, string State, string? Type)
{
    public string Label => string.Join(" · ", new[] { Name, City + "/" + State, Type }.Where(value => !string.IsNullOrWhiteSpace(value)));
}

public sealed class PestPlaces(TonniDb db, Access access)
{
    public static IReadOnlyList<string> Types { get; } = ["Residencial", "Comercial", "Industrial", "Institucional", "Área externa", "Outro"];

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord => rows.AsNoTracking()
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    internal IQueryable<PestServicePlace> Rows => Local(db.PestServicePlaces);

    public static string? ValidateType(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!Types.Contains(value)) throw new InvalidData("Selecione um tipo de local válido.");
        return value;
    }

    public async Task<PestAddressOption[]> OptionsAsync(Guid? retained, CancellationToken ct)
    {
        if (db.ProductSlug != "dedetizacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        access.RequireAdmin();
        var original = await ReadAsync(retained, ct);
        var options = await Local(db.ClientAddresses).Where(row => row.Active &&
            Local(db.ClientUnits).Any(client => client.Id == row.ClientUnitId && client.Active))
            .OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new PestAddressOption(row.Id, row.ClientUnitId, row.Name, row.City, row.State, row.PestType)).ToArrayAsync(ct);
        if (original is null) return options;
        var recorded = new PestAddressOption(original.AddressId, original.ClientUnitId, original.Name, original.City, original.State, original.Type);
        return [recorded, .. options.Where(row => row.Id != recorded.Id || row.Client != recorded.Client)];
    }

    public Task<PestServicePlace?> ReadAsync(Guid? id, CancellationToken ct) => id.HasValue
        ? Rows.SingleOrDefaultAsync(row => row.Id == id, ct) : Task.FromResult<PestServicePlace?>(null);

    internal async Task<PestServicePlace?> ResolveAsync(Guid client, Guid? address, Guid? retained, CancellationToken ct)
    {
        if (address == Guid.Empty) return null;
        var existing = retained.HasValue ? await Rows.AsTracking().SingleOrDefaultAsync(row => row.Id == retained, ct) : null;
        if (existing is not null && existing.ClientUnitId == client && (address is null || address == existing.AddressId)) return existing;
        if (address is null) return null;
        var source = await Local(db.ClientAddresses).SingleOrDefaultAsync(row => row.Id == address && row.ClientUnitId == client && row.Active, ct)
            ?? throw new InvalidData("Selecione um endereço ativo do cliente na filial atual.");
        var revision = await Rows.AsTracking().SingleOrDefaultAsync(row => row.AddressId == source.Id && row.AddressVersion == source.Version, ct);
        if (revision is not null) return revision;
        return new() { CompanyId = source.CompanyId, BranchId = source.BranchId, ClientUnitId = client, AddressId = source.Id,
            AddressVersion = source.Version, Name = source.Name, City = source.City, State = source.State, Type = source.PestType };
    }

    internal void Apply(IPestServicePlaceRecord record, PestServicePlace? place)
    {
        record.PlaceId = place?.Id;
        if (place is not null && db.Entry(place).State == EntityState.Detached)
            db.PestServicePlaces.Add(place);
    }
}
