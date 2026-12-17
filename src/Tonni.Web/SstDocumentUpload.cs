using System.Text.Json;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstDocumentUpload
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<Guid> SaveAsync<T>(HttpRequest request, string document, bool allowsCover,
        Func<T, Upload?, CancellationToken, Task<Guid>> save, CancellationToken ct) where T : class
    {
        var message = $"Confira os dados {document}.";
        if (request.HasJsonContentType())
        {
            T fields;
            try { fields = await request.ReadFromJsonAsync<T>(ct) ?? throw new JsonException(); }
            catch (JsonException) { throw new InvalidData(message); }
            return await save(fields, null, ct);
        }
        if (!allowsCover || !request.HasFormContentType)
            throw new InvalidData(allowsCover ? $"Envie os dados {document} em JSON ou em um formulário com a capa." : $"Envie os dados {document} em JSON.");
        var form = await request.ReadFormAsync(ct);
        var values = form["dados"];
        if (values.Count != 1 || values[0] is not { Length: > 0 and <= 65536 } json || form.Files.Count > 1)
            throw new InvalidData($"Confira os dados {document} e selecione uma única imagem para a capa.");
        T input;
        try { input = JsonSerializer.Deserialize<T>(json, Json) ?? throw new JsonException(); }
        catch (JsonException) { throw new InvalidData(message); }
        var file = form.Files.GetFile("capa");
        if (file is null && form.Files.Count > 0) throw new InvalidData("Envie a imagem no campo capa.");
        await using var stream = file?.OpenReadStream();
        return await save(input, file is not null && stream is not null ? new Upload(file.FileName, stream, file.Length) : null, ct);
    }
}
