using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class PestDocuments
{
    public async Task<PestDocumentBinary> PreviewAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Documents.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.RegisteredAt.HasValue || row.Mode == Received) return await DownloadAsync(id, null, ct);
        Require(true);
        if (row.Archived) throw new InvalidData("Restaure o rascunho para gerar a prévia.");
        var bytes = await RenderAsync(row, true, DateTimeOffset.UtcNow, ct);
        audit.Log(id, "dedet.documento_prever");
        await db.SaveChangesAsync(ct);
        return bytes;
    }

    public async Task<Guid> RegisterAsync(Guid id, int version, CancellationToken ct)
    {
        Require(true);
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        var order = await work.GetAsync(row.OrderId, false, ct);
        if (row.RegisteredAt.HasValue) return row.Id;
        RequireDraft(row, version);
        if (order.Order.Archived) throw new InvalidData("Restaure a ordem antes de registrar o documento.");
        if (row.Kind == Contract && !ContractReady(order)) throw new InvalidData("Registre a etapa de contrato na ordem.");
        var now = DateTimeOffset.UtcNow;
        PestDocumentBinary? generated = null;
        if (row.Mode == Generated) generated = await RenderAsync(row, false, now, ct);
        else if (!await Files.AnyAsync(item => item.DocumentId == id, ct)) throw new InvalidData("Anexe o arquivo recebido antes de registrá-lo.");
        row.RegisteredAt = now;
        row.RegisteredBy = access.User.Name;
        row.Version++;
        await PersistAsync(row, generated, Guid.NewGuid(), "dedet.documento_registrar", ct);
        return row.Id;
    }

    public async Task<PestDocumentBinary> DownloadAsync(Guid id, Guid? file, CancellationToken ct)
    {
        Require();
        if (!await Documents.AnyAsync(row => row.Id == id, ct)) throw new MissingRecord();
        var record = await Files.AsNoTracking().Where(row => row.DocumentId == id && (!file.HasValue || file == row.Id))
            .OrderByDescending(row => row.Revision).FirstOrDefaultAsync(ct) ?? throw new MissingRecord();
        var bytes = await storage.GetAsync(record.ObjectKey, ct) ?? throw new MissingRecord();
        audit.Log(record.Id, "dedet.documento_baixar");
        await db.SaveChangesAsync(ct);
        return new(record.Name, record.Media, bytes);
    }

    private async Task<PestDocumentBinary> RenderAsync(PestDocument row, bool preview, DateTimeOffset when, CancellationToken ct)
    {
        var order = await work.GetAsync(row.OrderId, false, ct);
        if (order.Order.Archived) throw new InvalidData("Restaure a ordem para gerar o documento.");
        var source = await FindInspectionAsync(order, row.InspectionId ?? Guid.Empty, ct);
        if (source.Version != row.InspectionVersion)
            throw new ConcurrentEdit("A inspeção foi atualizada. Abra a edição do rascunho e salve a revisão antes de emitir.");
        var date = when.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy HH:mm");
        var code = RecordCode.Format(row.Number, Prefix);
        var title = row.Title;
        var lines = new List<string> { $"{product.Name} · {access.Unit.Company} · {access.Unit.Branch}", $"{row.Kind} · {code}",
            $"Ordem: {order.Order.Number} · {order.Order.Title}", $"Cliente: {row.Client}", $"Responsável: {row.Responsible}",
            preview ? "Prévia para conferência" : $"Registrado em {date} por {access.User.Name}", "" };
        lines.AddRange(await PestIssuer.DocumentLinesAsync(db, row.CompanyId, row.BranchId, ct));
        if (row.RevisionId is Guid selected)
        {
            var revision = await templates.PublishedAsync(selected, ct) ?? throw new MissingRecord();
            var model = DocumentTemplates.Render(new(revision.Name, revision.Heading, revision.Body), new Dictionary<string, string>
            {
                ["segmento"] = product.Name, ["empresa"] = access.Unit.Company, ["filial"] = access.Unit.Branch, ["cliente"] = row.Client,
                ["ordem"] = order.Order.Title, ["protocolo"] = order.Order.Number, ["conclusao"] = source.InspectedOn.ToString("dd/MM/yyyy"),
                ["etapa"] = row.Kind, ["emissao"] = date
            });
            title = model.Heading;
            lines.Add(row.RevisionLabel);
            lines.Add(model.Body);
            lines.Add("");
        }
        else if (row.RevisionLabel.Length > 0) lines.Add($"Referência: {row.RevisionLabel}");
        lines.AddRange([$"Inspeção: {PestMonitoring.InspectionCode(source.Number)} · revisão {source.Version} · {source.InspectedOn:dd/MM/yyyy}",
            $"Local: {source.Site}", $"Área: {source.Area}", $"Ponto: {source.Point}", $"Praga observada: {source.Pest}",
            $"Nível de evidência: {source.Evidence}", "Providência registrada", source.Action]);
        if (source.ReviewedAt.HasValue) lines.AddRange([$"Revisão por {source.Reviewer}", source.Review]);
        if (row.Notes.Length > 0) lines.AddRange(["Observações", row.Notes]);
        if (row.Kind == Statement) lines.AddRange(["", "Responsável pela vistoria ____________________________"]);
        return new($"{code}.pdf", "application/pdf", PdfReport.Create(title, lines));
    }

    private async Task<PestDocumentBinary> VerifyFileAsync(Upload upload, CancellationToken ct)
    {
        if (upload.Length is < 1 or > WorkService.StageUploadLimit) throw new InvalidData("Anexe um PDF ou uma imagem de até 3 MB.");
        var name = CompanyService.Text(Path.GetFileName(upload.Name.Replace('\\', '/')), "Nome do arquivo", 120);
        var bytes = new byte[(int)upload.Length];
        try { await upload.Content.ReadExactlyAsync(bytes, ct); }
        catch (EndOfStreamException) { throw new InvalidData("O arquivo recebido está incompleto."); }
        var media = FileVerification.MediaType(name, bytes);
        if (media is null || media != "application/pdf" && !media.StartsWith("image/", StringComparison.Ordinal)
            || !await verifier.CleanAsync(bytes, ct)) throw new InvalidData("Anexe um PDF ou uma imagem válida em PNG, JPEG ou WebP.");
        return new(name, media, bytes);
    }

    private async Task<Guid?> PersistAsync(PestDocument row, PestDocumentBinary? data, Guid operation, string action, CancellationToken ct)
    {
        audit.Log(row.Id, action);
        if (data is null)
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        var revision = (await Files.Where(item => item.DocumentId == row.Id).MaxAsync(item => (int?)item.Revision, ct) ?? 0) + 1;
        var file = new PestDocumentFile { CompanyId = row.CompanyId, BranchId = row.BranchId, DocumentId = row.Id, OperationId = operation,
            ActorId = access.User.Id, Actor = access.User.Name, Name = data.Name, Media = data.Media, Revision = revision, Created = DateTimeOffset.UtcNow };
        file.ObjectKey = $"{row.CompanyId:N}/{row.BranchId:N}/documentos-manejo/{file.Id:N}";
        await storage.PutAsync(file.ObjectKey, data.Bytes, data.Media, ct);
        try
        {
            db.PestDocumentFiles.Add(file);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            try { await storage.DeleteAsync(file.ObjectKey, CancellationToken.None); }
            catch (Amazon.Runtime.AmazonServiceException) { /* O arquivo permanece privado sem vínculo no banco. */ }
            throw;
        }
        return file.Id;
    }
}
