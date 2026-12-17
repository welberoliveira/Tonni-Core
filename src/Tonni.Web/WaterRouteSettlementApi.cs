using Tonni.Application;

namespace Tonni.Web;

internal static class WaterRouteSettlementApi
{
    private sealed record CloseInput(WaterSettlementInput? Data, string? Fingerprint);
    private sealed record ReopenInput(string? Reason);

    public static void MapWaterRouteSettlementApi(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/rotas/{id:guid}/fechamento").RequireAuthorization();
        group.MapGet("", (WaterRouteSettlements settlements, Guid id, int? revisao, CancellationToken ct) => settlements.ViewAsync(id, revisao, ct));
        group.MapPost("/previa", (WaterRouteSettlements settlements, Guid id, WaterSettlementInput input, CancellationToken ct) =>
            settlements.PreviewAsync(id, input, ct));
        group.MapPost("/fechar", async (WaterRouteSettlements settlements, Guid id, CloseInput input, HttpRequest request, CancellationToken ct) =>
        {
            var revision = await settlements.CloseAsync(id, input.Data ?? throw new InvalidData("Informe os dados da conciliação."), input.Fingerprint, ct);
            return Results.Created($"{request.PathBase}/api/v1/rotas/{id:D}/fechamento?revisao={revision}", new { revision });
        });
        group.MapPost("/{revision:int}/reabrir", async (WaterRouteSettlements settlements, Guid id, int revision, ReopenInput input, CancellationToken ct) =>
        {
            await settlements.ReopenAsync(id, revision, input.Reason, ct);
            return Results.NoContent();
        });
        group.MapGet("/{revision:int}/csv", async (WaterRouteSettlements settlements, Guid id, int revision, CancellationToken ct) =>
        {
            var document = await settlements.ExportAsync(id, revision, ct);
            return Results.File(WaterRouteSettlementExport.Csv(document), "text/csv; charset=utf-8", WaterRouteSettlementExport.Name(document, "csv"));
        });
        group.MapGet("/{revision:int}/pdf", async (WaterRouteSettlements settlements, Guid id, int revision, CancellationToken ct) =>
        {
            var document = await settlements.ExportAsync(id, revision, ct);
            var brand = await settlements.ClosingBrandAsync(document, ct);
            return Results.File(WaterRouteSettlementExport.Pdf(document, brand), "application/pdf", WaterRouteSettlementExport.Name(document, "pdf"));
        });
    }
}
