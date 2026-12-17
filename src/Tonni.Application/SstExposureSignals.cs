using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstExposureSignalFilter(Guid? Employer = null, Guid? Site = null, Guid? Group = null, string? Environment = null,
    bool IncludeConfirmed = false);
public sealed record SstExposureSignal(Guid ReportId, Guid EmployerId, Guid SiteId, Guid? GroupId, Guid WorkerId, string Code, string Title,
    string Employer, string Site, string Group, string Worker, int Published, DateTimeOffset PublishedAt, string Reason,
    Guid? EventId, string? EventCode, int? EventVersion, string? EventStatus, string Action);
public sealed record SstExposureSignalPage(IReadOnlyList<SstExposureSignal> Rows, bool HasNext);
public sealed record SstExposureSignalSelection(Guid ReportId, int Published, int? EventVersion, string? WorkerDocument = null);
public sealed record SstExposureSignalBatch(Guid Operation, string? Environment, SstExposureSignalSelection[]? Selection);
public sealed record SstExposureSignalPrepared(Guid ReportId, Guid EventId, bool Changed);

public sealed partial class SstEsocialEvents
{
    public const string ExposureSignalsPath = "/eventos-esocial/sinalizacoes";
    public const string ExposureSignalsTitle = "Sinalizações de S-2240";
    public const string NewExposureDraft = "novo";
    public const string UpdateExposureDraft = "atualizar";
    public const string ReadyExposureDraft = "preparado";
    public const string ReviewExposureEvent = "revisar";
    public const string NewExposurePeriod = "novo-periodo";
    public const int ExposureSignalPageSize = 25;

    private sealed class SignalCandidate
    {
        public required SstTechnicalReport Report { get; init; }
        public Guid Evidence { get; init; }
        public DateTimeOffset PublishedAt { get; init; }
        public required string PublishedSnapshot { get; init; }
        public required string Employer { get; init; }
        public required string Site { get; init; }
        public required string Group { get; init; }
        public required string Worker { get; init; }
    }

    private void RequireExposureSignals()
    {
        Require();
        access.Require(Permission.Reports);
    }

    private IQueryable<SignalCandidate> SignalCandidates(SstExposureSignalFilter filter)
    {
        var reports = SstEsocialSources.PublishedPpps(db, access)
            .Where(report => report.WorkerId != null && (!filter.Employer.HasValue || report.ClientUnitId == filter.Employer)
                && (!filter.Site.HasValue || report.EstablishmentId == filter.Site) && (!filter.Group.HasValue || report.GroupId == filter.Group));
        return from report in reports
               join revision in Local(db.SstTechnicalRevisions).AsNoTracking() on new { Id = report.Id, Number = report.Published }
                   equals new { Id = revision.ReportId, revision.Number }
               join site in Local(db.SstEstablishments).AsNoTracking() on report.EstablishmentId equals site.Id
               join unit in Local(db.ClientUnits).AsNoTracking() on report.ClientUnitId equals unit.Id
               join employer in db.Clients.AsNoTracking().Where(row => row.CompanyId == Company) on unit.ClientId equals employer.Id
               join worker in Local(db.Catalog).AsNoTracking() on report.WorkerId equals (Guid?)worker.Id
               join workingGroup in Local(db.SstGroups).AsNoTracking() on report.GroupId equals (Guid?)workingGroup.Id into groups
               from workingGroup in groups.DefaultIfEmpty()
               where unit.Active && site.Active
               select new SignalCandidate
               {
                   Report = report, Evidence = revision.Id, PublishedAt = revision.Created, PublishedSnapshot = revision.Snapshot,
                   Employer = employer.Name, Site = site.Name, Group = workingGroup == null ? "" : workingGroup.Name, Worker = worker.Name
               };
    }

    public async Task<SstExposureSignalPage> ExposureSignalsAsync(SstExposureSignalFilter filter, int page, CancellationToken ct)
    {
        RequireExposureSignals();
        var environment = SignalEnvironment(filter.Environment);
        var rows = SignalCandidates(filter);
        var pending = new List<SstExposureSignal>(ExposureSignalPageSize + 1);
        var skip = (Math.Clamp(page, 1, 3000) - 1) * ExposureSignalPageSize;
        ushort? cursor = null;
        const int scan = 100;
        while (pending.Count <= ExposureSignalPageSize)
        {
            var query = cursor is ushort last ? rows.Where(row => row.Report.SequenceNumber < last) : rows;
            var batch = await query.OrderByDescending(row => row.Report.SequenceNumber).Take(scan).ToArrayAsync(ct);
            if (batch.Length == 0) break;
            var states = await SignalStatesAsync(batch, environment, ct);
            foreach (var candidate in batch)
            {
                var state = states[candidate.Report.Id];
                if (!filter.IncludeConfirmed && state.Reason == SstExposureReviews.Confirmed) continue;
                if (skip > 0) { skip--; continue; }
                pending.Add(state);
                if (pending.Count > ExposureSignalPageSize) break;
            }
            if (batch.Length < scan) break;
            cursor = batch[^1].Report.SequenceNumber;
        }
        audit.Log(Branch, "sst.esocial_sinalizacoes_listar", detail: environment);
        await db.SaveChangesAsync(ct);
        return new(pending.Take(ExposureSignalPageSize).ToArray(), pending.Count > ExposureSignalPageSize);
    }

