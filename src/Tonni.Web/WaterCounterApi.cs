using Tonni.Application;

namespace Tonni.Web;

internal static class WaterCounterApi
{
    private sealed record CancellationInput(int Version, string? Reason);

    public static void MapWaterCounterApi(this WebApplication app)
    {
        var counter = app.MapGroup("/api/v1/balcao").RequireAuthorization();
        counter.MapGet("", (WaterCounterSales sales, string? q, DateOnly? inicio, DateOnly? fim, string? situacao, int? p, CancellationToken ct) =>
            sales.ListAsync(new(q, inicio, fim, situacao, p ?? 1), ct));
        counter.MapGet("/{id:guid}", (WaterCounterSales sales, Guid id, CancellationToken ct) => sales.GetAsync(id, ct));
        counter.MapPost("/previa", (WaterCounterSales sales, WaterCounterInput input, CancellationToken ct) => sales.PreviewAsync(input, ct));
        counter.MapPost("", async (WaterCounterSales sales, WaterCounterInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await sales.ConfirmAsync(input, ct);
            return Results.Created($"{request.PathBase}/api/v1/balcao/{id:D}", new { id });
        });
        counter.MapPost("/{id:guid}/cancelar", async (WaterCounterSales sales, Guid id, CancellationInput input, CancellationToken ct) =>
        {
            await sales.CancelAsync(id, input.Version, input.Reason, ct);
            return Results.NoContent();
        });
        counter.MapGet("/{id:guid}/comprovante", async (WaterCounterSales sales, Guid id, HttpResponse response, CancellationToken ct) =>
        {
            var file = await sales.ReceiptAsync(id, ct);
            response.Headers.CacheControl = "no-store";
            return Results.File(file.Content, "application/pdf", file.Name);
        });
    }
}
