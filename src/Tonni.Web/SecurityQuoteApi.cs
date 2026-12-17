using Tonni.Application;

namespace Tonni.Web;

internal static class SecurityQuoteApi
{
    public static void MapSecurityQuoteApi(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/orcamentos").RequireAuthorization();
        group.MapGet("", (SecurityQuotes quotes, string? q, Guid? unidade, string? situacao, int? p, CancellationToken ct) =>
            quotes.ListAsync(q, unidade, situacao, p ?? 1, ct));
        group.MapGet("/opcoes", (SecurityQuotes quotes, Guid? unidade, CancellationToken ct) => quotes.ChoicesAsync(unidade, ct));
        group.MapGet("/{id:guid}", (SecurityQuotes quotes, Guid id, CancellationToken ct) => quotes.GetAsync(id, ct));
        group.MapPost("", async (SecurityQuotes quotes, SecurityQuoteInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await quotes.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/orcamentos/{id:D}", new { id });
        });
        group.MapPut("/{id:guid}", async (SecurityQuotes quotes, Guid id, SecurityQuoteInput input, CancellationToken ct) =>
        {
            await quotes.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        group.MapPost("/{id:guid}/decisao", async (SecurityQuotes quotes, Guid id, SecurityQuoteDecision input, CancellationToken ct) =>
        {
            await quotes.DecideAsync(id, input, ct);
            return Results.NoContent();
        });
        group.MapPost("/{id:guid}/ordem/previa", (SecurityQuotes quotes, Guid id, SecurityQuoteConversion input, CancellationToken ct) =>
            quotes.PreviewConversionAsync(id, input, ct));
        group.MapPost("/{id:guid}/ordem", async (SecurityQuotes quotes, Guid id, SecurityQuoteConversion input, CancellationToken ct) =>
            Results.Ok(new { id = await quotes.ConvertAsync(id, input, ct) }));
        group.MapGet("/{id:guid}/pdf", async (SecurityQuotes quotes, Guid id, CancellationToken ct) =>
        {
            var document = await quotes.PdfAsync(id, ct);
            return Results.File(document.Bytes, "application/pdf", document.Name);
        });
    }
}
