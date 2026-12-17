using Tonni.Application;

namespace Tonni.Web;

internal static class PestRecurringContractsApi
{
    internal static void MapPestRecurringContractsApi(this WebApplication app)
    {
        var route = "/api/v1" + PestRecurringContracts.Path;
        var api = app.MapGroup(route).RequireAuthorization();
        api.MapGet("", (PestRecurringContracts contracts, string? q, string? situacao, int? p, CancellationToken ct) =>
            contracts.ListAsync(q, situacao, p ?? 1, ct));
        api.MapGet("/{id:guid}", (PestRecurringContracts contracts, Guid id, CancellationToken ct) => contracts.ReadAsync(id, ct));
        api.MapPost("/{id:guid}/previa", (PestRecurringContracts contracts, Guid id, PestRecurringClosureInput input, CancellationToken ct) =>
            contracts.PreviewAsync(id, input, ct));
        api.MapPost("/{id:guid}/encerramento", async (PestRecurringContracts contracts, Guid id, Closure input, HttpRequest request, CancellationToken ct) =>
        {
            var saved = await contracts.EndAsync(id, new(input.Operation, input.Through, input.Reason), input.Fingerprint, ct);
            return Results.Created(request.PathBase + route + $"/{id:D}", new { id = saved, order = id });
        });
    }

    private sealed record Closure(Guid Operation, DateOnly? Through, string? Reason, string? Fingerprint);
}
