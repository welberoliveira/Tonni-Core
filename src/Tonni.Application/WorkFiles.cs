using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record StageUpload(string Name, string Content);
public sealed record StageFile(string Name, byte[] Content);

public sealed partial class WorkService
{
    public const int StageUploadLimit = 3 * 1024 * 1024;

    private async Task<Dictionary<string, StageUpload>?> VerifyStageFilesAsync(Stage stage, Dictionary<string, string?> values,
        Dictionary<string, StageUpload>? uploads, CancellationToken ct)
    {
        var allowed = stage.Fields.Where(field => field.Kind == "file").ToDictionary(field => field.Key);
        foreach (var field in allowed.Keys)
            if (values.TryGetValue(field, out var value) && string.IsNullOrEmpty(value)) values.Remove(field);
        if (values.Keys.Any(allowed.ContainsKey) || uploads?.Keys.Any(key => !allowed.ContainsKey(key)) == true)
            throw new InvalidData("Envie arquivos somente nos campos previstos para esta etapa.");
        if (uploads is null || uploads.Count == 0) return null;
        var total = 0;
        var result = new Dictionary<string, StageUpload>();
        foreach (var (key, upload) in uploads)
        {
            if (upload is null || string.IsNullOrEmpty(upload.Content) || upload.Content.Length > ((StageUploadLimit + 2) / 3) * 4)
                throw new InvalidData("Envie arquivos válidos, até 3 MB no total por etapa.");
            var name = CompanyService.Text(upload.Name, "Nome do arquivo", 160);
            if (name.Any(character => char.IsControl(character) || character is '/' or '\\')) throw new InvalidData("Nome do arquivo inválido.");
            var content = new byte[(upload.Content.Length / 4) * 3 + 3];
            if (!Convert.TryFromBase64String(upload.Content, content, out var length) || length == 0 || total + length > StageUploadLimit)
                throw new InvalidData("Envie arquivos válidos, até 3 MB no total por etapa.");
            Array.Resize(ref content, length);
            var media = FileVerification.MediaType(name, content);
            if (media is null)
                throw new InvalidData("Use arquivos PDF, PNG, JPEG, WebP, TXT ou CSV compatíveis.");
            if (allowed[key].ImageOnly && !media.StartsWith("image/", StringComparison.Ordinal))
                throw new InvalidData($"{allowed[key].DisplayLabel}. Envie uma imagem PNG, JPEG ou WebP.");
            try
            {
                if (verifier is null || !await verifier.CleanAsync(content, ct)) throw new InvalidData("Não foi possível liberar o arquivo na verificação de segurança.");
            }
            catch (Exception error) when (!ct.IsCancellationRequested && error is IOException or System.Net.Sockets.SocketException or OperationCanceledException)
            {
                throw new InvalidData("A verificação de arquivos está indisponível. Repita o envio.");
            }
            total += length;
            result[key] = new(name, Convert.ToBase64String(content));
            values[key] = name;
        }
        return result;
    }

    private static string? HideStageFiles(string? evidence)
    {
        if (string.IsNullOrEmpty(evidence) ||
            (!evidence.Contains("\"files\":", StringComparison.Ordinal) &&
             !evidence.Contains($"\"{FieldSubmissionKey}\":", StringComparison.Ordinal))) return evidence;
        using var doc = JsonDocument.Parse(evidence);
        var root = doc.RootElement;
        return JsonSerializer.Serialize(root.EnumerateObject().Where(item => item.Name is not ("files" or FieldSubmissionKey))
            .ToDictionary(item => item.Name, item => item.Value), Json);
    }

    public async Task<StageFile> DownloadStageFileAsync(Guid id, Guid entry, string field, CancellationToken ct)
    {
        var order = await Visible().AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var layout = WorkflowStages.Layout(product, ReadRules(await SettingsAsync(order.WorkflowVersion, ct)));
        var evidence = await Events(id, layout: layout).AsNoTracking().Where(item => item.Id == entry).Select(item => item.Evidence).SingleOrDefaultAsync(ct);
        if (evidence is null)
        {
            var allowed = layout.Where(stage => CanViewStage(access.Unit, stage)).Select(stage => stage.Key).ToArray();
            evidence = await ApprovalRows(id).AsNoTracking().Where(item => item.Id == entry && item.Approved == null && allowed.Contains(item.Stage))
                .Select(item => item.Evidence).SingleOrDefaultAsync(ct);
        }
        if (string.IsNullOrWhiteSpace(evidence)) throw new MissingRecord();
        using var doc = JsonDocument.Parse(evidence);
        if (!doc.RootElement.TryGetProperty("files", out var files) || !files.TryGetProperty(field, out var element)) throw new MissingRecord();
        var file = element.Deserialize<StageUpload>(Json) ?? throw new MissingRecord();
        security.Log(id, "ordem.arquivo_exportar");
        await db.SaveChangesAsync(ct);
        return new(file.Name, Convert.FromBase64String(file.Content));
    }
}
