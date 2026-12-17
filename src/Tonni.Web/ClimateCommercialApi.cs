using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateCommercialApi
{
    private sealed record OpportunityState(int Version, bool Lost, string? Reason);

    internal static void MapClimateCommercialApi(this WebApplication app)
    {
        var opportunities = app.MapGroup("/api/v1/oportunidades").RequireAuthorization();
        opportunities.MapGet("", (ClimateCommercial service, string? q, string? situacao, Guid? cliente, int? page, CancellationToken ct) =>
            service.OpportunitiesAsync(new(q, situacao, cliente, page ?? 1), ct));
        opportunities.MapGet("/resumo", (ClimateCommercial service, string? q, string? situacao, Guid? cliente, CancellationToken ct) =>
            service.OpportunitySummaryAsync(new(q, situacao, cliente), ct));
        opportunities.MapGet("/sem-atendimento", (ClimateCommercial service, string? q, DateOnly? desde, int? page, CancellationToken ct) =>
            service.UnservedClientsAsync(q, desde, page ?? 1, ct));
        opportunities.MapGet("/{id:guid}", (ClimateCommercial service, Guid id, CancellationToken ct) => service.OpportunityAsync(id, ct));
        opportunities.MapPost("", async (ClimateCommercial service, ClimateOpportunityInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveOpportunityAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/oportunidades/{id:D}", new { id });
        });
        opportunities.MapPut("/{id:guid}", async (ClimateCommercial service, Guid id, ClimateOpportunityInput input, CancellationToken ct) =>
        {
            await service.SaveOpportunityAsync(id, input, ct);
            return Results.NoContent();
        });
        opportunities.MapPost("/{id:guid}/situacao", async (ClimateCommercial service, Guid id, OpportunityState input, CancellationToken ct) =>
        {
            await service.SetOpportunityLostAsync(id, input.Version, input.Lost, input.Reason, ct);
            return Results.NoContent();
        });

        var quotes = app.MapGroup("/api/v1/orcamentos").RequireAuthorization();
        quotes.MapGet("", (ClimateCommercial service, string? q, string? situacao, Guid? cliente, Guid? oportunidade, int? page, CancellationToken ct) =>
            service.QuotesAsync(new(q, situacao, cliente, page ?? 1), oportunidade, ct));
        quotes.MapGet("/opcoes", async (ClimateCommercial service, CancellationToken ct) =>
        {
            var places = await service.QuotePlacesAsync(ct);
            return new { places, assets = await service.AssetsAsync(ct), parts = await service.QuotePartsAsync(ct), catalogServices = await service.QuoteServiceOptionsAsync(ct),
                technicians = await service.TechniciansAsync(ct) };
        });
        quotes.MapGet("/{id:guid}", (ClimateCommercial service, Guid id, CancellationToken ct) => service.QuoteAsync(id, ct));
        quotes.MapGet("/{id:guid}/pdf", async (ClimateCommercial service, Guid id, CancellationToken ct) =>
        {
            var pdf = await service.QuotePdfAsync(id, ct);
            return Results.File(pdf.Content, "application/pdf", pdf.Name);
        });
        quotes.MapPost("", async (ClimateCommercial service, ClimateQuoteInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveQuoteAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/orcamentos/{id:D}", new { id });
        });
        quotes.MapPut("/{id:guid}", async (ClimateCommercial service, Guid id, ClimateQuoteInput input, CancellationToken ct) =>
        {
            await service.SaveQuoteAsync(id, input, ct);
            return Results.NoContent();
        });
        quotes.MapPost("/{id:guid}/situacao", (ClimateCommercial service, Guid id, ClimateQuoteDecision input, CancellationToken ct) =>
            service.DecideAsync(id, input, ct));
        quotes.MapPost("/{id:guid}/converter", (ClimateCommercial service, Guid id, ClimateQuoteConversion input, CancellationToken ct) =>
            service.ConvertAsync(id, input, ct));
    }
}
