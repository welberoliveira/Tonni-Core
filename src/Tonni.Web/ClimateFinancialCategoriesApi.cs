using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateFinancialCategoriesApi
{
    private sealed record ActiveInput(int Version, bool Active);

    internal static void MapClimateFinancialCategoriesApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + ClimateFinancialCategories.Path).RequireAuthorization();
        api.MapGet("", (ClimateFinancialCategories categories, string? q, bool? arquivadas, CancellationToken ct) =>
            categories.ListAsync(q, arquivadas ?? false, ct));
        api.MapGet("/{id:guid}", (ClimateFinancialCategories categories, Guid id, CancellationToken ct) => categories.ReadAsync(id, ct));
        api.MapPost("", async (ClimateFinancialCategories categories, ClimateFinancialCategoryInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await categories.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{ClimateFinancialCategories.Path}/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ClimateFinancialCategories categories, Guid id, ClimateFinancialCategoryInput input, CancellationToken ct) =>
        {
            await categories.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (ClimateFinancialCategories categories, Guid id, ActiveInput input, CancellationToken ct) =>
        {
            await categories.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
    }
}
