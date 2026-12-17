using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateImportApi
{
    internal static void MapClimateImportApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/importacao").RequireAuthorization();
        api.MapGet("/modelo", (ClimateAssets assets) =>
        {
            assets.Require(manage: true);
            return Results.File(ClimateAssetImports.Template(), "text/csv; charset=utf-8", "modelo-climatizacao.csv");
        });
        api.MapPost("/previa", async (ClimateAssetImports imports, ClimateAssets assets, HttpRequest request, CancellationToken ct) =>
        {
            assets.Require(manage: true);
            if (!request.HasFormContentType) throw new Tonni.Application.InvalidData("Envie os campos e o material como formulário.");
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count > 1) throw new Tonni.Application.InvalidData("Selecione um único arquivo.");
            var file = form.Files.FirstOrDefault();
            await using var stream = file?.OpenReadStream();
            var upload = file is not null && stream is not null ? new Upload(file.FileName, stream, file.Length) : null;
            var context = new ClimateImportContext(Id(form["cliente"]), Id(form["local"]), Id(form["ambiente"]));
            return Results.Ok(await imports.PreviewAsync(context, form["tipo"], form["origem"], form["texto"], upload,
                string.Equals(form["revisao"].ToString(), "true", StringComparison.OrdinalIgnoreCase), ct));
        });
        api.MapPost("/confirmar", async (ClimateAssetImports imports, ConfirmInput input, CancellationToken ct) =>
        {
            if (!input.Confirmed) throw new Tonni.Application.InvalidData("Confira e confirme a importação.");
            return Results.Ok(await imports.ConfirmAsync(input.Token, ct));
        });
        api.MapGet("/historico", async (ClimateAssetImports imports, int? p, CancellationToken ct) =>
        {
            var current = Math.Clamp(p ?? 1, 1, 10000);
            var result = await imports.ListAsync(current, ct);
            return Results.Ok(new { importacoes = result.Rows, pagina = current, proxima = result.HasNext });
        });
        api.MapGet("/historico/{id:guid}", (ClimateAssetImports imports, Guid id, CancellationToken ct) => imports.ReadAsync(id, ct));
    }
    private static Guid? Id(string? value) => string.IsNullOrWhiteSpace(value) ? null
        : Guid.TryParse(value, out var id) && id != Guid.Empty ? id : throw new Tonni.Application.InvalidData("Selecione os vínculos válidos da filial.");
    private sealed record ConfirmInput(string? Token, bool Confirmed);
}
