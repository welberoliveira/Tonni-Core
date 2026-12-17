using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateInventoryApi
{
    private sealed record StockState(int Version, bool Active);
    private sealed record PreviewInput(Guid Order, string? Lines);

    public static void MapClimateInventoryApi(this WebApplication app)
    {
        var routes = app.MapGroup("/api/v1/estoque").RequireAuthorization();
        routes.MapGet("", async (ClimateInventory inventory, string? q, Guid? cliente, Guid? ordem, bool? arquivados, int? page, CancellationToken ct) =>
            (await inventory.ListAsync(q, cliente, ordem, arquivados ?? false, page ?? 1, ct)).Take(ClimateInventory.PageSize));
        routes.MapGet("/{id:guid}", (ClimateInventory inventory, Guid id, CancellationToken ct) => inventory.GetAsync(id, ct));
        routes.MapGet("/cadastro-cliente/{client:guid}", (ClimateInventory inventory, Guid client, CancellationToken ct) =>
            inventory.RegistrationOptionsAsync(client, ct));
        routes.MapGet("/baixa-cliente/{client:guid}", (ClimateInventory inventory, Guid client, CancellationToken ct) =>
            inventory.WithdrawalOptionsAsync(client, ct));
        routes.MapPost("/baixa-cliente/{client:guid}", async (ClimateInventory inventory, Guid client, ClimateCustomerWithdrawalInput input,
            CancellationToken ct) => new { id = await inventory.WithdrawAsync(client, input, ct) });
        routes.MapGet("/movimentos", async (ClimateInventory inventory, Guid? peca, Guid? ordem, Guid? cliente, int? page, CancellationToken ct) =>
            (await inventory.HistoryAsync(peca, ordem, page ?? 1, ct, cliente)).Take(ClimateInventory.PageSize));
        routes.MapPost("", async (ClimateInventory inventory, ClimatePartInput item, HttpRequest request, CancellationToken ct) =>
        {
            var id = await inventory.SaveAsync(null, item, ct);
            return Results.Created($"{request.PathBase}/api/v1/estoque/{id:D}", new { id });
        });
        routes.MapPut("/{id:guid}", async (ClimateInventory inventory, Guid id, ClimatePartInput item, CancellationToken ct) =>
        {
            await inventory.SaveAsync(id, item, ct);
            return Results.NoContent();
        });
        routes.MapPost("/{id:guid}/situacao", async (ClimateInventory inventory, Guid id, StockState state, CancellationToken ct) =>
        {
            await inventory.SetActiveAsync(id, state.Active, state.Version, ct);
            return Results.NoContent();
        });
        routes.MapPost("/{id:guid}/movimentos", async (ClimateInventory inventory, Guid id, ClimateStockInput input, CancellationToken ct) =>
            new { id = await inventory.MoveAsync(id, input, ct) });
        routes.MapPost("/previa", (ClimateInventory inventory, PreviewInput input, CancellationToken ct) => inventory.PreviewAsync(input.Order, input.Lines, ct));
    }
}
