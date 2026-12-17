using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopIssuedInvoice(Guid Submission, Guid Draft, string DocumentCode, string SourceCode, string Client,
    string Key, string? Series, string? Number, string? Operation, DateTimeOffset? IssuedAt, DateTimeOffset RecordedAt,
    decimal? Total, string Status, bool Downloadable);

public sealed record WorkshopIssuedInvoicePage(string Type, IReadOnlyList<WorkshopIssuedInvoice> Items, int Total, int Page, int Pages);

public sealed partial class FiscalDocuments
{
    public const string WorkshopIssuedPath = "/fiscal/emitidas";
    public const string WorkshopNfePath = WorkshopIssuedPath + "/nfe";
    public const string WorkshopNfsePath = WorkshopIssuedPath + "/nfse";
    public const string WorkshopNfeTitle = "NF-e emitidas";
    public const string WorkshopNfseTitle = "NFS-e emitidas";

    public async Task<WorkshopIssuedInvoicePage> WorkshopIssuedAsync(string? type, string? query, DateOnly? from, DateOnly? through,
        int page, CancellationToken ct)
    {
        if (!IsWorkshop) throw new MissingRecord();
        Require();
        if (from is { Year: < 1000 } || through is { Year: < 1000 } || from > through || through == DateOnly.MaxValue)
            throw new InvalidData("Informe um período válido de registro da autorização.");
        var scope = type switch { null or "nfe" => "nfe", "nfse" => "nfse", _ => throw new MissingRecord() };
        var term = CompanyService.Text(query, "Busca", 100, false);
        var drafts = Drafts.AsNoTracking().Where(row => row.Environment == Sandbox);
        var emptyXml = Array.Empty<byte>();
        IQueryable<IssuedEntry> rows;
        if (scope == "nfe")
        {
            rows = from invoice in Local(db.NfeSubmissions).AsNoTracking()
                   join draft in drafts on invoice.DraftId equals draft.Id
                   where draft.Kind == Goods && invoice.Status == Nfe.Authorized && invoice.AuthorizedXml != null
                       && invoice.AuthorizedXml != emptyXml && invoice.AccessKey.Length == 44
                   select new IssuedEntry { Submission = invoice.Id, Draft = draft.Id, Document = draft.SequenceNumber,
                       Source = draft.SourceCode, Client = draft.Client, Key = invoice.AccessKey, Xml = invoice.AuthorizedXml!,
                       Total = draft.Total, Recorded = invoice.Updated, Status = invoice.Status };
        }
        else
        {
            rows = from invoice in Local(db.NfseSubmissions).AsNoTracking()
                   join draft in drafts on invoice.DraftId equals draft.Id
                   where draft.Kind == Services && invoice.Status == Nfse.Authorized && invoice.Invoice != null
                       && invoice.Invoice != emptyXml && invoice.AccessKey != null && invoice.AccessKey.Length == 50
                   select new IssuedEntry { Submission = invoice.Id, Draft = draft.Id, Document = draft.SequenceNumber,
                       Source = draft.SourceCode, Client = draft.Client, Key = invoice.AccessKey!, Xml = invoice.Invoice!,
                       Dps = invoice.DpsId, Recorded = invoice.Updated, Status = invoice.Status };
        }
        if (term.Length > 0)
        {
            var document = RecordCode.Parse(term, Prefix);
            var source = RecordCode.Parse(term, RecordCode.OrderPrefix);
            var order = source.HasValue ? RecordCode.Format(source.Value, RecordCode.OrderPrefix) : term;
            rows = rows.Where(row => row.Document == document || row.Client.Contains(term) || row.Key.Contains(term)
                || row.Source.Contains(order));
        }
        if (from is DateOnly first)
        {
            var start = ClimateAgenda.StartOfLocalDay(first);
            rows = rows.Where(row => row.Recorded >= start);
        }
        if (through is DateOnly last)
        {
            var end = ClimateAgenda.StartOfLocalDay(last.AddDays(1));
            rows = rows.Where(row => row.Recorded < end);
        }

        var total = await rows.CountAsync(ct);
        var pages = Math.Max(1, (total - 1) / PageSize + 1);
        page = Math.Clamp(page, 1, pages);
        var selected = await rows.OrderByDescending(row => row.Recorded).ThenByDescending(row => row.Document)
            .ThenBy(row => row.Submission).Skip((page - 1) * PageSize).Take(PageSize).ToArrayAsync(ct);
        var items = selected.Select(row => scope == "nfe" ? GoodsInvoice(row) : ServiceInvoice(row)).ToArray();
        audit.Log(Guid.Empty, Action(scope + "_emitidas_consultar"));
        await db.SaveChangesAsync(ct);
        return new(scope, items, total, page, pages);
    }

    private static WorkshopIssuedInvoice GoodsInvoice(IssuedEntry entry)
    {
        var metadata = NfeXml.ReadIssuedMetadata(entry.Xml, entry.Key);
        return new(entry.Submission, entry.Draft, RecordCode.Format(entry.Document, Prefix), entry.Source, entry.Client, entry.Key,
            metadata?.Series, metadata?.Number, metadata?.Operation, metadata?.IssuedAt, entry.Recorded, entry.Total, entry.Status, NfeXml.ValidKey(entry.Key));
    }

    private static WorkshopIssuedInvoice ServiceInvoice(IssuedEntry entry)
    {
        var metadata = NfseXml.ReadInvoiceMetadata(entry.Xml, entry.Dps!, entry.Key);
        return new(entry.Submission, entry.Draft, RecordCode.Format(entry.Document, Prefix), entry.Source, entry.Client, entry.Key,
            null, metadata?.Number, null, metadata?.IssuedAt, entry.Recorded, metadata?.NetTotal, entry.Status, NfseXml.ValidKey(entry.Key));
    }

    private sealed class IssuedEntry
    {
        public Guid Submission { get; init; }
        public Guid Draft { get; init; }
        public ushort Document { get; init; }
        public required string Source { get; init; }
        public required string Client { get; init; }
        public required string Key { get; init; }
        public required byte[] Xml { get; init; }
        public string? Dps { get; init; }
        public decimal? Total { get; init; }
        public DateTimeOffset Recorded { get; init; }
        public required string Status { get; init; }
    }
}
