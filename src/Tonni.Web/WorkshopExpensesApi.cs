using Tonni.Application;

namespace Tonni.Web;

internal static class WorkshopExpensesApi
{
    public static void MapWorkshopExpensesApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + WorkshopExpenses.Path).RequireAuthorization();
        api.MapGet("", (WorkshopExpenses service, string? q, string? categoria, DateOnly? inicio, DateOnly? fim, int? p, Guid? plano,
            CancellationToken ct) => service.EntriesAsync(q, categoria, inicio, fim, p ?? 1, ct, plano));
        api.MapGet("/categorias", (WorkshopExpenses service, CancellationToken ct) => service.CategoriesAsync(ct));
        api.MapGet("/recorrentes", (WorkshopExpenses service, string? q, string? categoria, bool? inativas, int? p, CancellationToken ct) =>
            service.PlanListAsync(q, categoria, inativas == true, p ?? 1, ct));
        api.MapGet("/recorrentes/{id:guid}", (WorkshopExpenses service, Guid id, CancellationToken ct) => service.GetAsync(id, ct));
        api.MapPost("/recorrentes", async (WorkshopExpenses service, WorkshopExpensePlanInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}{WorkshopExpenses.Path}/recorrentes/{id:D}", new { id });
        });
        api.MapPut("/recorrentes/{id:guid}", async (WorkshopExpenses service, Guid id, WorkshopExpensePlanInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/recorrentes/{id:guid}/situacao", async (WorkshopExpenses service, Guid id, State input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
        api.MapPost("/recorrentes/{id:guid}/gerar", async (WorkshopExpenses service, Guid id, Issue input, HttpRequest request, CancellationToken ct) =>
        {
            var payable = await service.GenerateAsync(id, input.Version, input.Due, ct);
            return Results.Created($"{request.PathBase}/contas-a-pagar/{payable:D}", new { id = payable });
        });
    }

    private sealed record State(int Version, bool Active);
    private sealed record Issue(int Version, DateOnly Due);
}
