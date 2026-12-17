using Tonni.Application;

namespace Tonni.Web;

internal static class RentalDeliveriesApi
{
    private sealed record CancelInput(int Version, string? Reason);
    private sealed record PreviewInput(int Version, Dictionary<string, string?> Values);

    internal static void MapRentalDeliveriesApi(this WebApplication app)
    {
        app.MapGet("/api/v1/saidas", (RentalDeliveries service, string? q, string? situacao, string? tipo, DateOnly? inicio, DateOnly? fim, int? p,
            CancellationToken ct) => service.ListDispatchesAsync(new(q, situacao, tipo, inicio, fim, p ?? 1), ct)).RequireAuthorization();
        var group = app.MapGroup("/api/v1/entregas").RequireAuthorization();
        group.MapGet("", (RentalDeliveries service, DateOnly? inicio, DateOnly? fim, Guid? contrato, string? q, string? situacao, int? p, CancellationToken ct) =>
            service.ListAsync(new(inicio, fim, contrato, q, situacao, p ?? 1), ct));
        group.MapGet("/{id:guid}", (RentalDeliveries service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        group.MapGet("/contratos", (RentalDeliveries service, CancellationToken ct) => service.ContractOptionsAsync(null, ct));
        group.MapPost("/ordens/{order:guid}/previa-saida", (WorkService work, Guid order, PreviewInput data, CancellationToken ct) =>
            work.PreviewRentalHandoffAsync(order, data.Version, data.Values, ct));
        group.MapPost("", async (RentalDeliveries service, RentalDeliveryInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/entregas/{id:D}", new { id });
        });
        group.MapPut("/{id:guid}", async (RentalDeliveries service, Guid id, RentalDeliveryInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        group.MapPost("/{id:guid}/cancelamento", async (RentalDeliveries service, Guid id, CancelInput input, CancellationToken ct) =>
        {
            await service.CancelAsync(id, input.Version, input.Reason, ct);
            return Results.NoContent();
        });
        var custody = app.MapGroup("/api/v1/devolucoes").RequireAuthorization();
        custody.MapGet("", (RentalDeliveries service, string? q, string? situacao, DateOnly? inicio, DateOnly? fim, int? p, CancellationToken ct) =>
            service.ListReturnsAsync(new(q, situacao, inicio, fim, p ?? 1), ct));
        custody.MapGet("/{id:guid}", async (WorkService work, Guid id, CancellationToken ct) =>
            (await work.GetAsync(id, false, ct)).RentalCustody ?? throw new MissingRecord());
        custody.MapPost("/{id:guid}/previa", (WorkService work, Guid id, PreviewInput data, CancellationToken ct) =>
            work.PreviewRentalIntakeAsync(id, data.Version, data.Values, ct));
        app.MapPost("/api/v1/vistorias/{id:guid}/previa", (WorkService work, Guid id, PreviewInput data, CancellationToken ct) =>
            work.PreviewRentalInspectionAsync(id, data.Version, data.Values, ct)).RequireAuthorization();
    }
}
