using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPpeSheetPreview(IReadOnlyList<SstPpeDelivery> Deliveries, IReadOnlyList<SstPpeHistoricalSheet> Historical,
    IReadOnlyList<SstPpeSigningProtocol> Protocols);
internal sealed record SstPpeOriginal(SstPpeHistoricalSheet Row, PdfEmbeddedFile File);
internal sealed record SstPpeProtocolFile(SstPpeSigningProtocol Protocol, PdfEmbeddedFile File);

public sealed class SstPpeSheets(SstPpe ppe, SstArchive archive, SstPpeSignatures signatures)
{
    private const int MaxFiles = 20;
    private const int MaxBytes = 20 * 1024 * 1024;

    public async Task<IReadOnlyList<SstChoice>> WorkersAsync(SstPpeInactivity inactivity, bool includeHistorical, CancellationToken ct,
        Guid? project = null, Guid? site = null)
    {
        var workers = await ppe.SheetWorkersAsync(inactivity, ct, project, site);
        if (!includeHistorical || project.HasValue || site.HasValue) return workers;
        var historical = await archive.HistoricalPpeWorkersAsync(inactivity, ct);
        return workers.Concat(historical).DistinctBy(row => row.Id).OrderBy(row => row.Label[(row.Label.IndexOf('·') + 1)..].Trim()).ToArray();
    }

    public async Task<SstPpeSheetPreview> PreviewAsync(SstPpeSheet filter, bool includeHistorical, CancellationToken ct, bool includeProtocols = false)
    {
        var selection = await ppe.ResolveSheetAsync(filter, ct);
        var deliveries = await ppe.SheetRowsAsync(filter, selection, false, ct);
        var isPpe = SstPpe.MaterialIsPpe(filter.Material);
        return new(deliveries, includeHistorical && isPpe is null && !selection.Project.HasValue
                ? await archive.HistoricalPpeSheetsAsync(filter, selection, false, ct) : [],
            includeProtocols ? await signatures.SheetProtocolsAsync(deliveries, isPpe, ct) : []);
    }

    public async Task<SstPreventionFile> PdfAsync(SstPpeSheet filter, bool includeHistorical, CancellationToken ct, bool includeProtocols = false)
    {
        var selection = await ppe.ResolveSheetAsync(filter, ct);
        var deliveries = await ppe.SheetRowsAsync(filter, selection, true, ct);
        var isPpe = SstPpe.MaterialIsPpe(filter.Material);
        var rows = includeHistorical && isPpe is null && !selection.Project.HasValue
            ? await archive.HistoricalPpeSheetsAsync(filter, selection, true, ct) : [];
        var protocols = includeProtocols ? await signatures.SheetProtocolsAsync(deliveries, isPpe, ct) : [];
        if (rows.Count + protocols.Length > MaxFiles) throw new InvalidData("Reduza o período ou o número de trabalhadores. Cada emissão inclui até 20 anexos.");
        var historical = new List<SstPpeOriginal>(rows.Count);
        var receipts = new List<SstPpeProtocolFile>(protocols.Length);
        var bytes = 0L;
        foreach (var row in rows)
        {
            var file = await archive.FileAsync(row.Id, row.Revision, false, ct);
            if (file.MediaType != "application/pdf") throw new ExternalUnavailable("Uma ficha retroativa precisa ser revisada no Arquivo Digital.");
            AddLength(file.Bytes.Length);
            historical.Add(new(row, new(row.FileName, file.Bytes)));
        }
        foreach (var protocol in protocols)
        {
            var file = await signatures.ReceiptAsync(protocol.Id, ct);
            AddLength(file.Content.Length);
            receipts.Add(new(protocol, new(protocol.FileName, file.Content)));
        }
        return SstPpe.SheetPdf(deliveries, historical.Count + receipts.Count == 0 ? "fichas-epi.pdf" : "fichas-epi-com-anexos.pdf", historical, receipts);

        void AddLength(int length)
        {
            bytes += length;
            if (bytes > MaxBytes) throw new InvalidData("Os anexos excedem 20 MB. Reduza o período ou o número de trabalhadores.");
        }
    }
}