    private async Task<Dictionary<Guid, SstExposureSignal>> SignalStatesAsync(SignalCandidate[] candidates, string environment, CancellationToken ct)
    {
        var ids = candidates.Select(row => row.Report.Id).ToArray();
        var visibleReports = SstEsocialSources.PublishedPpps(db, access).Where(row => ids.Contains(row.Id));
        var reviews = (await SstExposureReviews.ReadReportsAsync(db, access, protection, visibleReports, environment, ct)).ToDictionary(row => row.ReportId);
        var visibleEvents = await CurrentVisibleRevisions(db, access).Where(row => row.Record.Kind == SstEsocialSources.Exposure
            && row.Record.Environment == environment && ids.Contains(row.Record.SourceId)).ToDictionaryAsync(row => row.Record.SourceId, ct);
        var revisions = visibleEvents.Values.Select(row => row.Revision.Id).ToArray();
        var signing = revisions.Length == 0 ? new HashSet<Guid>() : (await
            (from link in Local(db.SstEsocialEventJobs).AsNoTracking()
             join job in Local(db.Jobs).AsNoTracking() on link.Id equals job.Id
             where revisions.Contains(link.RevisionId) && job.Kind == SignatureJob && job.Done == null && job.Failed == null
             select link.RevisionId).ToArrayAsync(ct)).ToHashSet();
        var existing = (await Local(db.SstEsocialEvents).AsNoTracking().Where(row => row.Kind == SstEsocialSources.Exposure
            && row.Environment == environment && ids.Contains(row.SourceId)).Select(row => row.SourceId).ToArrayAsync(ct)).ToHashSet();
        return candidates.ToDictionary(row => row.Report.Id, row =>
        {
            var report = row.Report;
            var reason = reviews.GetValueOrDefault(report.Id)?.Status ?? SstExposureReviews.NoReceipt;
            var current = visibleEvents.GetValueOrDefault(report.Id);
            var action = reason is SstExposureReviews.Confirmed or SstExposureReviews.Unreadable
                || current is not null && signing.Contains(current.Revision.Id) ? ReviewExposureEvent
                : current is null ? (existing.Contains(report.Id) ? ReviewExposureEvent : NewExposureDraft)
                : SignalAction(row, current);
            return new SstExposureSignal(report.Id, report.ClientUnitId, report.EstablishmentId, report.GroupId, report.WorkerId!.Value,
                SstTechnicalReports.Code(report), report.Title, row.Employer, row.Site, row.Group, row.Worker, report.Published, row.PublishedAt,
                reason, current?.Record.Id, current is null ? null : RecordCode.Format(current.Record.SequenceNumber, Prefix),
                current?.Record.Version, current?.Status, action);
        });
    }

    private string SignalAction(SignalCandidate item, CurrentEventRevision current)
    {
        if (current.Status is not (Draft or Accepted)) return ReviewExposureEvent;
        try
        {
            var saved = Snapshot(current.Revision);
            if (current.Status == Draft && current.Revision.SendJobId is null)
            {
                if (current.Revision.PreviousReceipt.Length > 0 && PublishedExposureDay(item.PublishedSnapshot) != saved.EventDay)
                    return ReviewExposureEvent;
                return saved.Evidence == item.Evidence && saved.Version == item.Report.Published ? ReadyExposureDraft : UpdateExposureDraft;
            }
            if (current.Status == Accepted && PublishedExposureDay(item.PublishedSnapshot) > saved.EventDay)
                return NewExposurePeriod;
        }
        catch (Exception error) when (error is CryptographicException or JsonException or MissingRecord or InvalidData)
        {
            return ReviewExposureEvent;
        }
        return ReviewExposureEvent;
    }

    private static DateOnly? PublishedExposureDay(string snapshot) => JsonSerializer.Deserialize<SstTechnicalSnapshot>(snapshot)?.ExposureFrom;

