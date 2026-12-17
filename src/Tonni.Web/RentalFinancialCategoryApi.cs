using Tonni.Application;

namespace Tonni.Web;

internal static class RentalFinancialCategoryApi
{
    private sealed record CategoryStatus(int Version, bool Active);

    internal static void MapRentalFinancialCategoryApi(this WebApplication app)
    {
        const string path = "/api/v1" + RentalFinancialCategories.Path;
        var group = app.MapGroup(path).RequireAuthorization();
        group.MapGet("", (RentalFinancialCategories categories, string? q, bool? arquivados, int? p, int? tamanho, CancellationToken ct) =>
            categories.ListAsync(q, arquivados ?? false, p ?? 1, tamanho ?? 25, ct));
        group.MapGet("/{id:guid}", (RentalFinancialCategories categories, Guid id, CancellationToken ct) => categories.ReadAsync(id, ct));
        group.MapGet("/opcoes", (RentalFinancialCategories categories, CancellationToken ct) => categories.FiltersAsync(ct));
        group.MapPost("", async (RentalFinancialCategories categories, RentalFinancialCategoryInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await categories.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}{path}/{id:D}", new { id });
        });
        group.MapPut("/{id:guid}", async (RentalFinancialCategories categories, Guid id, RentalFinancialCategoryInput input, CancellationToken ct) =>
        {
            await categories.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        group.MapPut("/{id:guid}/situacao", async (RentalFinancialCategories categories, Guid id, CategoryStatus input, CancellationToken ct) =>
        {
            await categories.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
    }
}
