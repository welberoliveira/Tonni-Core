using System.Globalization;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstFapInput(Guid Operation, Guid Company, Guid Branch, Guid? Establishment = null, int? Year = null,
    string? Factor = null, DateOnly? ConsultedOn = null, string? Reference = null, bool Blocked = false,
    bool SuspendedEffect = false, int Version = 0);

public sealed record SstFapStatusInput(Guid Operation, Guid Company, Guid Branch, int Version, bool Archived);
public sealed record SstFapScope(Guid Company, string CompanyName, Guid Branch, string BranchName);

public sealed record SstFapEntry(Guid Establishment, string Site, string Employer, int Year, int Version, decimal Factor, DateOnly ConsultedOn,
    string Reference, bool Blocked, bool SuspendedEffect, bool Archived, string Change, string Author, DateTimeOffset Created);

public sealed record SstFapPage(IReadOnlyList<SstFapEntry> Rows, bool HasNext);
public sealed record SstFapDetail(SstFapEntry Current, IReadOnlyList<SstFapEntry> History);
public sealed record SstFapPanel(bool HasEstablishment, IReadOnlyList<SstFapEntry> Records);

public sealed class SstFapRecords(TonniDb db, Access access, AccessService audit, SstAgenda agenda)
{
    public const string Path = "/fap";
    public const string Title = "Fator Acidentário de Prevenção";
    private const int FirstYear = 2010;
    private const int PageSize = 25;
    private const string Created = "Cadastro";
    private const string Corrected = "Correção";
    private const string Archived = "Arquivamento";
    private const string Restored = "Restauração";

    public static bool CanRead(AllowedUnit unit) => unit.Can(Permission.Operations) && unit.Can(Permission.Reports) && unit.Can(Permission.Finance);
    public bool MayRead => db.ProductSlug == "sst" && access.Current is { } unit && CanRead(unit);
    public bool MayManage => MayRead && access.Unit.Administrator;
    public SstFapScope Scope => new(access.CompanyId, access.Unit.Company, access.BranchId, access.Unit.Branch);
    public static int MaximumYear => SstEsocialProfiles.Today.Year + 1;
    private IQueryable<SstFapRevision> Revisions => Local(db.SstFapRevisions.AsNoTracking());

    public void RequireRead()
    {
        if (db.ProductSlug != "sst") throw new MissingRecord();
        if (!MayRead) throw new AccessDenied();
    }

    public async Task<IReadOnlyList<SstEmployerSiteOption>> SiteOptionsAsync(bool activeOnly, CancellationToken ct)
    {
        RequireRead();
        return (await agenda.SitesAsync(activeOnly, ct)).Select(site =>
            new SstEmployerSiteOption(site.Id, site.EmployerId, site.Employer, site.EmployerGroup, site.Establishment)).ToArray();
    }

