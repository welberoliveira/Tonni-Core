using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateAssetsApi
{
    private sealed record ClimateStatus(bool Active, int Version);
    private sealed record ClimateModelFavoriteChange(bool? Favorite);

    public static void MapClimateAssetsApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/ativos/{recurso}").RequireAuthorization();
        api.MapGet("", (ClimateAssets service, string recurso, string? q, bool? arquivados, Guid? pai, int? page, string? situacao,
            int? tamanho, Guid? cliente, string? tipo, CancellationToken ct) =>
            service.ListAsync(recurso, q, arquivados ?? false, pai, page ?? 1, ct, situacao, tamanho, cliente, tipo));
        api.MapGet("/{id:guid}", (ClimateAssets service, string recurso, Guid id, CancellationToken ct) => service.GetAsync(recurso, id, ct));
        api.MapPost("", async (ClimateAssets service, string recurso, ClimateInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(recurso, null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/ativos/{recurso}/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ClimateAssets service, string recurso, Guid id, ClimateInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(recurso, id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (ClimateAssets service, string recurso, Guid id, ClimateStatus status, CancellationToken ct) =>
        {
            await service.SetActiveAsync(recurso, id, status.Active, status.Version, ct);
            return Results.NoContent();
        });
        app.MapPost("/api/v1/ativos/ambientes/situacao-em-lote", async (ClimateAssets service, ClimateRoomStatusInput input, CancellationToken ct) =>
            Results.Ok(new { changed = await service.SetRoomStatusesAsync(input, ct) })).RequireAuthorization();
        var models = app.MapGroup("/api/v1/ativos/modelos-equipamentos").RequireAuthorization();
        models.MapGet("/carteira", (ClimateAssets service, string? q, Guid? pai, Guid? fabricante, Guid? tipoModelo,
            bool? favoritos, string? situacao, int? tamanho, int? p, CancellationToken ct) =>
            service.ModelsPageAsync(new(q, pai, fabricante, tipoModelo, favoritos ?? false, situacao ?? "Ativos", tamanho, p ?? 1), ct));
        models.MapPut("/{id:guid}/favorito", async (ClimateAssets service, Guid id, ClimateModelFavoriteChange input, CancellationToken ct) =>
        {
            if (input.Favorite is not bool favorite) throw new InvalidData("Informe se o modelo deve ficar nos favoritos.");
            await service.SetModelFavoriteAsync(id, favorite, ct);
            return Results.NoContent();
        });
        app.MapGet("/api/v1/equipamentos/{id:guid}/ficha.pdf", async (ClimateAssets service, Guid id, CancellationToken ct) =>
        {
            var file = await service.EquipmentPdfAsync(id, ct);
            return Results.File(file.Content, "application/pdf", file.Name);
        }).RequireAuthorization();
        app.MapPost("/api/v1/equipamentos/escanear", ScanLabelAsync).RequireAuthorization();
        app.MapPost(ClimateNameplate.ApiPath, ReadNameplateAsync).RequireAuthorization()
            .WithMetadata(new RequestSizeLimitAttribute(ClimateMediaReader.UploadLimit + 64 * 1024),
                new RequestFormLimitsAttribute { MultipartBodyLengthLimit = ClimateMediaReader.UploadLimit, ValueCountLimit = 8 });
    }

    private static async Task<IResult> ReadNameplateAsync(HttpRequest request, ClimateAssets assets, ClimateNameplate nameplate,
        CancellationToken ct)
    {
        assets.Require(ClimateAssets.EquipmentPath, manage: true);
        if (!nameplate.Available) throw new ExternalUnavailable("A leitura de plaquetas está indisponível neste servidor.");
        if (!request.HasFormContentType) throw new InvalidData("Envie uma foto da plaqueta como formulário.");
        IFormCollection form;
        try { form = await request.ReadFormAsync(ct); }
        catch (System.IO.InvalidDataException) { throw new InvalidData("Confira o arquivo da plaqueta. Envie uma única imagem de até 8 MB."); }
        if (form.Files.Count != 1 || form.Files.GetFile("foto") is not { } photo)
            throw new InvalidData("Selecione uma foto da plaqueta.");
        await using var stream = photo.OpenReadStream();
        return Results.Ok(await nameplate.ReadAsync(new(photo.FileName, stream, photo.Length), ct));
    }

    private static async Task<IResult> ScanLabelAsync(HttpRequest request, ClimateAssets service, ProductSession session, CancellationToken ct)
    {
        service.Require();
        if (!request.Headers.TryGetValue("X-Tonni-Largura", out var x) || !request.Headers.TryGetValue("X-Tonni-Altura", out var y)
            || !int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out var width)
            || !int.TryParse(y, NumberStyles.None, CultureInfo.InvariantCulture, out var height)
            || width is < 32 or > ClimateLabelCode.ImageLimit || height is < 32 or > ClimateLabelCode.ImageLimit
            || !string.Equals(request.ContentType, "application/octet-stream", StringComparison.OrdinalIgnoreCase)
            || (request.ContentLength is long size && size != width * height))
            throw new InvalidData("Envie uma imagem válida da etiqueta.");

        var length = width * height;
        var pixels = new byte[length + 1];
        var read = await request.Body.ReadAtLeastAsync(pixels, pixels.Length, false, ct);
        if (read != length) throw new InvalidData("Envie uma imagem válida da etiqueta.");
        var equipment = ClimateLabelCode.Decode(session, pixels, width, height);
        var id = await service.ResolveLabelAsync(equipment, null, ct);
        return Results.Ok(new { id, url = $"{session.Product.Prefix}{ClimateLabelCode.EquipmentPath}{id:D}" });
    }
}
