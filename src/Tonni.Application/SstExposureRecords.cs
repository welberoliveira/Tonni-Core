using System.Data;
using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstExposureInput(Guid Operation, Guid Company, Guid Branch, Guid? Establishment = null,
    DateOnly? From = null, DateOnly? Through = null, string? Hours = null, string? Reference = null,
    int? LostDays = null, int? DebitedDays = null, int Version = 0, bool Archived = false);

public sealed record SstExposureEntry(Guid Id, Guid Establishment, string Site, DateOnly From, DateOnly Through, decimal Hours,
    string Reference, bool Archived, int Version, Guid Actor, DateTimeOffset Created,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? LostDays,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DebitedDays);

public sealed record SstExposureDetail(SstExposureEntry Current, IReadOnlyList<SstExposureEntry> History);
public sealed record SstAccidentSeverity(int MissingSitePeriods, long? LostDays, long? DebitedDays, decimal? Rate);
public sealed record SstExposureSitePeriod(Guid Establishment, string Site, bool Complete, IReadOnlyList<SstExposureEntry> Records);
public sealed record SstAccidentRates(int OccupationalCases, int CommutingCases, int UnclassifiedCases,
    int Establishments, int CoveredEstablishments, decimal? Hours, decimal? Frequency, int CasesWithoutHours,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SstAccidentSeverity? Severity,
    SstExposureSitePeriod? Selected);

public sealed class SstExposureRecords(TonniDb db, Access access, AccessService audit, SstAgenda agenda)
{
    public const string Path = "/horas-exposicao";
    public const string Title = "Horas de exposição ao risco";

    public bool MayManage => access.Unit.Administrator;
    public bool MaySeeSeverity => access.Unit.Can(Permission.Clinical);
    public Guid Company => access.CompanyId;
    public Guid Branch => access.BranchId;
    private IQueryable<SstExposureRevision> Revisions => Local(db.SstExposureRevisions.AsNoTracking());
    private IQueryable<SstExposureRevision> Current => Revisions.Where(row =>
        !Revisions.Any(next => next.RecordId == row.RecordId && next.Version > row.Version));

    public void Require(bool manage = false)
    {
        if (db.ProductSlug != "sst") throw new MissingRecord();
        access.Require(Permission.Operations);
        access.Require(Permission.Reports);
        if (manage && !MayManage) throw new AccessDenied();
    }

    public async Task<IReadOnlyList<SstEmployerSiteOption>> SitesAsync(CancellationToken ct)
    {
        Require(manage: true);
        return (await agenda.SitesAsync(true, ct)).Select(site =>
            new SstEmployerSiteOption(site.Id, site.EmployerId, site.Employer, site.EmployerGroup, site.Establishment)).ToArray();
    }

