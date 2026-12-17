using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateSiteMaintenanceVerificationAddress(string Address);
public sealed record ClimateSiteMaintenanceVerification(string Code, DateOnly Issued, DateOnly ValidUntil, string Status, string? ReplacementCode);
public sealed record ClimateSiteMaintenanceRevocation(string? Reason);
public sealed record ClimateSiteMaintenancePortfolioRow(Guid PlaceId, string Place, string Client, ClimateSiteMaintenanceRow Edition);
public sealed record ClimateSiteMaintenancePortfolio(IReadOnlyList<ClimateSiteMaintenancePortfolioRow> Rows, int Page, bool More);
public sealed record ClimateSiteMaintenancePlaces(IReadOnlyList<ClimateSiteMaintenanceSite> Rows, int Page, bool More);

public sealed partial class ClimateSiteMaintenance
{
    public const string PortfolioPath = "/planos-emitidos";
    public const string VerificationPath = "/verificar-plano";
    public static IReadOnlyList<string> Statuses { get; } = ["Vigente", "Vencido", "Substituído", "Revogado"];

    internal static string? Code(ushort? number) => number.HasValue ? RecordCode.Format(number.Value, Prefix) : null;
    internal static string EditionStatus(DateOnly valid, DateTimeOffset? revoked, ushort? replacement) =>
        revoked.HasValue ? "Revogado" : replacement.HasValue ? "Substituído" :
        valid < ClimateAgenda.LocalDay(DateTimeOffset.UtcNow) ? "Vencido" : "Vigente";

    private sealed class SiteSource
    {
        public Guid Id { get; init; }
        public Guid ClientId { get; init; }
        public string Name { get; init; } = "";
        public string Client { get; init; } = "";
        public string Address { get; init; } = "";
        public bool Active { get; init; }
    }

    private IQueryable<SiteSource> Sites =>
        from location in Local(db.ClimatePlaces).AsNoTracking()
        join unit in Local(db.ClientUnits).AsNoTracking() on location.ClientUnitId equals unit.Id
        join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
        where client.CompanyId == location.CompanyId
        select new SiteSource
        {
            Id = location.Id, ClientId = unit.Id, Name = location.Name, Client = client.Name, Address = location.Address,
            Active = location.Active && unit.Active
        };

    private IQueryable<ClimateSiteMaintenanceRow> Summaries(IQueryable<ClimateSiteMaintenanceEdition> source) =>
        from row in source
        select new ClimateSiteMaintenanceRow(row.Id, row.Number, row.Category, row.ValidUntil, row.IncludesCost,
            row.Signed, row.Author, row.Issued, row.Revoked, Editions.AsNoTracking()
                .Where(next => next.PlaceId == row.PlaceId && next.IncludesCost == row.IncludesCost && next.ReplacesId == row.Id)
                .Select(next => (ushort?)next.Number).FirstOrDefault(), row.RevocationReason);

    public async Task<ClimateSiteMaintenancePortfolio> PortfolioAsync(string? search, string? status, int page, CancellationToken ct)
    {
        Require();
        search = CompanyService.Text(search, "Busca", 150, false);
        status = status?.Trim();
        if (!string.IsNullOrEmpty(status) && !Statuses.Contains(status)) throw new InvalidData("Selecione uma situação válida.");
        page = Math.Clamp(page, 1, 10000);
        var finance = Finance;
        var code = RecordCode.Parse(search, Prefix);
        var today = Today;
        var editions = Editions.AsNoTracking();
        var matches = from row in editions
                      join site in Sites on row.PlaceId equals site.Id
                      where (finance || !row.IncludesCost) &&
                          (search == "" || site.Name.Contains(search) || site.Client.Contains(search) || row.Number == code)
                      let replacement = editions.Where(next => next.PlaceId == row.PlaceId &&
                          next.IncludesCost == row.IncludesCost && next.ReplacesId == row.Id)
                          .Select(next => (ushort?)next.Number).FirstOrDefault()
                      where status == null || status == "" ||
                          (status == "Revogado" && row.Revoked != null) ||
                          (status == "Substituído" && row.Revoked == null && replacement != null) ||
                          (status == "Vencido" && row.Revoked == null && replacement == null && row.ValidUntil < today) ||
                          (status == "Vigente" && row.Revoked == null && replacement == null && row.ValidUntil >= today)
                      orderby row.Number descending
                      select new ClimateSiteMaintenancePortfolioRow(site.Id, site.Name, site.Client,
                          new(row.Id, row.Number, row.Category, row.ValidUntil, row.IncludesCost, row.Signed,
                              row.Author, row.Issued, row.Revoked, replacement));
        var found = await matches.Skip((page - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        return new(found.Take(PageSize).ToArray(), page, found.Length > PageSize);
    }

    public async Task<ClimateSiteMaintenancePlaces> IssuancePlacesAsync(string? search, int page, CancellationToken ct)
    {
        Require(true);
        search = CompanyService.Text(search, "Busca", 150, false);
        page = Math.Clamp(page, 1, 10000);
        var sites = await Sites.Where(site => site.Active &&
                (search == "" || site.Name.Contains(search) || site.Client.Contains(search)))
            .OrderBy(site => site.Client).ThenBy(site => site.Name).ThenBy(site => site.Id)
            .Skip((page - 1) * PageSize).Take(PageSize + 1)
            .Select(site => new ClimateSiteMaintenanceSite(site.Id, site.ClientId, site.Name, site.Client, site.Address, site.Active))
            .ToArrayAsync(ct);
        return new(sites.Take(PageSize).ToArray(), page, sites.Length > PageSize);
    }

    public async Task RevokeAsync(Guid place, Guid id, string? reason, CancellationToken ct)
    {
        Require(true);
        var why = CompanyService.Text(reason, "Motivo da revogação", 400, true);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var selected = Editions.Where(row => row.PlaceId == place && row.Id == id);
        var row = await selected.Select(row => new { row.IncludesCost, row.Revoked, row.RevocationReason })
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        if (row.IncludesCost && !Finance) throw new AccessDenied();
        if (row.Revoked.HasValue)
        {
            if (row.RevocationReason == why) return;
            throw new ConcurrentEdit("Esta emissão já foi revogada.");
        }
        var revoked = DateTimeOffset.UtcNow;
        await selected.ExecuteUpdateAsync(change => change.SetProperty(item => item.Revoked, revoked)
            .SetProperty(item => item.RevocationReason, why), ct);
        await LogAsync(id, "clima.plano_local_revogar", ct);
    }

    public async Task<ClimateSiteMaintenanceVerification> VerifyAsync(string? code, CancellationToken ct)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        var normalized = code?.Trim().ToLowerInvariant();
        if (!DocumentShareTokens.IsCode(normalized)) throw new MissingRecord();
        var hash = DocumentShareTokens.Hash(normalized!);
        var editions = db.ClimateSiteMaintenanceEditions.IgnoreQueryFilters().AsNoTracking();
        var result = await (from row in editions
                            where row.VerificationHash == hash
                            select new
                            {
                                row.Number, row.Issued, row.ValidUntil, row.Revoked,
                                Replacement = editions.Where(next => next.CompanyId == row.CompanyId && next.BranchId == row.BranchId
                                    && next.PlaceId == row.PlaceId && next.IncludesCost == row.IncludesCost && next.ReplacesId == row.Id)
                                    .Select(next => (ushort?)next.Number).FirstOrDefault()
                            }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        return new(Code(result.Number)!, ClimateAgenda.LocalDay(result.Issued), result.ValidUntil,
            EditionStatus(result.ValidUntil, result.Revoked, result.Replacement), Code(result.Replacement));
    }
}
