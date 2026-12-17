using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class PestInventory
{
    public async Task<Guid> AttachAsync(Guid id, int version, Guid operation, Upload upload, CancellationToken ct)
    {
        Require(true);
        if (operation == Guid.Empty) throw new InvalidData("Identifique a operação de envio.");
        if (upload.Length is < 1 or > WorkService.StageUploadLimit) throw new InvalidData("Anexe um arquivo de até 3 MB.");
        var name = CompanyService.Text(Path.GetFileName(upload.Name.Replace('\\', '/')), "Nome do arquivo", 120);
        var bytes = new byte[(int)upload.Length];
        try { await upload.Content.ReadExactlyAsync(bytes, ct); }
        catch (EndOfStreamException) { throw new InvalidData("O arquivo recebido está incompleto."); }
        var media = FileVerification.MediaType(name, bytes);
        if (media is null || media != "application/pdf" && !media.StartsWith("image/", StringComparison.Ordinal)
            || !await verifier.CleanAsync(bytes, ct)) throw new InvalidData("Anexe um PDF ou uma imagem válida.");

        await LockAsync(ct);
        var row = await LotAsync(id, ct);
        var found = await Files.AsNoTracking().Where(item => item.LotId == id && item.OperationId == operation)
            .Select(item => (Guid?)item.Id).SingleOrDefaultAsync(ct);
        if (found.HasValue) return found.Value;
        CheckVersion(row, version);
        var item = new PestLotFile { CompanyId = Company, BranchId = Branch, LotId = id, OperationId = operation,
            Name = name, MediaType = media, Created = DateTimeOffset.UtcNow };
        item.ObjectKey = $"{Company:N}/{Branch:N}/lote-manejo/{item.Id:N}";
        await storage.PutAsync(item.ObjectKey, bytes, media, ct);
        try
        {
            row.Version++;
            db.PestLotFiles.Add(item);
            audit.Log(id, "dedet.lote_anexar");
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            try { await storage.DeleteAsync(item.ObjectKey, CancellationToken.None); }
            catch (Amazon.Runtime.AmazonServiceException) { /* O objeto privado requer a referência registrada. */ }
            throw;
        }
        return item.Id;
    }

    public async Task<PestLotDownload> DownloadAsync(Guid id, Guid file, CancellationToken ct)
    {
        Require();
        var item = await Files.AsNoTracking().SingleOrDefaultAsync(row => row.LotId == id && row.Id == file, ct) ?? throw new MissingRecord();
        var bytes = await storage.GetAsync(item.ObjectKey, ct) ?? throw new MissingRecord();
        audit.Log(id, "dedet.lote_baixar");
        await db.SaveChangesAsync(ct);
        return new(item.Name, item.MediaType, bytes);
    }
}
