using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPortalWorkerInput(Guid? Site, Guid? Role, string? Name, string? Registration, DateOnly? Admission, int Version = 0);
public sealed record SstPortalWorker
{
    public Guid Id { get; init; }
    public string Name { get; init; } = "";
    public string Registration { get; init; } = "";
    public Guid Site { get; init; }
    public string Establishment { get; init; } = "";
    public Guid Role { get; init; }
    public string Function { get; init; } = "";
    public DateOnly? Admission { get; init; }
    public int Version { get; init; }
    public bool Active { get; init; }
    public SstPortalWorkerInput Input => new(Site, Role, Name, Registration, Admission, Version);
}
public sealed record SstPortalWorkerPage(IReadOnlyList<SstPortalWorker> Workers, bool HasNext);
public sealed record SstPortalOptions(IReadOnlyList<SstChoice> Sites, IReadOnlyList<SstChoice> Roles);
public sealed record SstPortalDocumentInput(Guid Operation, Guid? Worker, string? Title, string? Category,
    DateOnly? StartsOn, DateOnly? EndsOn, int Version = 0);
public sealed record SstPortalCompany(Guid Id, string Code, string Name, string Employer);

public sealed class SstThirdPartyPortal(TonniDb db, Access access, AccessService audit, SstStructure structure, SstArchive archive)
{
    private const int PageSize = 25;
    public IReadOnlyList<string> Categories => SstArchive.ThirdPartyCategories;
    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private IQueryable<SstPortalWorker> WorkerRows(SstThirdParty party) =>
        from worker in SstThirdPartyAccess.OwnWorkers(db, access, party)
        join item in Local(db.Catalog).AsNoTracking() on worker.Id equals item.Id
        join site in Local(db.SstEstablishments).AsNoTracking() on worker.EstablishmentId equals site.Id
        join role in Local(db.SstRoles).AsNoTracking() on worker.RoleId equals role.Id
        select new SstPortalWorker
        {
            Id = worker.Id, Name = item.Name, Registration = item.Code, Site = site.Id, Establishment = site.Name, Role = role.Id,
            Function = role.Name, Admission = worker.AdmittedOn, Version = item.Version, Active = item.Active
        };

    public async Task<SstPortalCompany> CompanyAsync(CancellationToken ct)
    {
        var party = await SstThirdPartyAccess.RequireAsync(db, access, false, ct);
        var employer = await (from unit in Local(db.ClientUnits).AsNoTracking() join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                              where unit.Id == party.ClientUnitId select client.Name).SingleAsync(ct);
        return new(party.Id, RecordCode.Format(party.SequenceNumber, "TR"), party.Name, employer);
    }

    public async Task<SstPortalWorkerPage> WorkersAsync(string? search, int page, CancellationToken ct)
    {
        var party = await SstThirdPartyAccess.RequireAsync(db, access, false, ct);
        var term = CompanyService.Text(search, "Busca", 120, false);
        var rows = WorkerRows(party);
        if (term.Length > 0) rows = rows.Where(worker => worker.Name.Contains(term) || worker.Registration.Contains(term));
        var items = await rows.OrderBy(row => row.Name).ThenBy(row => row.Id).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize)
            .Take(PageSize + 1).ToArrayAsync(ct);
        audit.Log(party.Id, "sst.terceiro_trabalhador_listar");
        await db.SaveChangesAsync(ct);
        return new(items.Take(PageSize).ToArray(), items.Length > PageSize);
    }

    public async Task<SstPortalWorker> WorkerAsync(Guid id, CancellationToken ct)
    {
        var party = await SstThirdPartyAccess.RequireAsync(db, access, false, ct);
        var worker = await FindWorkerAsync(party, id, ct);
        audit.Log(id, "sst.terceiro_trabalhador_consultar");
        await db.SaveChangesAsync(ct);
        return worker;
    }

    public async Task<SstPortalOptions> OptionsAsync(CancellationToken ct)
    {
        var party = await SstThirdPartyAccess.RequireAsync(db, access, false, ct);
        var sites = Local(db.SstEstablishments).AsNoTracking().Where(site => site.ClientUnitId == party.ClientUnitId && site.Active);
        var choices = await sites.OrderBy(site => site.Name).ThenBy(site => site.Id).Select(site => new SstChoice(site.Id, site.Name, null)).ToArrayAsync(ct);
        var roles = await (from role in Local(db.SstRoles).AsNoTracking()
                           join site in sites on role.EstablishmentId equals site.Id
                           where role.Active orderby role.Sector, role.Name, role.Id
                           select new SstChoice(role.Id, role.Sector + " · " + role.Name, site.Id)).ToArrayAsync(ct);
        return new(choices, roles);
    }

    public async Task<Guid> SaveWorkerAsync(Guid? id, SstPortalWorkerInput input, CancellationToken ct)
    {
        var party = await SstThirdPartyAccess.RequireAsync(db, access, true, ct);
        if (id is Guid existing) await FindWorkerAsync(party, existing, ct);
        var site = await structure.ActiveEstablishmentAsync(input.Site, ct);
        if (site.ClientUnitId != party.ClientUnitId) throw new InvalidData("Selecione um estabelecimento do empregador vinculado.");
        var worker = await structure.SaveWorkerAsync(id, new()
        {
            Parent = site.Id, Role = input.Role, Name = input.Name, Code = input.Registration, Employment = SstStructure.ThirdPartyEmployment,
            ThirdPartyId = party.Id, AdmittedOn = input.Admission, Version = input.Version
        }, linkLegacy: false, ct);
        if (!id.HasValue) db.SstWorkers.Local.Single(row => row.Id == worker).ThirdPartyAuthorId = access.User.Id;
        audit.Log(worker, id.HasValue ? "sst.terceiro_trabalhador_editar" : "sst.terceiro_trabalhador_cadastrar", detail: party.Id.ToString("D"));
        await db.SaveChangesAsync(ct);
        return worker;
    }

    public async Task<SstArchivePage> DocumentsAsync(Guid? worker, int page, CancellationToken ct)
    {
        var party = await SstThirdPartyAccess.RequireAsync(db, access, false, ct);
        if (worker is Guid id) await FindWorkerAsync(party, id, ct);
        return await archive.ThirdPartyPageAsync(party, worker, page, ct);
    }

    public async Task<SstArchiveDetail> DocumentAsync(Guid id, CancellationToken ct)
    {
        var party = await SstThirdPartyAccess.RequireAsync(db, access, false, ct);
        return await archive.ThirdPartyDetailAsync(party, id, ct);
    }

    public async Task<Guid> SaveDocumentAsync(Guid? id, SstPortalDocumentInput input, Upload? upload, CancellationToken ct)
    {
        var party = await SstThirdPartyAccess.RequireAsync(db, access, true, ct);
        return await archive.SaveThirdPartyDocumentAsync(party, id,
            new(input.Operation, party.ClientUnitId, null, input.Worker, input.Title, input.Category, input.StartsOn, input.EndsOn,
                Version: input.Version), upload, ct);
    }

    public async Task<SstArchiveFile> FileAsync(Guid id, int revision, bool preview, CancellationToken ct)
    {
        var party = await SstThirdPartyAccess.RequireAsync(db, access, false, ct);
        return await archive.ThirdPartyFileAsync(party, id, revision, preview, ct);
    }

    private async Task<SstPortalWorker> FindWorkerAsync(SstThirdParty party, Guid id, CancellationToken ct) =>
        await WorkerRows(party).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
}
