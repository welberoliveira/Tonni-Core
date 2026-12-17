using Tonni.Application;

namespace Tonni.Web;

internal static class SstExposureApi
{
    public static void MapSstExposureApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/horas-exposicao").RequireAuthorization();
        api.MapGet("/{id:guid}", (SstExposureRecords service, HttpResponse response, Guid id, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.ReadAsync(id, ct);
        });
        api.MapPost("", async (SstExposureRecords service, HttpRequest request, SstExposureInput input, CancellationToken ct) =>
        {
            var saved = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/horas-exposicao/{saved.Id:D}", new { saved.Id, saved.Version });
        });
        api.MapPut("/{id:guid}", async (SstExposureRecords service, Guid id, SstExposureInput input, CancellationToken ct) =>
        {
            var saved = await service.SaveAsync(id, input, ct);
            return Results.Ok(new { saved.Id, saved.Version });
        });
    }
}
