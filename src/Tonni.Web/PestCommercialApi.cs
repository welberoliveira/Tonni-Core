using Tonni.Application;

namespace Tonni.Web;

internal static class PestCommercialApi
{
    public static void MapPestCommercialApi(this WebApplication app)
    {
        var opportunities = app.MapGroup("/api/v1/oportunidades").RequireAuthorization();
        opportunities.MapGet("/vendedores", (PestCommercial service, CancellationToken ct) => service.SellersAsync(null, null, ct));
        opportunities.MapGet("", async (PestCommercial service, string? q, string? situacao, string? origem, int? page, CancellationToken ct) =>
        {
            var rows = await service.OpportunitiesAsync(q, situacao, origem, page ?? 1, ct);
            return new { items = rows.Take(PestCommercial.PageSize), hasNext = rows.Length > PestCommercial.PageSize };
        });
        opportunities.MapGet("/{id:guid}", (PestCommercial service, Guid id, CancellationToken ct) => service.OpportunityAsync(id, ct));
        opportunities.MapPost("", async (PestCommercial service, PestOpportunityInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveOpportunityAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/oportunidades/{id:D}", new { id });
        });
        opportunities.MapPut("/{id:guid}", async (PestCommercial service, Guid id, PestOpportunityInput input, CancellationToken ct) =>
        {
            await service.SaveOpportunityAsync(id, input, ct);
            return Results.NoContent();
        });
        opportunities.MapPost("/{id:guid}/situacao", async (PestCommercial service, Guid id, bool perdida, PestCommercialDecision input, CancellationToken ct) =>
        {
            await service.SetOpportunityLostAsync(id, perdida, input, ct);
            return Results.NoContent();
        });

        var conversations = opportunities.MapGroup("/{id:guid}/conversas");
        conversations.MapGet("", (PestCommercial service, Guid id, bool? arquivadas, int? page, CancellationToken ct) =>
            service.ConversationsAsync(id, arquivadas == true, page ?? 1, ct));
        conversations.MapGet("/{conversa:guid}", (PestCommercial service, Guid id, Guid conversa, CancellationToken ct) =>
            service.ConversationAsync(id, conversa, ct));
        conversations.MapPost("", async (PestCommercial service, Guid id, PestConversationInput input, HttpRequest request, CancellationToken ct) =>
        {
            var conversation = await service.SaveConversationAsync(id, null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/oportunidades/{id:D}/conversas/{conversation:D}", new { id = conversation });
        });
        conversations.MapPut("/{conversa:guid}", async (PestCommercial service, Guid id, Guid conversa, PestConversationInput input, CancellationToken ct) =>
        {
            await service.SaveConversationAsync(id, conversa, input, ct);
            return Results.NoContent();
        });
        conversations.MapPost("/{conversa:guid}/situacao", async (PestCommercial service, Guid id, Guid conversa, bool arquivada,
            int version, CancellationToken ct) =>
        {
            await service.SetConversationArchivedAsync(id, conversa, arquivada, version, ct);
            return Results.NoContent();
        });

        var quotes = app.MapGroup("/api/v1/orcamentos").RequireAuthorization();
        quotes.MapGet("", async (PestCommercial service, string? q, string? situacao, Guid? oportunidade, int? page, CancellationToken ct) =>
        {
            var rows = await service.QuotesAsync(q, situacao, oportunidade, page ?? 1, ct);
            return new { items = rows.Take(PestCommercial.PageSize), hasNext = rows.Length > PestCommercial.PageSize };
        });
        quotes.MapGet("/{id:guid}", (PestCommercial service, Guid id, CancellationToken ct) => service.QuoteAsync(id, ct));
        quotes.MapPost("", async (PestCommercial service, PestQuoteInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveQuoteAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/orcamentos/{id:D}", new { id });
        });
        quotes.MapPut("/{id:guid}", async (PestCommercial service, Guid id, PestQuoteInput input, CancellationToken ct) =>
        {
            await service.SaveQuoteAsync(id, input, ct);
            return Results.NoContent();
        });
        quotes.MapGet("/{id:guid}/pdf", async (PestCommercial service, Guid id, CancellationToken ct) =>
        {
            var pdf = await service.QuotePdfAsync(id, ct);
            return Results.File(pdf.Bytes, "application/pdf", pdf.Name);
        });
        quotes.MapPost("/{id:guid}/decisao", async (PestCommercial service, Guid id, string situacao, PestCommercialDecision input, CancellationToken ct) =>
        {
            await service.DecideQuoteAsync(id, situacao, input, ct);
            return Results.NoContent();
        });
        quotes.MapPost("/{id:guid}/previa-conversao", (PestCommercial service, Guid id, PestConversionInput input, CancellationToken ct) =>
            service.PreviewConversionAsync(id, input, ct));
        quotes.MapPost("/{id:guid}/converter", async (PestCommercial service, Guid id, PestConversionInput input, CancellationToken ct) =>
            Results.Ok(new { order = await service.ConvertAsync(id, input, ct) }));
    }
}
