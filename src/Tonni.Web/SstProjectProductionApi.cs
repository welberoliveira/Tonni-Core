using Tonni.Application;

namespace Tonni.Web;

internal static class SstProjectProductionApi
{
    public static void MapSstProjectProductionApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/contratos").RequireAuthorization();
        api.MapGet("/producao", (SstProjectProduction service, DateOnly? competencia, string? q, bool? pendentes, int? page, CancellationToken ct) =>
            service.ListAsync(competencia ?? SstProjectProduction.CurrentPeriod, q, pendentes == true, false, page ?? 1, ct));
        api.MapGet("/fechamento", (SstProjectProduction service, DateOnly? competencia, string? q, bool? pendentes, int? page, CancellationToken ct) =>
            service.ListAsync(competencia ?? SstProjectProduction.CurrentPeriod, q, pendentes == true, true, page ?? 1, ct));
        api.MapGet("/{id:guid}/competencias/{period:datetime}", (SstProjectProduction service, Guid id, DateOnly period, CancellationToken ct) =>
            service.ReadAsync(id, period, ct));
        api.MapPost("/{id:guid}/producao/previa", (SstProjectProduction service, Guid id, SstProjectProductionInput input, CancellationToken ct) =>
            service.PreviewAsync(id, input, ct));
        api.MapPost("/{id:guid}/producao", async (SstProjectProduction service, Guid id, SstProjectProductionConfirmation input, CancellationToken ct) =>
        {
            if (input.Production is null) throw new InvalidData("Informe os dados da produção para confirmar.");
            return Results.Ok(new { id = await service.RecordAsync(id, input, ct) });
        });
        api.MapPost("/{id:guid}/competencias/{period:datetime}/mensalidade", async (SstProjectProduction service, Guid id,
            DateOnly period, SstProjectBillingInput input, CancellationToken ct) =>
            Results.Ok(new { id = await service.IssueAsync(id, period, input, ct) }));
        api.MapPost("/{id:guid}/competencias/{period:datetime}/arquivo", async (SstProjectProduction service, Guid id, DateOnly period, CancellationToken ct) =>
            Results.Ok(new { id = await service.PublishAsync(id, period, ct) }));
    }
}
