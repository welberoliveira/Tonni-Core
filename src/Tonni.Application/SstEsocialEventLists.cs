using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record EsocialEventOrigin(string Establishment, string Worker, DateOnly Day, string? Professional,
    string? ExamKind, string? Group, string? Hazards, bool? Active,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? ValidUntil = null);

public sealed partial class SstEsocialEvents
{
    public static IReadOnlyList<int> PageSizes { get; } = [5, 10, 25, 50, 100];
    public static int NormalizePageSize(int? size) => size is int value && PageSizes.Contains(value) ? value : Size;

    private sealed class EventCandidate
    {
        public Guid Id { get; init; }
        public ushort SequenceNumber { get; init; }
        public required string Kind { get; init; }
        public required string Environment { get; init; }
        public required string Reference { get; init; }
        public required string Employer { get; init; }
        public Guid EmployerId { get; init; }
        public string? EmployerGroup { get; init; }
        public required string Status { get; init; }
        public required string Protocol { get; init; }
        public int Revision { get; init; }
        public Guid RevisionId { get; init; }
        public Guid SourceId { get; init; }
        public Guid? OrderId { get; init; }
        public DateTimeOffset Created { get; init; }
        public DateOnly? AbsenceEndOn { get; init; }
        public required string Snapshot { get; init; }
        public string AccidentXml { get; init; } = "";
        public bool Active { get; init; }
    }

    public async Task<IReadOnlyList<EsocialEventRow>> ExportExposureAsync(EsocialEventFilter input, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Reports);
        const int limit = 10_000;
        input = input with { Kind = SstEsocialSources.Exposure };
        var rows = await ReadSpecializedAsync(FilterEvents(input, false), input, 0, limit + 1, ct);
        if (rows.Length > limit) throw new InvalidData("Refine os filtros para exportar até 10.000 eventos.");
        audit.Log(Branch, "sst.esocial_eventos_exportar");
        await db.SaveChangesAsync(ct);
        return rows;
    }

    private async Task<EsocialEventRow[]> ReadSpecializedAsync(IQueryable<EventCandidate> query, EsocialEventFilter input,
        int skip, int limit, CancellationToken ct)
    {
        if (input.From > input.Through) throw new InvalidData("A data inicial deve ser anterior ou igual à data final.");
        if (new[] { input.Establishment, input.Worker, input.Professional, input.Group }.Any(term => term?.Length > 150))
            throw new InvalidData("Use até 150 caracteres em cada filtro.");
        var exposure = input.Kind == SstEsocialSources.Exposure;
        if (!exposure && !string.IsNullOrWhiteSpace(input.ExamKind) && !SstExams.Kinds.Contains(input.ExamKind))
            throw new InvalidData("Selecione um tipo de exame válido.");

        const int batchSize = 100;
        var matches = new List<EsocialEventRow>(Math.Min(batchSize, limit));
        ushort? cursor = null;
        while (matches.Count < limit)
        {
            var batch = await (cursor is ushort last ? query.Where(row => row.SequenceNumber < last) : query)
                .OrderByDescending(row => row.SequenceNumber).Take(batchSize).ToArrayAsync(ct);
            if (batch.Length == 0) break;

            // Apply snapshot filters only after the query has checked visibility of every candidate.
            var scoped = batch.Select(row => (Row: row, Source: Snapshot(new SstEsocialEventRevision
            {
                Id = row.RevisionId, CompanyId = Company, BranchId = Branch, SourceSnapshot = row.Snapshot
            }))).Where(item => Matches(item.Source.Establishment, input.Establishment) && Matches(item.Source.Worker, input.Worker)
                && (input.From is null || item.Source.EventDay >= input.From) && (input.Through is null || item.Source.EventDay <= input.Through))
                .ToArray();
            var evidence = scoped.Select(item => item.Source.Evidence).Distinct().ToArray();
            var published = exposure && evidence.Length > 0
                ? await Local(db.SstTechnicalRevisions).AsNoTracking().Where(row => evidence.Contains(row.Id))
                    .Select(row => new { row.Id, row.ReportId, row.Number, row.Snapshot }).ToDictionaryAsync(row => row.Id, ct)
                : null;

            foreach (var (row, source) in scoped)
            {
                string? group = null;
                string? examKind = null;
                if (exposure)
                {
                    if (published is not null && published.TryGetValue(source.Evidence, out var revision)
                        && revision.ReportId == row.SourceId && revision.Number == source.Version)
                    {
                        var report = JsonSerializer.Deserialize<SstTechnicalSnapshot>(revision.Snapshot);
                        if (report is not null)
                            group = string.Join(" · ", new[] { report.Environment }.Concat(report.Risks.Select(risk => risk.Group))
                                .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.OrdinalIgnoreCase));
                    }
                    if (!Matches(group, input.Group)) continue;
                }
                else
                {
                    examKind = source.Context.Split(" · ", 2)[0];
                    if (!Matches(source.Professional, input.Professional)
                        || !string.IsNullOrWhiteSpace(input.ExamKind) && examKind != input.ExamKind) continue;
                }
                if (skip > 0)
                {
                    skip--;
                    continue;
                }
                matches.Add(new(row.Id, row.SequenceNumber, row.Kind, row.Environment, row.Reference, row.Employer,
                    row.Status, row.Protocol, row.Revision, new(source.Establishment, source.Worker, source.EventDay,
                        exposure ? null : source.Professional, examKind, group, exposure ? source.Context : null, exposure ? row.Active : null,
                        exposure ? null : source.ValidUntil), Deadline: SstEsocialDeadlines.Calculate(row.Kind, source)));
                if (matches.Count == limit) break;
            }
            if (batch.Length < batchSize) break;
            cursor = batch[^1].SequenceNumber;
        }
        return matches.ToArray();
    }

    private static bool Matches(string? value, string? filter) => string.IsNullOrWhiteSpace(filter)
        || value is not null && CultureInfo.GetCultureInfo("pt-BR").CompareInfo.IndexOf(value, filter.Trim(),
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
}
