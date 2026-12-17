using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web;

internal static class PestMonitoringApi
{
    internal sealed class InspectionFilters
    {
        [FromQuery(Name = "cliente")] public Guid? Client { get; init; }
        [FromQuery(Name = "area")] public Guid? Area { get; init; }
        [FromQuery(Name = "ponto")] public Guid? Point { get; init; }
        [FromQuery(Name = "ordem")] public Guid? Order { get; init; }
        [FromQuery(Name = "q")] public string? Search { get; init; }
        [FromQuery(Name = "situacao")] public string? Status { get; init; }
        [FromQuery(Name = "evidencia")] public string? Evidence { get; init; }
        [FromQuery(Name = "de")] public DateOnly? From { get; init; }
        [FromQuery(Name = "ate")] public DateOnly? To { get; init; }
        [FromQuery(Name = "page")] public int? Page { get; init; }
    }

    public static void MapPestMonitoringApi(this WebApplication app)
    {
        var assets = app.MapGroup("/api/v1/areas-pragas").RequireAuthorization();
        assets.MapGet("", (PestMonitoring service, Guid? cliente, Guid? area, string? categoria, string? q, bool? arquivados, int? page, CancellationToken ct) =>
            service.ListAssetsAsync(new(cliente, area, categoria, q, arquivados == true), page ?? 1, ct));
        assets.MapGet("/{id:guid}", (PestMonitoring service, Guid id, CancellationToken ct) => service.AssetAsync(id, ct));
        assets.MapPost("", async (PestMonitoring service, PestAssetInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAssetAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/areas-pragas/{id:D}", new { id });
        });
        assets.MapPut("/{id:guid}", async (PestMonitoring service, Guid id, PestAssetInput input, CancellationToken ct) =>
        {
            await service.SaveAssetAsync(id, input, ct);
            return Results.NoContent();
        });
        assets.MapPost("/{id:guid}/situacao", async (PestMonitoring service, Guid id, PestActivation input, CancellationToken ct) =>
        {
            await service.ActivateAssetAsync(id, input, ct);
            return Results.NoContent();
        });

        var inspections = app.MapGroup("/api/v1/mip").RequireAuthorization();
        inspections.MapGet("", (PestMonitoring service, [AsParameters] InspectionFilters f, CancellationToken ct) => service.ListAsync(
            new(f.Client, f.Area, f.Point, f.Order, f.Search, f.Status, f.Evidence, f.From, f.To), f.Page ?? 1, ct));
        inspections.MapGet("/{id:guid}", (PestMonitoring service, Guid id, CancellationToken ct) => service.InspectionAsync(id, ct));
        inspections.MapPost("", async (PestMonitoring service, PestInspectionInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveInspectionAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/mip/{id:D}", new { id });
        });
        inspections.MapPut("/{id:guid}", async (PestMonitoring service, Guid id, PestInspectionInput input, CancellationToken ct) =>
        {
            await service.SaveInspectionAsync(id, input, ct);
            return Results.NoContent();
        });
        inspections.MapPost("/{id:guid}/situacao", async (PestMonitoring service, Guid id, PestInspectionTransition input, CancellationToken ct) =>
        {
            await service.ChangeAsync(id, input, ct);
            return Results.NoContent();
        });
        inspections.MapGet("/{id:guid}/pdf", async (PestMonitoring service, Guid id, CancellationToken ct) =>
        {
            var file = await service.ReportAsync(id, ct);
            return Results.File(file.Content, "application/pdf", file.Name);
        });
    }
}