    public async Task<IReadOnlyList<SstExposureSignalPrepared>> PrepareExposureSignalsAsync(SstExposureSignalBatch input, CancellationToken ct)
    {
        RequireExposureSignals();
        var environment = SignalEnvironment(input.Environment);
        if (input.Operation == Guid.Empty || input.Selection is not { Length: >= 1 and <= ExposureSignalPageSize } selected
            || selected.Any(row => row is null || row.ReportId == Guid.Empty || row.Published < 1)
            || selected.Select(row => row.ReportId).Distinct().Count() != selected.Length)
            throw new InvalidData("Selecione de 1 a 25 PPPs diferentes para preparar os rascunhos.");
        await using var owned = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockAsync(ct);
        var ids = selected.Select(row => row.ReportId).ToArray();
        var candidates = await SignalCandidates(new()).Where(row => ids.Contains(row.Report.Id)).ToArrayAsync(ct);
        if (candidates.Length != ids.Length) throw new MissingRecord();
        var states = await SignalStatesAsync(candidates, environment, ct);
        var results = new List<SstExposureSignalPrepared>(ids.Length);
        var changes = new List<(SstEsocialEvent Event, SstEsocialEventRevision Revision, EsocialEventPreview Preview, Guid Operation, bool New)>();
        var periods = new HashSet<(Guid Worker, Guid Employer, DateOnly Day)>();
        foreach (var choice in selected)
        {
            var row = states[choice.ReportId];
            if (row.Published != choice.Published) throw new ConcurrentEdit("A revisão publicada do PPP mudou. Confira a seleção novamente.");
            if (row is { Action: ReadyExposureDraft, EventId: Guid ready })
            {
                results.Add(new(row.ReportId, ready, false));
                continue;
            }
            if (row.Action is not (NewExposureDraft or UpdateExposureDraft))
                throw new ConcurrentEdit("A seleção inclui um PPP que precisa de análise individual no evento ou de um PPP para o novo período.");
            if (row.EventVersion != choice.EventVersion)
                throw new ConcurrentEdit("Um dos eventos mudou. Confira a seleção novamente.");
            var operation = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{input.Operation:D}:{row.ReportId:D}:{environment}")).AsSpan(0, 16));
            var draft = new EsocialEventInput(operation, SstEsocialSources.Exposure, row.EmployerId, row.ReportId, environment,
                row.EventId.HasValue ? null : choice.WorkerDocument, row.EventVersion ?? 0);
            var (record, revision, preview) = await PrepareAsync(row.EventId, draft, ct);
            if (!periods.Add((row.WorkerId, row.EmployerId, preview.Source.EventDay)))
                throw new InvalidData("Há PPPs selecionados para o mesmo trabalhador e início de condição.");
            await EnsureOtherExposureDayAsync(row, environment, preview.Source.EventDay, ct);
            changes.Add((record, revision, preview, operation, row.EventId is null));
            results.Add(new(row.ReportId, record.Id, true));
        }
        foreach (var item in changes) StoreDraft(item.Event, item.Revision, item.Preview, item.Operation, item.New);
        if (changes.Count > 0) audit.Log(Branch, "sst.esocial_sinalizacoes_preparar", detail: environment);
        await db.SaveChangesAsync(ct);
        if (owned is not null) await owned.CommitAsync(ct);
        return results;
    }

    private async Task EnsureOtherExposureDayAsync(SstExposureSignal signal, string environment, DateOnly day, CancellationToken ct)
    {
        var others = await (from record in Local(db.SstEsocialEvents).AsNoTracking()
                            join report in Local(db.SstTechnicalReports).AsNoTracking() on record.SourceId equals report.Id
                            join revision in Revisions.AsNoTracking() on new { Id = record.Id, Number = record.CurrentRevision }
                                equals new { Id = revision.EventId, revision.Number }
                            where record.Kind == SstEsocialSources.Exposure && record.Environment == environment
                                && record.EmployerId == signal.EmployerId && report.WorkerId == signal.WorkerId && report.Id != signal.ReportId
                            select revision).ToArrayAsync(ct);
        try
        {
            if (others.Any(revision => Snapshot(revision).EventDay == day))
                throw new ConcurrentEdit("Já existe outro S-2240 para o trabalhador e esta data de início no mesmo ambiente.");
        }
        catch (Exception error) when (error is CryptographicException or JsonException or MissingRecord)
        {
            throw new ConcurrentEdit("Confira os eventos anteriores do trabalhador antes de preparar o rascunho.");
        }
    }

    private static string SignalEnvironment(string? value)
    {
        var environment = value ?? IntegrationCatalog.Production;
        if (!SstEsocialProfiles.Environments.Contains(environment)) throw new InvalidData("Selecione o ambiente do S-2240.");
        return environment;
    }
}
