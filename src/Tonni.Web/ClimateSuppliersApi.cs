using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateSuppliersApi
{
    private sealed record ActiveInput(int Version, bool Active);
    private sealed record BatchInput(ClimateSupplierChange[]? Items, bool Active);

    internal static void MapClimateSuppliersApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + ClimateSuppliers.Path).RequireAuthorization();
        api.MapGet("", (ClimateSuppliers suppliers, string? q, string? situacao, int? p, int? tamanho, CancellationToken ct) =>
            suppliers.DirectoryAsync(q, situacao, p ?? 1, tamanho ?? 30, ct));
        api.MapGet("/{id:guid}", (ClimateSuppliers suppliers, Guid id, CancellationToken ct) => suppliers.ReadAsync(id, ct));
        api.MapPost("", async (ClimateSuppliers suppliers, ClimateSupplierInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await suppliers.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{ClimateSuppliers.Path}/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ClimateSuppliers suppliers, Guid id, ClimateSupplierInput input, CancellationToken ct) =>
        {
            await suppliers.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (ClimateSuppliers suppliers, Guid id, ActiveInput input, CancellationToken ct) =>
        {
            await suppliers.SetActiveAsync([new(id, input.Version)], input.Active, ct);
            return Results.NoContent();
        });
        api.MapPost("/situacao", async (ClimateSuppliers suppliers, BatchInput input, CancellationToken ct) =>
        {
            await suppliers.SetActiveAsync(input.Items, input.Active, ct);
            return Results.NoContent();
        });
    }
}
