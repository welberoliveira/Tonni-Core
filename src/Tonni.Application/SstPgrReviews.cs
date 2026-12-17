using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPgrReviewInput(Guid Operation, DateOnly? Day, string? Reason, string? Note);

public sealed record SstPgrReviewRow(Guid EventId, Guid ProgramId, Guid Site, Guid? Group, ushort ProgramNumber, string Responsible,
    string Source, Guid? SourceId, DateOnly Day, string Reason, string? Note, Guid? RevisionId = null, int? RevisionNumber = null,
    DateTimeOffset? CompletedAt = null, string? CancellationReason = null)
{
    public bool Pending => !RevisionId.HasValue && CancellationReason is null;
}

public sealed partial class SstPrevention
{
    public const string ManualReview = "manual";
    public const string AccidentReview = "acidentes";
    public const string ActionReview = "acoes";
    private const int ReviewLimit = 5000;
    private const string MeasureReviewReason = "Medida de prevenção implementada";
    private const string AccidentReviewReason = "Acidente ou doença relacionada ao trabalho";
    private static readonly TimeZoneInfo ReviewZone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public static IReadOnlyList<string> ReviewReasons { get; } =
    [
        MeasureReviewReason,
        "Mudança que afeta os riscos",
        "Medida de prevenção inadequada ou insuficiente",
        AccidentReviewReason,
        "Mudança de requisito legal",
        "Solicitação justificada de trabalhadores ou da CIPA"
    ];

    public bool MayReviewOccurrences => IsAdministrator && MayExport;

    public async Task<IReadOnlyList<SstPgrReviewRow>> ReviewOccurrencesAsync(Guid program, CancellationToken ct)
    {
        RequireOccurrences();
        if (!await Local(db.SstRiskPrograms).AnyAsync(row => row.Id == program, ct)) throw new MissingRecord();
        return await ReadReviewOccurrencesAsync(null, program, null, null, ct);
    }

    public async Task<Guid> RegisterReviewAsync(Guid program, SstPgrReviewInput input, CancellationToken ct)
    {
        RequireOccurrences();
        if (input.Operation == Guid.Empty || input.Day is not DateOnly day || day.Year < 1000 || day > SstTrainings.Today
            || input.Reason is not { } reason || !ReviewReasons.Contains(reason))
            throw new InvalidData("Informe a data da ocorrência, o motivo e um identificador de cadastro válidos.");
        var note = CompanyService.Text(input.Note, "Descrição da ocorrência", 500);
        await LockAsync(ct);
        if (!await Local(db.SstRiskPrograms).AnyAsync(row => row.Id == program && row.Active, ct)) throw new MissingRecord();
        var saved = await Local(db.SstPgrReviewOccurrences).SingleOrDefaultAsync(row => row.ProgramId == program && row.EventId == input.Operation, ct);
        if (saved is not null)
        {
            if (saved.Source != ManualReview || saved.Day != day || saved.Reason != reason || saved.Note != note)
                throw new ConcurrentEdit("O identificador já pertence a outra ocorrência.");
            return saved.EventId;
        }
        var occurrence = new SstPgrReviewOccurrence
        {
            CompanyId = Company, BranchId = Branch, ProgramId = program, EventId = input.Operation, Source = ManualReview,
            Day = day, Reason = reason, Note = note
        };
        db.SstPgrReviewOccurrences.Add(occurrence);
        await AuditAsync(occurrence.Id, "sst.pgr_ocorrencia_registrar", Programs, ct);
        return occurrence.EventId;
    }

    public async Task CancelReviewAsync(Guid program, Guid occurrence, string? reason, CancellationToken ct)
    {
        RequireOccurrences();
        var note = CompanyService.Text(reason, "Motivo do cancelamento", 500);
        await LockAsync(ct);
        var row = await Local(db.SstPgrReviewOccurrences).SingleOrDefaultAsync(item =>
            item.ProgramId == program && item.EventId == occurrence && item.Source == ManualReview, ct) ?? throw new MissingRecord();
        if (row.RevisionId.HasValue) throw new InvalidData("A ocorrência já faz parte de uma revisão emitida.");
        if (row.CancellationReason == note) return;
        if (row.CancellationReason is not null) throw new ConcurrentEdit("A ocorrência já foi cancelada.");
        row.CancellationReason = note;
        await AuditAsync(row.Id, "sst.pgr_ocorrencia_cancelar", Programs, ct);
    }

