using Tonni.Application;

namespace Tonni.Web;

internal static class SstFapApi
{
    public static void MapSstFapApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/fap").RequireAuthorization();
        api.MapGet("", (SstFapRecords service, HttpResponse response, Guid? pai, int? ano, bool? arquivados, int? p, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.ListAsync(pai, ano, arquivados == true, p ?? 1, ct);
        });
        api.MapGet("/{site:guid}/{year:int}", (SstFapRecords service, HttpResponse response, Guid site, int year, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.ReadAsync(site, year, ct);
        });
        api.MapPost("", async (SstFapRecords service, HttpRequest request, SstFapInput input, CancellationToken ct) =>
        {
            var saved = await service.SaveAsync(null, null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/fap/{saved.Establishment:D}/{saved.Year}",
                new { saved.Establishment, saved.Year, saved.Version });
        });
        api.MapPut("/{site:guid}/{year:int}", async (SstFapRecords service, Guid site, int year, SstFapInput input, CancellationToken ct) =>
        {
            var saved = await service.SaveAsync(site, year, input, ct);
            return Results.Ok(new { saved.Establishment, saved.Year, saved.Version });
        });
        api.MapPost("/{site:guid}/{year:int}/situacao", async (SstFapRecords service, Guid site, int year, SstFapStatusInput input, CancellationToken ct) =>
        {
            await service.ChangeStatusAsync(site, year, input, ct);
            return Results.NoContent();
        });
    }
}