    public async Task<SstFapPage> ListAsync(Guid? establishment, int? year, bool archived, int page, CancellationToken ct)
    {
        RequireRead();
        if (year.HasValue) ValidateYear(year.Value);
        var filtered = Current(establishment).Where(row => row.Archived == archived && (!year.HasValue || row.Year == year));
        var rows = await Directory(filtered).OrderByDescending(item => item.Record.Year).ThenBy(item => item.Employer).ThenBy(item => item.Site)
            .ThenBy(item => item.Record.EstablishmentId).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1)
            .Select(Entry).ToArrayAsync(ct);
        await LogAsync(access.BranchId, "sst.fap_listar", ct);
        return new(rows.Take(PageSize).ToArray(), rows.Length > PageSize);
    }

    public async Task<SstFapDetail> ReadAsync(Guid establishment, int year, CancellationToken ct)
    {
        RequireRead();
        var history = await Directory(Revisions.Where(row => row.EstablishmentId == establishment && row.Year == year))
            .OrderByDescending(item => item.Record.Version).Select(Entry).ToArrayAsync(ct);
        if (history.Length == 0) throw new MissingRecord();
        await LogAsync(establishment, "sst.fap_consultar", ct);
        return new(history[0], history);
    }

    public async Task<IReadOnlyList<SstFapEntry>> PanelRowsAsync(Guid establishment, int from, int through, CancellationToken ct)
    {
        RequireRead();
        var rows = await Directory(Current(establishment).Where(row => !row.Archived && row.Year >= from && row.Year <= through))
            .OrderByDescending(item => item.Record.Year).Select(Entry).ToArrayAsync(ct);
        await LogAsync(establishment, "sst.fap_consultar_painel", ct);
        return rows;
    }

    public async Task<(Guid Establishment, int Year, int Version)> SaveAsync(Guid? originalSite, int? originalYear, SstFapInput input, CancellationToken ct)
    {
        await LockAsync(input.Operation, input.Company, input.Branch, ct);
        if (input.Establishment is not Guid site || site == Guid.Empty || input.Year is not int year)
            throw new InvalidData("Selecione o estabelecimento e o ano de vigência.");
        ValidateYear(year);
        var editing = originalSite.HasValue;
        if (editing && (originalSite != site || originalYear != year))
            throw new InvalidData("O estabelecimento e o ano de vigência são definidos no cadastro.");
        if (input.ConsultedOn is not { Year: >= FirstYear } day || day > SstEsocialProfiles.Today)
            throw new InvalidData("Informe uma data de consulta válida até hoje.");
        var factor = ParseFactor(input.Factor);
        var reference = CompanyService.Text(input.Reference, "Referência do extrato", 200, false);
        var change = editing ? Corrected : Created;
        if (await Revisions.SingleOrDefaultAsync(row => row.OperationId == input.Operation, ct) is { } saved)
        {
            if (saved.EstablishmentId != site || saved.Year != year || saved.Version - 1 != input.Version || saved.Change != change
                || saved.Factor != factor || saved.ConsultedOn != day || saved.Reference != reference
                || saved.Blocked != input.Blocked || saved.SuspendedEffect != input.SuspendedEffect) throw new ConcurrentEdit("Esse envio já foi usado com outros dados.");
            return (saved.EstablishmentId, saved.Year, saved.Version);
        }

        await RequireActiveSiteAsync(site, ct);
        var current = await LatestAsync(site, year, ct);
        if (editing && current is null) throw new MissingRecord();
        if (!editing && current is not null) throw new ConcurrentEdit("Já existe um registro de FAP para este estabelecimento e ano.");
        if (current?.Archived == true) throw new InvalidData("Restaure o registro arquivado antes de editar.");
        if (input.Version != (current?.Version ?? 0)) throw new ConcurrentEdit();

        var revision = NewRevision(site, year, input.Operation, input.Version, change);
        revision.Factor = factor;
        revision.ConsultedOn = day;
        revision.Reference = reference;
        revision.Blocked = input.Blocked;
        revision.SuspendedEffect = input.SuspendedEffect;
        db.SstFapRevisions.Add(revision);
        await LogAsync(revision.Id, editing ? "sst.fap_corrigir" : "sst.fap_registrar", ct);
        return (site, year, revision.Version);
    }

    public async Task ChangeStatusAsync(Guid establishment, int year, SstFapStatusInput input, CancellationToken ct)
    {
        await LockAsync(input.Operation, input.Company, input.Branch, ct);
        var change = input.Archived ? Archived : Restored;
        if (await Revisions.SingleOrDefaultAsync(row => row.OperationId == input.Operation, ct) is { } saved)
        {
            if (saved.EstablishmentId != establishment || saved.Year != year || saved.Version - 1 != input.Version || saved.Change != change)
                throw new ConcurrentEdit("Esse envio já foi usado com outros dados.");
            return;
        }
        var current = await LatestAsync(establishment, year, ct) ?? throw new MissingRecord();
        if (current.Version != input.Version) throw new ConcurrentEdit();
        if (current.Archived == input.Archived) return;
        if (!input.Archived) await RequireActiveSiteAsync(establishment, ct);
        var revision = NewRevision(establishment, year, input.Operation, current.Version, change);
        revision.Factor = current.Factor;
        revision.ConsultedOn = current.ConsultedOn;
        revision.Reference = current.Reference;
        revision.Blocked = current.Blocked;
        revision.SuspendedEffect = current.SuspendedEffect;
        revision.Archived = input.Archived;
        db.SstFapRevisions.Add(revision);
        await LogAsync(revision.Id, input.Archived ? "sst.fap_arquivar" : "sst.fap_restaurar", ct);
    }

    private SstFapRevision NewRevision(Guid site, int year, Guid operation, int version, string change) => new()
    {
        CompanyId = access.CompanyId, BranchId = access.BranchId, EstablishmentId = site, Year = year, OperationId = operation,
        Version = checked(version + 1), Change = change, ActorId = access.User.Id, Author = access.User.Name, Created = DateTimeOffset.UtcNow
    };

    private static decimal ParseFactor(string? value)
    {
        var normalized = CompanyService.Text(value, "FAP", 12, false).Replace(',', '.');
        var point = normalized.IndexOf('.');
        if (point >= 0 && normalized.Length - point - 1 > 4
            || !decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var factor)
            || factor is < 0.5m or > 2.0m)
            throw new InvalidData("Informe um FAP entre 0,5000 e 2,0000, com até quatro casas decimais.");
        return factor;
    }

    private static void ValidateYear(int year)
    {
        if (year < FirstYear || year > MaximumYear) throw new InvalidData($"Informe uma vigência entre {FirstYear} e {MaximumYear}.");
    }

    private Task<SstFapRevision?> LatestAsync(Guid establishment, int year, CancellationToken ct) =>
        Revisions.Where(row => row.EstablishmentId == establishment && row.Year == year).OrderByDescending(row => row.Version).FirstOrDefaultAsync(ct);

    private IQueryable<SstFapRevision> Current(Guid? establishment)
    {
        var rows = Revisions;
        if (establishment.HasValue) rows = rows.Where(row => row.EstablishmentId == establishment);
        return rows.Where(row => !Revisions.Any(prior => prior.EstablishmentId == row.EstablishmentId
            && prior.Year == row.Year && prior.Version > row.Version));
    }

    private IQueryable<FapDirectoryItem> Directory(IQueryable<SstFapRevision> rows) =>
        from row in rows
        join site in Local(db.SstEstablishments) on row.EstablishmentId equals site.Id
        join unit in Local(db.ClientUnits) on site.ClientUnitId equals unit.Id
        join company in db.Clients on unit.ClientId equals company.Id
        select new FapDirectoryItem { Record = row, Site = site.Name, Employer = company.Name };

    private sealed class FapDirectoryItem
    {
        public required SstFapRevision Record { get; init; }
        public required string Site { get; init; }
        public required string Employer { get; init; }
    }

    private static readonly Expression<Func<FapDirectoryItem, SstFapEntry>> Entry = item => new(item.Record.EstablishmentId, item.Site, item.Employer,
        item.Record.Year, item.Record.Version, item.Record.Factor, item.Record.ConsultedOn, item.Record.Reference, item.Record.Blocked,
        item.Record.SuspendedEffect, item.Record.Archived, item.Record.Change, item.Record.Author, item.Record.Created);

    private async Task RequireActiveSiteAsync(Guid establishment, CancellationToken ct)
    {
        if (!await Local(db.SstEstablishments).AnyAsync(site => site.Id == establishment && site.Active
            && Local(db.ClientUnits).Any(unit => unit.Id == site.ClientUnitId && unit.Active), ct)) throw new MissingRecord();
    }

    private async Task LockAsync(Guid operation, Guid company, Guid branch, CancellationToken ct)
    {
        RequireRead();
        if (!MayManage) throw new AccessDenied();
        if (company != access.CompanyId || branch != access.BranchId)
            throw new ConcurrentEdit("Reabra o formulário na empresa e na filial em que ele foi iniciado.");
        if (operation == Guid.Empty) throw new InvalidData("Reabra o formulário antes de gravar.");
        if (!await DbScope.LockActiveBranchAsync(db, company, branch, ct)) throw new MissingRecord();
        var actor = await Local(db.Memberships.AsNoTracking()).SingleOrDefaultAsync(member => member.AccountId == access.User.Id && member.Active, ct);
        if (actor is null || actor.Role != Roles.Administrator || actor.ThirdPartyId.HasValue || !actor.Permissions.Contains(Permission.Operations)
            || !actor.Permissions.Contains(Permission.Reports) || !actor.Permissions.Contains(Permission.Finance))
            throw new AccessDenied();
    }

    private async Task LogAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : IBranchRecord =>
        SstEsocialProfiles.Scope(rows, access.CompanyId, access.BranchId);
}
