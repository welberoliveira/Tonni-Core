using Tonni.Application;

namespace Tonni.Web;

internal static class WorkshopCounterApi
{
    private sealed record Change(int Version, string? Reason);

    public static void MapWorkshopCounterApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/balcao").RequireAuthorization();
        api.MapGet("", (WorkshopCounter counter, string? q, string? situacao, int? p, CancellationToken ct) =>
            counter.ListAsync(q, situacao, p ?? 1, ct));
        api.MapGet("/consulta", (WorkshopCounter service, [AsParameters] WorkshopCommercialQuery query, CancellationToken ct) =>
            service.DirectoryAsync(query.ToFilter(), ct));
        api.MapGet("/{id:guid}", (WorkshopCounter counter, Guid id, CancellationToken ct) => counter.DetailAsync(id, ct));
        api.MapPost("/previa", (WorkshopCounter counter, WorkshopCounterInput input, CancellationToken ct) => counter.PreviewAsync(null, input, ct));
        api.MapPost("/{id:guid}/previa", (WorkshopCounter counter, Guid id, WorkshopCounterInput input, CancellationToken ct) =>
            counter.PreviewAsync(id, input, ct));
        api.MapPost("", async (WorkshopCounter counter, WorkshopCounterInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await counter.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/balcao/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (WorkshopCounter counter, Guid id, WorkshopCounterInput input, CancellationToken ct) =>
        {
            await counter.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/confirmar", async (WorkshopCounter counter, Guid id, Change input, CancellationToken ct) =>
        {
            await counter.PostAsync(id, input.Version, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/cancelar", async (WorkshopCounter counter, Guid id, Change input, CancellationToken ct) =>
        {
            await counter.CancelAsync(id, input.Version, input.Reason, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/recibo", async (WorkshopCounter counter, Guid id, CancellationToken ct) =>
        {
            var pdf = await counter.ReceiptAsync(id, ct);
            return Results.File(pdf.Content, "application/pdf", pdf.Name);
        });
    }
}
