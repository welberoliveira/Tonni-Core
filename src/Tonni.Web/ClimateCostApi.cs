using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateCostApi
{
    private sealed record Status(int Version, bool Archived, string? Reason);
    private sealed record CommissionBatchInput(DateOnly From, DateOnly To, string? Confirmation);
    private sealed record CommissionPaymentInput(int Version, DateOnly Due);

    public static void MapClimateCostApi(this WebApplication app)
    {
        var routes = app.MapGroup("/api/v1/custos").RequireAuthorization();
        routes.MapGet("", (ClimateCosts service, DateOnly? inicio, DateOnly? fim, string? categoria, Guid? ordem, string? centro,
            string? q, bool? arquivados, int? page, CancellationToken ct) =>
            service.ReportAsync(ClimateCosts.Filter(inicio, fim, categoria, ordem, centro, q, arquivados ?? false), page ?? 1, false, ct));
        routes.MapGet("/{id:guid}", (ClimateCosts service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct));
        routes.MapPost("", async (ClimateCosts service, ClimateCostInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/custos/{id:D}", new { id });
        });
        routes.MapPut("/{id:guid}", async (ClimateCosts service, Guid id, ClimateCostInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        routes.MapPost("/previa", (ClimateCosts service, ClimateCostInput input, CancellationToken ct) => service.PreviewAsync(input, ct));
        routes.MapPost("/{id:guid}/situacao", async (ClimateCosts service, Guid id, Status state, CancellationToken ct) =>
        {
            await service.ArchiveAsync(id, state.Version, state.Archived, state.Reason, ct);
            return Results.NoContent();
        });
        routes.MapGet("/tarifas", (ClimateCosts service, CancellationToken ct) => service.RatesAsync(ct));
        routes.MapPut("/tarifas", async (ClimateCosts service, ClimateRatesView input, CancellationToken ct) =>
        {
            await service.SetRatesAsync(input, ct);
            return Results.NoContent();
        });
        var commissions = routes.MapGroup("/comissoes");
        commissions.MapGet("", (ClimateCosts service, DateOnly? inicio, DateOnly? fim, Guid? tecnico, Guid? cliente, int? page, CancellationToken ct) =>
            service.CommissionsAsync(inicio, fim, tecnico, cliente, page ?? 1, ct));
        commissions.MapGet("/carteira", (ClimateCosts service, DateOnly? inicio, DateOnly? fim, Guid? tecnico, Guid? cliente,
            string? situacao, int? p, int? tamanho, CancellationToken ct) =>
            service.CommissionLedgerAsync(new(inicio, fim, tecnico, cliente, situacao, p ?? 1, tamanho), ct));
        commissions.MapGet("/regras", (ClimateCosts service, int? page, CancellationToken ct) => service.CommissionRulesAsync(page ?? 1, ct));
        commissions.MapGet("/regras/{id:guid}", (ClimateCosts service, Guid id, CancellationToken ct) => service.CommissionRuleAsync(id, ct));
        commissions.MapPost("/regras", async (ClimateCosts service, ClimateCommissionRuleInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveCommissionRuleAsync(null, input, ct);
            return Results.Created(request.PathBase + $"/api/v1/custos/comissoes/regras/{id:D}", new { id });
        });
        commissions.MapPut("/regras/{id:guid}", async (ClimateCosts service, Guid id, ClimateCommissionRuleInput input, CancellationToken ct) =>
        {
            await service.SaveCommissionRuleAsync(id, input, ct);
            return Results.NoContent();
        });
        commissions.MapPost("/retroativas/previa", (ClimateCosts service, CommissionBatchInput input, CancellationToken ct) =>
            service.PreviewCommissionsAsync(input.From, input.To, ct));
        commissions.MapPost("/retroativas", async (ClimateCosts service, CommissionBatchInput input, CancellationToken ct) =>
            new { count = await service.GenerateCommissionsAsync(input.From, input.To, input.Confirmation, ct) });
        commissions.MapPost("/{id:guid}/repasse", async (ClimateCosts service, Guid id, CommissionPaymentInput input, CancellationToken ct) =>
            new { id = await service.ReleaseCommissionAsync(id, input.Version, input.Due, ct) });
    }
}