    internal async Task<IReadOnlyList<SstPgrReviewRow>> ReadReviewOccurrencesAsync(Guid[]? sites, Guid? programId, DateOnly? from,
        DateOnly? to, CancellationToken ct)
    {
        var programs = Local(db.SstRiskPrograms).AsNoTracking();
        if (programId.HasValue) programs = programs.Where(row => row.Id == programId);
        if (sites is not null) programs = programs.Where(row => sites.Contains(row.EstablishmentId));
        var revisions = Local(db.SstProgramRevisions).AsNoTracking();
        var saved = Local(db.SstPgrReviewOccurrences).AsNoTracking().Where(row =>
            (!from.HasValue || row.Day >= from) && (!to.HasValue || row.Day <= to));
        var stored = await (from item in saved
                            join program in programs on item.ProgramId equals program.Id
                            join revision in revisions on item.RevisionId equals (Guid?)revision.Id into issued
                            from revision in issued.DefaultIfEmpty()
                            where program.Active || item.RevisionId != null || item.CancellationReason != null
                            select new SstPgrReviewRow(item.EventId, program.Id, program.EstablishmentId, item.GroupId ?? program.GroupId, program.Number,
                                program.Responsible, item.Source, item.SourceId, item.Day, item.Reason, item.Note, item.RevisionId,
                                (int?)revision.Number, (DateTimeOffset?)revision.Created, item.CancellationReason))
            .Take(ReviewLimit + 1).ToListAsync(ct);
        if (stored.Count > ReviewLimit) throw TooManyReviews();

        var earliest = from revision in revisions
                       where !revisions.Any(other => other.ProgramId == revision.ProgramId && other.Number < revision.Number)
                       select revision;
        var published = await (from program in programs
                               join revision in earliest on program.Id equals revision.ProgramId
                               where program.Active
                               select new
                               {
                                   program.Id, program.EstablishmentId, program.GroupId, program.ExternalEnvironmentId, program.Number,
                                   program.Responsible, revision.RiskAssessmentOn, revision.Created
                               }).ToArrayAsync(ct);
        if (published.Length == 0) return stored.OrderByDescending(row => row.Day).ToArray();

        var scopes = published.ToLookup(row => row.EstablishmentId);
        var scopeSites = scopes.Select(scope => scope.Key).ToArray();
        var lower = published.Min(row => row.RiskAssessmentOn ?? ReviewDay(row.Created));
        if (from is DateOnly filterStart && filterStart > lower) lower = filterStart;
        if (to < lower) return stored.OrderByDescending(row => row.Day).ToArray();
        var start = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(lower.ToDateTime(TimeOnly.MinValue), ReviewZone));
        var end = to.HasValue && to < DateOnly.MaxValue
            ? new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), ReviewZone))
            : (DateTimeOffset?)null;
        var groups = Local(db.SstGroups).AsNoTracking();
        var accidents = from item in Local(db.SstAccidents).AsNoTracking()
                        where item.Active && scopeSites.Contains(item.EstablishmentId) && item.Occurred >= start
                            && (!end.HasValue || item.Occurred < end)
                        select new AutomaticReview(item.Id, item.Id, item.EstablishmentId, item.GroupId, item.Occurred, AccidentReview, AccidentReviewReason);
        var actions = from item in Local(db.SstPreventionActions).AsNoTracking()
                      join change in Local(db.Audit).AsNoTracking() on item.Id equals change.EntityId
                      where item.Active && scopeSites.Contains(item.EstablishmentId) && change.Action == ActionCompleted
                          && change.Created >= start && (!end.HasValue || change.Created < end)
                      select new AutomaticReview(change.Id, item.Id, item.EstablishmentId, item.GroupId, change.Created, ActionReview, MeasureReviewReason);

        var externalByGroup = published.Any(program => program.ExternalEnvironmentId.HasValue)
            ? await groups.Where(row => scopeSites.Contains(row.EstablishmentId) && row.ExternalEnvironmentId.HasValue)
                .ToDictionaryAsync(row => row.Id, row => row.ExternalEnvironmentId!.Value, ct)
            : new Dictionary<Guid, Guid>();
        var existing = stored.Select(row => (row.ProgramId, row.EventId)).ToHashSet();
        foreach (var query in new[] { accidents, actions })
        {
            await foreach (var entry in query.AsAsyncEnumerable().WithCancellation(ct))
            {
                var day = ReviewDay(entry.Occurred);
                foreach (var program in scopes[entry.Site])
                {
                    if (day < (program.RiskAssessmentOn ?? ReviewDay(program.Created))
                        || program.GroupId.HasValue && program.GroupId != entry.Group
                        || program.ExternalEnvironmentId.HasValue && (entry.Group is not Guid group
                            || externalByGroup.GetValueOrDefault(group) != program.ExternalEnvironmentId)
                        || existing.Contains((program.Id, entry.Id))) continue;
                    if (stored.Count >= ReviewLimit) throw TooManyReviews();
                    stored.Add(new(entry.Id, program.Id, entry.Site, entry.Group ?? program.GroupId, program.Number, program.Responsible,
                        entry.Source, entry.SourceId, day, entry.Reason, null));
                }
            }
        }
        return stored.OrderByDescending(row => row.Day).ThenBy(row => row.ProgramNumber).ThenBy(row => row.EventId).ToArray();
    }

    private async Task CloseReviewOccurrencesAsync(SstProgramRevision revision, IReadOnlyList<SstPgrReviewRow> reviews, CancellationToken ct)
    {
        if (reviews.Count == 0) return;
        var manualIds = reviews.Where(row => row.Source == ManualReview).Select(row => row.EventId).ToArray();
        var manual = manualIds.Length == 0 ? new Dictionary<Guid, SstPgrReviewOccurrence>()
            : await Local(db.SstPgrReviewOccurrences).Where(row => row.ProgramId == revision.ProgramId && manualIds.Contains(row.EventId))
                .ToDictionaryAsync(row => row.EventId, ct);
        foreach (var review in reviews)
        {
            if (review.Source == ManualReview) manual[review.EventId].RevisionId = revision.Id;
            else db.SstPgrReviewOccurrences.Add(new()
            {
                CompanyId = Company, BranchId = Branch, ProgramId = revision.ProgramId, EventId = review.EventId, Source = review.Source,
                SourceId = review.SourceId, GroupId = review.Group, Day = review.Day, Reason = review.Reason, RevisionId = revision.Id
            });
        }
    }

    private void RequireOccurrences()
    {
        Require(Programs);
        access.RequireAdmin();
        access.Require(Permission.Reports);
    }

    private static DateOnly ReviewDay(DateTimeOffset value) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(value, ReviewZone).DateTime);
    private static InvalidData TooManyReviews() => new("Selecione um estabelecimento ou período menor para consultar as ocorrências do PGR.");

    private sealed record AutomaticReview(Guid Id, Guid SourceId, Guid Site, Guid? Group, DateTimeOffset Occurred, string Source, string Reason);
}
