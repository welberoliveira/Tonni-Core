using Tonni.Application;

namespace Tonni.Web;

internal static class SstWorkPermitApi
{
    internal static void MapSstWorkPermitApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/permissao-trabalho").RequireAuthorization();
        api.MapGet("", async (SstWorkPermits service, string? q, Guid? estabelecimento, string? situacao, string? visao, int? p, CancellationToken ct) =>
        {
            var page = Math.Clamp(p ?? 1, 1, 10000);
            var result = await service.ListAsync(new(q, estabelecimento, situacao, visao), page, ct);
            return Results.Ok(new { registros = result.Rows, indicadores = result.Totals, pagina = page, proxima = result.HasNext });
        });
        api.MapGet("/{id:guid}", (SstWorkPermits service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct));
        api.MapPost("", async (SstWorkPermits service, SstPermitInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/permissao-trabalho/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstWorkPermits service, Guid id, SstPermitInput input, CancellationToken ct) =>
            Results.Ok(new { id = await service.SaveAsync(id, input, ct) }));
        api.MapPost("/{id:guid}/etapas/{acao}", async (SstWorkPermits service, Guid id, string acao, SstPermitAction input, CancellationToken ct) =>
        {
            await service.ActAsync(id, acao, input, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/documento", async (SstWorkPermits service, Guid id, Guid? revisao, CancellationToken ct) =>
            File(await service.DocumentAsync(id, revisao, ct)));
        api.MapGet("/relatorio.csv", async (SstWorkPermits service, string? q, Guid? estabelecimento, string? situacao, string? visao, CancellationToken ct) =>
            File(await service.CsvAsync(new(q, estabelecimento, situacao, visao), ct)));

        var catalog = app.MapGroup("/api/v1/atividades-criticas").RequireAuthorization();
        catalog.MapGet("", async (SstWorkPermits service, string? q, string? tipo, bool? arquivadas, int? p, CancellationToken ct) =>
        {
            var page = Math.Clamp(p ?? 1, 1, 10000);
            var result = await service.ActivityListAsync(q, tipo, arquivadas == true, page, ct);
            return Results.Ok(new { registros = result.Rows, pagina = page, proxima = result.HasNext });
        });
        catalog.MapGet("/{id:guid}", (SstWorkPermits service, Guid id, CancellationToken ct) => service.ActivityAsync(id, ct));
        catalog.MapPost("", async (SstWorkPermits service, SstCriticalActivityInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveActivityAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/atividades-criticas/{id:D}", new { id });
        });
        catalog.MapPut("/{id:guid}", async (SstWorkPermits service, Guid id, SstCriticalActivityInput input, CancellationToken ct) =>
            Results.Ok(new { id = await service.SaveActivityAsync(id, input, ct) }));
        catalog.MapPost("/{id:guid}/situacao", async (SstWorkPermits service, Guid id, ActivityStatus input, CancellationToken ct) =>
        {
            await service.SetActivityAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
    }

    private static IResult File(SstPreventionFile file) => Results.File(file.Content, file.MediaType, file.Name);
    private sealed record ActivityStatus(int Version, bool Active);
}
