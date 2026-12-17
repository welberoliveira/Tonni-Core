using Tonni.Application;

namespace Tonni.Web;

internal static class RentalAssetCategoryApi
{
    private sealed record CategoryStatus(int Version, bool Active);

    internal static void MapRentalAssetCategoryApi(this WebApplication app)
    {
        const string path = "/api/v1/ajustes/categorias-acervo";
        var group = app.MapGroup(path).RequireAuthorization();
        group.MapGet("", (RentalAssetCategories categories, string? q, bool? arquivados, int? p, int? tamanho, CancellationToken ct) =>
            categories.ListAsync(q, arquivados ?? false, p ?? 1, tamanho ?? 25, ct));
        group.MapGet("/{id:guid}", (RentalAssetCategories categories, Guid id, CancellationToken ct) => categories.ReadAsync(id, ct));
        group.MapPost("", async (RentalAssetCategories categories, RentalAssetCategoryInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await categories.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}{path}/{id:D}", new { id });
        });
        group.MapPut("/{id:guid}", async (RentalAssetCategories categories, Guid id, RentalAssetCategoryInput input, CancellationToken ct) =>
        {
            await categories.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        group.MapPut("/{id:guid}/situacao", async (RentalAssetCategories categories, Guid id, CategoryStatus input, CancellationToken ct) =>
        {
            await categories.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
    }
}
