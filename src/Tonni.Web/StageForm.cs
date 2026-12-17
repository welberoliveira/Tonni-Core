using System.Text.Json;
using Tonni.Application;

namespace Tonni.Web;

internal static class StageForm
{
    public static Dictionary<string, string?> Values(IFormCollection form) => form.Where(item => item.Key.StartsWith("field_", StringComparison.Ordinal))
        .ToDictionary(item => item.Key[6..], item => (string?)item.Value.ToString());

    public const string OrderPhoto = "foto_atendimento";
    public const string PhotoLocation = "foto_localizacao";
    public const string CustomerSignature = "assinatura_cliente";
    public const string CustomerSigner = "responsavel_assinatura";
    public const string CustomerAcknowledgment = "ciencia_assinatura";

    public static async Task<(string? Photo, SecurityPhotoLocation? Location)> SecurityPhotoAsync(IFormCollection form, CancellationToken ct)
    {
        SecurityPhotoLocation? location = null;
        var input = form[PhotoLocation].ToString();
        if (input.Length > 0)
        {
            if (input.Length > 512) throw new InvalidData("Confira os dados de localização da foto.");
            try { location = JsonSerializer.Deserialize<SecurityPhotoLocation>(input, JsonSerializerOptions.Web); }
            catch (JsonException) { throw new InvalidData("Confira os dados de localização da foto."); }
        }
        return (await OrderPhotoAsync(form, ct), location);
    }

    public static FieldReportInput? ClimateSigner(IFormCollection form)
    {
        if (string.IsNullOrWhiteSpace(form[CustomerSignature])) return null;
        return new(FieldReportInput.Completed, null, Signer: new(form[CustomerSigner].ToString(), null,
            form[CustomerAcknowledgment] == "true"));
    }

    public static async Task<string?> OrderPhotoAsync(IFormCollection form, CancellationToken ct)
    {
        var uploads = form.Files.GetFiles(OrderPhoto).Where(file => file.Length != 0 || file.FileName.Length != 0).ToArray();
        if (uploads.Length == 0) return null;
        var file = uploads[0];
        if (uploads.Length != 1 || file.Length is < 1 or > 2_249_970 || file.ContentType is not ("image/jpeg" or "image/png"))
            throw new InvalidData("Selecione uma foto JPEG ou PNG de até 2,2 MB.");
        using var data = new MemoryStream((int)file.Length);
        await file.CopyToAsync(data, ct);
        return $"data:{file.ContentType};base64," + Convert.ToBase64String(data.ToArray());
    }

    public static async Task<Dictionary<string, StageUpload>?> FilesAsync(IFormFileCollection uploads, CancellationToken ct, int countLimit = 15,
        string? skipField = null)
    {
        var files = uploads.Where(file => file.Name != skipField).ToArray();
        if (files.Length == 0) return null;
        if (files.Length > countLimit || files.Sum(file => file.Length) > WorkService.StageUploadLimit)
            throw new InvalidData("Envie até 3 MB de arquivos por etapa.");
        var result = new Dictionary<string, StageUpload>();
        foreach (var file in files)
        {
            if (!file.Name.StartsWith("field_", StringComparison.Ordinal) || result.ContainsKey(file.Name[6..]))
                throw new InvalidData("Envie um arquivo por campo de arquivo.");
            if (file.Length == 0 && file.FileName.Length == 0) continue;
            using var data = new MemoryStream((int)file.Length);
            await file.CopyToAsync(data, ct);
            result.Add(file.Name[6..], new(file.FileName, Convert.ToBase64String(data.ToArray())));
        }
        return result;
    }
}
