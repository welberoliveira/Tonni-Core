using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record EsocialPreparationLink(string Kind, Guid SourceId, Guid Employer, Guid? EventId, bool MayPrepare);
internal sealed record EsocialPreparationItem(EsocialPreparationOrigin Origin, EsocialPreparationLink Link, EsocialDeadline Deadline,
    string Status, DateTimeOffset? AcceptedAt, bool Ending = false);

public sealed partial class SstEsocialEvents
{
    private sealed class PreparationEvent
    {
        public Guid Id { get; init; }
        public Guid SourceId { get; init; }
        public Guid RevisionId { get; init; }
        public required string Kind { get; init; }
        public required string Status { get; init; }
        public required string Snapshot { get; init; }
        public required string Xml { get; init; }
        public DateTimeOffset Updated { get; init; }
        public bool Ending { get; init; }
        public bool HasReceipt { get; init; }
        public ushort Number { get; init; }
    }

    private EsocialSource? TryReadSource(Guid revisionId, string snapshot)
    {
        try
        {
            return Snapshot(new SstEsocialEventRevision
            {
                Id = revisionId, CompanyId = Company, BranchId = Branch, SourceSnapshot = snapshot
            });
        }
        catch (Exception error) when (error is CryptographicException or JsonException or MissingRecord)
        {
            return null;
        }
    }

    private EsocialDeadline? TryReadDeadline(string kind, Guid revisionId, string snapshot, string xml) =>
        TryReadSource(revisionId, snapshot) is { } origin
            ? SstEsocialDeadlines.Calculate(kind, origin, AccidentXml(kind, revisionId, xml))
            : null;

    private string? AccidentXml(string kind, SstEsocialEventRevision revision) => AccidentXml(kind, revision.Id, revision.Xml);

    private string? AccidentXml(string kind, Guid id, string value)
    {
        if (kind != SstEsocialSources.Accident || string.IsNullOrEmpty(value)) return null;
        try
        {
            return Unprotect(protection, new SstEsocialEventRevision { Id = id, CompanyId = Company, BranchId = Branch }, value);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    internal async Task<IReadOnlyList<EsocialPreparationItem>> PreparationItemsAsync(Guid[] sites, Guid? group, DateOnly? from, DateOnly? to,
        CancellationToken ct)
    {
        Require();
        var origins = await sources.PreparationOriginsAsync(sites, group, from, to, ct);
        if (origins.Count == 0) return [];
        var ids = origins.Select(row => row.Id).Distinct().ToArray();
        var events = await CurrentVisibleRevisions(db, access).Where(row => row.Record.Environment == IntegrationCatalog.Production
            && ids.Contains(row.Record.SourceId)).Select(row => new PreparationEvent
            {
                Id = row.Record.Id, SourceId = row.Record.SourceId, RevisionId = row.Revision.Id, Kind = row.Record.Kind, Status = row.Status,
                Snapshot = row.Revision.SourceSnapshot, Xml = row.Record.Kind == SstEsocialSources.Accident ? row.Revision.Xml : "",
                Updated = row.Revision.Updated, Ending = row.Record.AbsenceStartId.HasValue, HasReceipt = row.Revision.Receipt != "",
                Number = row.Record.SequenceNumber
            }).ToArrayAsync(ct);
        var byOrigin = events.OrderByDescending(row => row.Number).ToLookup(row => (row.Kind, row.SourceId));
        var items = new List<EsocialPreparationItem>(origins.Count);
        foreach (var origin in origins)
        {
            var related = byOrigin[(origin.Kind, origin.Id)];
            var current = related.FirstOrDefault(row => !row.Ending && MatchesOrigin(origin, row));
            var deadline = origin.Kind == SstEsocialSources.Accident && current is not null
                ? SstEsocialDeadlines.Accident(origin.Deadline.ReferenceDay!.Value, AccidentXml(origin.Kind, current.RevisionId, current.Xml))
                : origin.Deadline;
            Add(origin, current, deadline);
            var ending = related.FirstOrDefault(row => row.Ending && MatchesOrigin(origin, row));
            if (ending is not null && TryReadDeadline(ending.Kind, ending.RevisionId, ending.Snapshot, ending.Xml) is { } endingDeadline)
                Add(origin, ending, endingDeadline, true);
        }
        return items;

        void Add(EsocialPreparationOrigin origin, PreparationEvent? entry, EsocialDeadline deadline, bool ending = false)
        {
            if (deadline.Day is not DateOnly due || due < from || due > to) return;
            DateTimeOffset? acceptedAt = entry is { Status: Accepted, HasReceipt: true } ? entry.Updated : null;
            var status = acceptedAt is not null ? Accepted : entry?.Status ?? "A preparar";
            items.Add(new(origin, new(origin.Kind, origin.Id, origin.Employer, entry?.Id, origin.MayPrepare), deadline, status, acceptedAt, ending));
        }
    }

    private bool MatchesOrigin(EsocialPreparationOrigin origin, PreparationEvent entry)
    {
        if (origin.Kind != SstEsocialSources.Exposure) return true;
        return TryReadSource(entry.RevisionId, entry.Snapshot) is { } saved && saved.Evidence == origin.Evidence && saved.Version == origin.Version;
    }
}
