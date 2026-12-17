using Tonni.Application;

namespace Tonni.Web;

internal static class WaterRouteCostsApi
{
    private sealed record Input(WaterRouteCostInput? Data, Guid? Order = null, int? Version = null, string? Confirmation = null);

    public static void MapWaterRouteCostsApi(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/simulador").RequireAuthorization();
        group.MapGet("/pedidos/{id:guid}", (WaterRouteCosts costs, Guid id, CancellationToken ct) => costs.SourceAsync(id, ct));
        group.MapPost("/previa", (WaterRouteCosts costs, Input input, CancellationToken ct) =>
            costs.PreviewAsync(input.Data ?? throw new InvalidData("Informe os dados da simulação."), input.Order, input.Version, ct));
        group.MapPost("/resumo", async (WaterRouteCosts costs, Input input, HttpResponse response, CancellationToken ct) =>
        {
            var file = await costs.ExportAsync(input.Data ?? throw new InvalidData("Informe os dados da simulação."), input.Order, input.Version, input.Confirmation, ct);
            response.Headers.CacheControl = "no-store";
            return Results.File(file, "application/pdf", WaterRouteCosts.SummaryFileName);
        });
    }
}
