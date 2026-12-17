using Tonni.Application;

namespace Tonni.Web;

internal static class RentalCommercialApi
{
    private sealed record RatePreview(RentalRateInput Rate, int Days);
    private sealed record RateStatus(int Version, bool Active);
    private sealed record QuoteConversion(int Version);

    internal static void MapRentalCommercialApi(this WebApplication app)
    {
        var rates = app.MapGroup("/api/v1/tabela-precos").RequireAuthorization();
        rates.MapGet("", (RentalPricing pricing, Guid? equipamento, string? q, bool? arquivados, int? p, CancellationToken ct) =>
            pricing.ListAsync(equipamento, q, arquivados ?? false, p ?? 1, ct));
        rates.MapGet("/{id:guid}", (RentalPricing pricing, Guid id, CancellationToken ct) => pricing.ReadAsync(id, ct));
        rates.MapPost("/previa", (RentalPricing pricing, RatePreview input, CancellationToken ct) => pricing.PreviewAsync(input.Rate, input.Days, ct));
        rates.MapPost("", async (RentalPricing pricing, RentalRateInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await pricing.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/tabela-precos/{id:D}", new { id });
        });
        rates.MapPut("/{id:guid}", async (RentalPricing pricing, Guid id, RentalRateInput input, CancellationToken ct) =>
        {
            await pricing.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        rates.MapPost("/{id:guid}/situacao", async (RentalPricing pricing, Guid id, RateStatus input, CancellationToken ct) =>
        {
            await pricing.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });

        var opening = app.MapGroup("/api/v1/locacoes/abertura").RequireAuthorization();
        opening.MapPost("/previa", (RentalOpening service, RentalOpeningInput input, CancellationToken ct) => service.PreviewAsync(input, ct));
        opening.MapPost("", async (RentalOpening service, RentalOpeningInput input, HttpRequest request, CancellationToken ct) =>
        {
            var result = await service.CreateAsync(input, ct);
            return Results.Created($"{request.PathBase}/api/v1/ordens/{result.Order:D}", result);
        });

        var quotes = app.MapGroup("/api/v1/orcamentos").RequireAuthorization();
        quotes.MapGet("", (RentalQuotes service, string? q, string? situacao, int? p, CancellationToken ct) => service.ListAsync(q, situacao, p ?? 1, ct));
        quotes.MapGet("/{id:guid}", (RentalQuotes service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        quotes.MapGet("/{id:guid}/pdf", async (RentalQuotes service, Guid id, CancellationToken ct) =>
            Results.File(await service.PdfAsync(id, ct), "application/pdf", "orcamento-de-locacao.pdf"));
        quotes.MapPost("/previa", (RentalQuotes service, RentalQuoteInput input, CancellationToken ct) => service.PreviewAsync(null, input, ct));
        quotes.MapPost("/{id:guid}/previa", (RentalQuotes service, Guid id, RentalQuoteInput input, CancellationToken ct) => service.PreviewAsync(id, input, ct));
        quotes.MapPost("", async (RentalQuotes service, RentalQuoteInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/orcamentos/{id:D}", new { id });
        });
        quotes.MapPut("/{id:guid}", async (RentalQuotes service, Guid id, RentalQuoteInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        quotes.MapPost("/{id:guid}/situacao", async (RentalQuotes service, Guid id, RentalQuoteDecision input, CancellationToken ct) =>
        {
            await service.ChangeAsync(id, input, ct);
            return Results.NoContent();
        });
        quotes.MapGet("/{id:guid}/conversao", (RentalQuotes service, Guid id, CancellationToken ct) => service.PreviewConversionAsync(id, ct));
        quotes.MapPost("/{id:guid}/conversao", (RentalQuotes service, Guid id, QuoteConversion input, CancellationToken ct) => service.ConvertAsync(id, input.Version, ct));
    }
}