    public async Task<SstExposureDetail> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var rows = await (from row in Revisions.Where(row => row.RecordId == id)
                          join site in Local(db.SstEstablishments) on row.EstablishmentId equals site.Id
                          orderby row.Version descending
                          select new { Record = row, Site = site.Name }).ToArrayAsync(ct);
        if (rows.Length == 0) throw new MissingRecord();
        var history = rows.Select(row => Entry(row.Record, row.Site, MaySeeSeverity)).ToArray();
        audit.Log(id, "sst.horas_exposicao_consultar");
        await db.SaveChangesAsync(ct);
        return new(history[0], history);
    }

    public async Task<(Guid Id, int Version)> SaveAsync(Guid? id, SstExposureInput input, CancellationToken ct)
    {
        Require(manage: true);
        if (input.Company != Company || input.Branch != Branch)
            throw new ConcurrentEdit("Reabra o formulário na empresa e na filial em que ele foi iniciado.");
        if (input.Operation == Guid.Empty) throw new InvalidData("Reabra o formulário antes de gravar.");
        if (input.Establishment is not Guid site || site == Guid.Empty)
            throw new InvalidData("Selecione o estabelecimento.");
        if (input.From is not { Year: >= 1000 } from || input.Through is not { } through
            || through > SstEsocialProfiles.Today || through < from || through.DayNumber - from.DayNumber >= 731)
            throw new InvalidData("Informe um período de até 731 dias, encerrado até hoje.");
        var hours = ParseHours(input.Hours);
        var reference = CompanyService.Text(input.Reference, "Referência da apuração", 200);
        if ((input.LostDays.HasValue || input.DebitedDays.HasValue) && !MaySeeSeverity) throw new AccessDenied();
        if (input.LostDays.HasValue != input.DebitedDays.HasValue || input.LostDays is < 0 || input.DebitedDays is < 0)
            throw new InvalidData("Informe os dois totais de dias com números inteiros a partir de zero ou deixe ambos em branco.");
        if (!id.HasValue && input.Archived) throw new InvalidData("Cadastre a apuração antes de arquivá-la.");

        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct)
            : null;
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
        var actor = await Local(db.Memberships.AsNoTracking()).SingleOrDefaultAsync(row => row.AccountId == access.User.Id && row.Active, ct);
        if (actor is null || actor.Role != Roles.Administrator || actor.ThirdPartyId.HasValue
            || !actor.Permissions.Contains(Permission.Operations) || !actor.Permissions.Contains(Permission.Reports))
            throw new AccessDenied();

        if (MaySeeSeverity && (!actor.Permissions.Contains(Permission.Clinical)
            || (await SstClinicalAccess.RestrictedBranchesAsync(db, access.User.Id, ct)).Contains(Branch)))
            throw new AccessDenied();

        if (await Revisions.SingleOrDefaultAsync(row => row.OperationId == input.Operation, ct) is { } saved)
        {
            if (saved.Version - 1 != input.Version || (id.HasValue ? saved.RecordId != id : saved.Version != 1)
                || saved.EstablishmentId != site || saved.From != from || saved.Through != through || saved.Hours != hours
                || saved.Reference != reference || saved.Archived != input.Archived
                || MaySeeSeverity && (saved.LostDays != input.LostDays || saved.DebitedDays != input.DebitedDays))
                throw new ConcurrentEdit("Esse envio já foi usado com outros dados.");
            return (saved.RecordId, saved.Version);
        }

        var current = id.HasValue
            ? await Current.SingleOrDefaultAsync(row => row.RecordId == id, ct) ?? throw new MissingRecord()
            : null;
        if (current is not null && (current.EstablishmentId != site || current.From != from || current.Through != through))
            throw new InvalidData("O estabelecimento e o período são definidos no cadastro. Arquive a apuração para substituir o período.");
        if (input.Version != (current?.Version ?? 0)) throw new ConcurrentEdit();
        // An existing record can be corrected for a historical (inactive) establishment.
        if (current is null && !await Local(db.SstEstablishments).AnyAsync(row => row.Id == site && row.Active
            && Local(db.ClientUnits).Any(unit => unit.Id == row.ClientUnitId && unit.Active), ct)) throw new MissingRecord();
        if (!input.Archived && await Current.AnyAsync(row => !row.Archived && row.EstablishmentId == site
            && row.RecordId != id && row.From <= through && row.Through >= from, ct))
            throw new ConcurrentEdit("Já existe uma apuração ativa que se sobrepõe a esse período.");

        var revision = new SstExposureRevision
        {
            CompanyId = Company, BranchId = Branch, RecordId = id ?? Guid.NewGuid(), EstablishmentId = site,
            OperationId = input.Operation, ActorId = access.User.Id, From = from, Through = through,
            Hours = hours, Reference = reference, Archived = input.Archived, Version = checked(input.Version + 1),
            LostDays = MaySeeSeverity ? input.LostDays : current?.LostDays,
            DebitedDays = MaySeeSeverity ? input.DebitedDays : current?.DebitedDays, Created = DateTimeOffset.UtcNow
        };
        db.SstExposureRevisions.Add(revision);
        audit.Log(revision.RecordId, current is null ? "sst.horas_exposicao_registrar" : "sst.horas_exposicao_revisar");
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
        return (revision.RecordId, revision.Version);
    }

    internal async Task<SstAccidentRates> CalculateAsync(IQueryable<SstEstablishment> sites, IQueryable<Guid> activeSites,
        Guid? selectedSite, DateOnly from, DateOnly through, CancellationToken ct)
    {
        Require();
        var siteIds = sites.Select(site => site.Id);
        var start = SstAccidents.StartOfDay(from);
        var end = SstAccidents.StartOfDay(through.AddDays(1));
        var occurrences = Local(db.SstAccidents.AsNoTracking()).Where(row => row.Active && row.Occurred >= start
            && row.Occurred < end && siteIds.Contains(row.EstablishmentId));
        var cases = await occurrences.GroupBy(row => new { row.EstablishmentId, row.AccidentType })
            .Select(group => new { group.Key.EstablishmentId, group.Key.AccidentType, Count = group.Count() }).ToArrayAsync(ct);
        var relevant = await Current.Where(row => siteIds.Contains(row.EstablishmentId) && row.From <= through && row.Through >= from
            && (!row.Archived || row.EstablishmentId == selectedSite)).OrderBy(row => row.From)
            .ThenBy(row => row.Archived).ThenBy(row => row.Created).ToArrayAsync(ct);
        var requiredSites = (await activeSites.ToArrayAsync(ct)).Concat(cases.Select(row => row.EstablishmentId))
            .Concat(relevant.Where(row => !row.Archived).Select(row => row.EstablishmentId)).ToHashSet();
        var activeRecords = relevant.Where(row => !row.Archived).ToLookup(row => row.EstablishmentId);
        var covered = requiredSites.Where(site => Covers(activeRecords[site], from, through)).ToHashSet();
        var complete = requiredSites.Count > 0 && requiredSites.Count == covered.Count;
        var activeTotals = relevant.Where(row => !row.Archived).ToArray();
        var hours = complete ? activeTotals.Sum(row => row.Hours) : (decimal?)null;
        var occupational = cases.Where(row => row.AccidentType is "Típico" or "Doença ocupacional").Sum(row => row.Count);
        var commuting = cases.Where(row => row.AccidentType == "Trajeto").Sum(row => row.Count);
        var unclassified = cases.Sum(row => row.Count) - occupational - commuting;
        var casesWithoutHours = cases.Where(row => row.AccidentType is "Típico" or "Doença ocupacional")
            .Where(row => covered.Contains(row.EstablishmentId) && activeRecords[row.EstablishmentId].Sum(period => period.Hours) == 0)
            .Sum(row => row.Count);
        var canCompute = hours > 0 && unclassified == 0 && casesWithoutHours == 0;
        SstAccidentSeverity? severity = null;
        if (MaySeeSeverity)
        {
            var missing = activeTotals.Count(row => !row.LostDays.HasValue || !row.DebitedDays.HasValue);
            var lost = complete && missing == 0 ? activeTotals.Sum(row => (long)row.LostDays!.Value) : (long?)null;
            var debited = complete && missing == 0 ? activeTotals.Sum(row => (long)row.DebitedDays!.Value) : (long?)null;
            severity = new(missing, lost, debited,
                canCompute && lost.HasValue && debited.HasValue ? Rate(lost.Value + debited.Value, hours!.Value, 0) : null);
        }
        SstExposureSitePeriod? selected = null;
        if (selectedSite is Guid id && await sites.Where(row => row.Id == id).Select(row => row.Name).SingleOrDefaultAsync(ct) is { } name)
            selected = new(id, name, covered.Contains(id), relevant.Select(row => Entry(row, name, MaySeeSeverity)).ToArray());
        return new(occupational, commuting, unclassified, requiredSites.Count, covered.Count, hours,
            canCompute ? Rate(occupational, hours!.Value, 2) : null, casesWithoutHours, severity, selected);
    }

    private static bool Covers(IEnumerable<SstExposureRevision> rows, DateOnly from, DateOnly through)
    {
        var next = from;
        foreach (var row in rows)
        {
            if (row.From != next || row.Through > through) return false;
            next = row.Through.AddDays(1);
        }
        return next == through.AddDays(1);
    }

    private static decimal Rate(long numerator, decimal hours, int places) =>
        Math.Round(numerator * 1_000_000m / hours, places, MidpointRounding.AwayFromZero);

    private static decimal ParseHours(string? input)
    {
        var text = CompanyService.Text(input, Title, 16).Replace(',', '.');
        var point = text.IndexOf('.');
        if (point >= 0 && text.Length - point - 1 > 2
            || !decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var hours)
            || hours > 9_999_999_999.99m)
            throw new InvalidData("Informe as horas com até duas casas decimais, sem separador de milhar.");
        return hours;
    }

    private static SstExposureEntry Entry(SstExposureRevision row, string site, bool clinical) =>
        new(row.RecordId, row.EstablishmentId, site, row.From, row.Through, row.Hours, row.Reference,
            row.Archived, row.Version, row.ActorId, row.Created, clinical ? row.LostDays : null, clinical ? row.DebitedDays : null);

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : IBranchRecord =>
        SstEsocialProfiles.Scope(rows, Company, Branch);
}
