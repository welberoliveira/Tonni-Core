using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateFiscalInvoice(Guid Submission, Guid Draft, ushort DraftNumber, string Kind, string Environment,
    string Client, string? Number, string? AccessKey, DateTimeOffset? IssuedAt, decimal? NetTotal, string Status)
{
    public string DocumentCode => RecordCode.Format(DraftNumber, FiscalDocuments.Prefix);
}

public sealed record ClimateFiscalInvoicePage(IReadOnlyList<ClimateFiscalInvoice> Items, int Total, int Page, int Pages);

public sealed partial class FiscalDocuments
{
    public const string ClimateInvoicesPath = "/fiscal/notas";
    public const string ClimateInvoicesTitle = "Notas fiscais";

    public async Task<ClimateFiscalInvoicePage> ClimateInvoicesAsync(string? query, DateOnly? from, DateOnly? through,
        int page, CancellationToken ct)
    {
        if (!IsClimate) throw new MissingRecord();
        Require();
        if (from > through || through == DateOnly.MaxValue)
            throw new InvalidData("Informe um período válido de emissão.");
        var term = CompanyService.Text(query, "Busca", 100, false);
        var rows = from note in Local(db.NfseSubmissions).AsNoTracking()
                   join draft in Drafts.AsNoTracking() on note.DraftId equals draft.Id
                   where note.Status == Nfse.Authorized && note.AccessKey != null && note.Invoice != null
                       && draft.Kind == Services && draft.Environment == Sandbox
                   select new { Note = note, Draft = draft };

        if (term.Length > 0)
        {
            var document = RecordCode.Parse(term, Prefix);
            rows = rows.Where(row => row.Draft.SequenceNumber == document || row.Draft.Client.Contains(term)
                || row.Note.InvoiceNumber != null && row.Note.InvoiceNumber.Contains(term)
                || row.Note.AccessKey != null && row.Note.AccessKey.Contains(term));
        }
        if (from is DateOnly first)
        {
            var start = ClimateAgenda.StartOfLocalDay(first);
            rows = rows.Where(row => row.Note.InvoiceIssuedAt >= start);
        }
        if (through is DateOnly last)
        {
            var end = ClimateAgenda.StartOfLocalDay(last.AddDays(1));
            rows = rows.Where(row => row.Note.InvoiceIssuedAt < end);
        }
        var total = await rows.CountAsync(ct);
        var pages = Math.Max(1, (total - 1) / PageSize + 1);
        page = Math.Clamp(page, 1, pages);
        var items = await rows.OrderByDescending(row => row.Note.InvoiceIssuedAt).ThenByDescending(row => row.Draft.SequenceNumber)
            .ThenBy(row => row.Note.Id).Skip((page - 1) * PageSize).Take(PageSize)
            .Select(row => new ClimateFiscalInvoice(row.Note.Id, row.Draft.Id, row.Draft.SequenceNumber, row.Draft.Kind,
                row.Draft.Environment, row.Draft.Client, row.Note.InvoiceNumber, row.Note.AccessKey, row.Note.InvoiceIssuedAt,
                row.Note.InvoiceNetTotal, row.Note.Status)).ToArrayAsync(ct);
        audit.Log(Guid.Empty, Action("notas_consultar"));
        await db.SaveChangesAsync(ct);
        return new(items, total, page, pages);
    }
}
