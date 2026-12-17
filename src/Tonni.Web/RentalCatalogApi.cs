using System.Text.Json;
using Tonni.Application;

namespace Tonni.Web;

internal static class RentalCatalogApi
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private sealed record PublicationInput(int Version, bool Active, int? StorefrontVersion = null);
    private sealed record StorefrontChange(RentalStorefrontInput Settings, bool RemoveBanner = false);
    private sealed record ArchiveInput(int Version, bool Archived);
    private sealed record RejectionInput(int Version, string? Reason);

    internal static void MapRentalCatalogApi(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/catalogo-publico").RequireAuthorization();
        group.MapGet("", (RentalPublicCatalog service, string? q, bool? arquivados, int? p, CancellationToken ct) =>
            service.ListAsync(q, arquivados ?? false, p ?? 1, ct));
        group.MapGet("/previa", (RentalPublicCatalog service, string? q, int? p, CancellationToken ct) => service.PreviewCatalogAsync(q, p ?? 1, ct));
        group.MapGet("/apresentacao", (RentalPublicCatalog service, CancellationToken ct) => service.SiteAsync(ct));
        group.MapPut("/apresentacao", async (RentalPublicCatalog service, HttpRequest request, CancellationToken ct) =>
        {
            await SaveStorefrontAsync(service, request, ct);
            return Results.NoContent();
        }).Accepts<StorefrontChange>("application/json", "multipart/form-data");
        group.MapGet("/{id:guid}", (RentalPublicCatalog service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        group.MapPost("", async (RentalPublicCatalog service, RentalListingInput data, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, data, ct);
            return Results.Created($"{request.PathBase}/api/v1/catalogo-publico/{id:D}", new { id });
        });
        group.MapPut("/{id:guid}", async (RentalPublicCatalog service, Guid id, RentalListingInput data, CancellationToken ct) =>
        {
            await service.SaveAsync(id, data, ct);
            return Results.NoContent();
        });
        group.MapPut("/{id:guid}/arquivamento", async (RentalPublicCatalog service, Guid id, ArchiveInput data, CancellationToken ct) =>
        {
            await service.SetArchivedAsync(id, data.Version, data.Archived, ct);
            return Results.NoContent();
        });
        group.MapPut("/publicacao", async (RentalPublicCatalog service, PublicationInput data, CancellationToken ct) =>
        {
            await service.SetPublishedAsync(data.Version, data.Active, ct, data.StorefrontVersion);
            return Results.NoContent();
        });
        var inbox = group.MapGroup("/solicitacoes");
        inbox.MapGet("", (RentalPublicCatalog service, string? q, string? situacao, int? p, CancellationToken ct) =>
            service.ListRequestsAsync(q, situacao, p ?? 1, ct));
        inbox.MapGet("/{id:guid}", (RentalPublicCatalog service, Guid id, CancellationToken ct) => service.ReadRequestAsync(id, ct));
        inbox.MapPost("/{id:guid}/previa", (RentalPublicCatalog service, Guid id, RentalCatalogPreparation data, CancellationToken ct) =>
            service.PreviewPreparationAsync(id, data, ct));
        inbox.MapPost("/{id:guid}/orcamento", async (RentalPublicCatalog service, Guid id, RentalCatalogPreparation data, HttpRequest request, CancellationToken ct) =>
        {
            var quote = await service.GenerateQuoteAsync(id, data, ct);
            return Results.Created($"{request.PathBase}/api/v1/orcamentos/{quote:D}", new { id = quote });
        });
        inbox.MapPost("/{id:guid}/recusa", async (RentalPublicCatalog service, Guid id, RejectionInput data, CancellationToken ct) =>
        {
            await service.RejectAsync(id, data.Version, data.Reason, ct);
            return Results.NoContent();
        });
    }

    private static async Task SaveStorefrontAsync(RentalPublicCatalog service, HttpRequest request, CancellationToken ct)
    {
        service.Require();
        try
        {
            if (!request.HasFormContentType)
            {
                var change = await request.ReadFromJsonAsync<StorefrontChange>(ct);
                if (change?.Settings is null) throw new JsonException();
                await service.SaveSiteAsync(change.Settings, null, change.RemoveBanner, ct);
                return;
            }
            var form = await request.ReadFormAsync(ct);
            var json = form["dados"];
            var file = form.Files.GetFile("foto");
            if (json.Count != 1 || json[0] is not { Length: > 0 and <= 10000 } || form.Files.Count != (file is null ? 0 : 1))
                throw new InvalidData("Informe os dados da página e selecione apenas uma foto.");
            var metadata = JsonSerializer.Deserialize<StorefrontChange>(json[0]!, Json);
            if (metadata?.Settings is null) throw new JsonException();
            await using var stream = file?.OpenReadStream();
            var banner = file is null || stream is null ? null : new Upload(file.FileName, stream, file.Length);
            await service.SaveSiteAsync(metadata.Settings, banner, metadata.RemoveBanner, ct);
        }
        catch (JsonException) { throw new InvalidData("Confira os dados da página."); }
    }
}
