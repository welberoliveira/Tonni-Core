using System.Text.Json;
using Tonni.Application;

namespace Tonni.Web;

internal static class RentalAssetsApi
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private sealed record AssetState(int Version, bool Active);

    public static void MapRentalAssetsApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/acervo").RequireAuthorization();
        api.MapGet("", (RentalAssets service, string? q, string? categoria, string? situacao, bool? arquivados, int? page, int? size, CancellationToken ct) =>
        {
            var limit = Math.Clamp(size ?? 25, 1, 100);
            return service.ListAsync(q, categoria, situacao, arquivados ?? false, (Math.Clamp(page ?? 1, 1, 10000) - 1) * limit, limit, ct);
        });
        api.MapGet("/{id:guid}", (RentalAssets service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct));
        api.MapPost("", async (RentalAssets service, HttpRequest request, CancellationToken ct) =>
        {
            var ids = await SaveAsync(service, request, null, ct);
            return Results.Created($"{request.PathBase}/api/v1/acervo/{ids[0]:D}", new { ids });
        }).Accepts<RentalAssetInput>("application/json", "multipart/form-data");
        api.MapPut("/{id:guid}", async (RentalAssets service, HttpRequest request, Guid id, CancellationToken ct) =>
        {
            await SaveAsync(service, request, id, ct);
            return Results.NoContent();
        }).Accepts<RentalAssetInput>("application/json", "multipart/form-data");
        api.MapPost("/{id:guid}/situacao", async (CatalogService catalog, Guid id, AssetState input, CancellationToken ct) =>
        {
            await catalog.SetActiveAsync(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/foto", async (RentalAssets service, Guid id, HttpResponse response, CancellationToken ct) =>
        {
            var photo = await service.PhotoAsync(id, ct);
            response.Headers.CacheControl = "private, no-store";
            response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(photo.Content, photo.MediaType);
        });
    }

    private static async Task<Guid[]> SaveAsync(RentalAssets service, HttpRequest request, Guid? id, CancellationToken ct)
    {
        service.Require();
        try
        {
            if (!request.HasFormContentType)
            {
                var input = await request.ReadFromJsonAsync<RentalAssetInput>(ct) ?? throw new JsonException();
                return await service.SaveAsync(id, input, null, ct);
            }
            var form = await request.ReadFormAsync(ct);
            var json = form["dados"];
            var file = form.Files.GetFile("foto");
            if (json.Count != 1 || json[0] is not { Length: > 0 and <= 10000 } || form.Files.Count != (file is null ? 0 : 1))
                throw new InvalidData("Informe os dados do equipamento e selecione apenas uma foto.");
            var metadata = JsonSerializer.Deserialize<RentalAssetInput>(json[0]!, Json) ?? throw new JsonException();
            await using var stream = file?.OpenReadStream();
            return await service.SaveAsync(id, metadata, file is null || stream is null ? null : new(file.FileName, stream, file.Length), ct);
        }
        catch (JsonException) { throw new InvalidData("Confira os dados do equipamento."); }
    }
}
