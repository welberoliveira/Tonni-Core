using Tonni.Application;

namespace Tonni.Web;

internal static class SstRiskObservationApi
{
    private sealed record Status(bool Active, int Version);
    private sealed record Filters(string? Q, Guid? Estabelecimento, Guid? Trabalhador, Guid? Risco, string? Tipo, DateOnly? De,
        DateOnly? Ate, bool? Arquivados, bool? SemTrabalhador, bool? SemRisco, int? P)
    {
        public SstRiskObservationFilter Input => new(Q, Estabelecimento, Trabalhador, Risco, Tipo, De, Ate,
            Arquivados == true, SemTrabalhador == true, SemRisco == true);
    }

    internal static void MapSstRiskObservationApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/informes-de-risco").RequireAuthorization();
        api.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
        api.MapGet("", (SstRiskObservations service, [AsParameters] Filters f, CancellationToken ct) =>
            service.ListAsync(f.Input, f.P ?? 1, ct));
        api.MapGet("/painel", (SstRiskObservations service, [AsParameters] Filters f, CancellationToken ct) =>
            service.DashboardAsync(f.Input, ct));
        api.MapGet("/exportar", async (SstRiskObservations service, [AsParameters] Filters f, CancellationToken ct) =>
            Results.File(SstRiskObservationOutput.Csv(await service.ExportAsync(f.Input, ct)),
                SstRiskObservationOutput.ContentType, SstRiskObservationOutput.FileName));
        api.MapGet("/{id:guid}", (SstRiskObservations service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        api.MapPost("", async (SstRiskObservations service, SstRiskObservationInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/informes-de-risco/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstRiskObservations service, Guid id, SstRiskObservationInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (SstRiskObservations service, Guid id, Status input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
    }
}
