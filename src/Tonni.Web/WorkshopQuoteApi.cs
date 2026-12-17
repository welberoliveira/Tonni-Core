using Tonni.Application;

namespace Tonni.Web;

internal static class WorkshopQuoteApi
{
    private sealed record VersionInput(int Version);

    public static void MapWorkshopQuoteApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/orcamentos").RequireAuthorization();
        api.MapGet("", (WorkshopQuotes service, string? q, string? situacao, int? p, CancellationToken ct) =>
            service.ListAsync(q, situacao, p ?? 1, ct));
        api.MapGet("/consulta", (WorkshopQuotes service, [AsParameters] WorkshopCommercialQuery query, CancellationToken ct) =>
            service.DirectoryAsync(query.ToFilter(), ct));
        api.MapGet("/origens/{ordem:guid}", (WorkshopQuotes service, Guid ordem, CancellationToken ct) => service.SourceAsync(ordem, ct));
        api.MapGet("/{id:guid}", (WorkshopQuotes service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct));
        api.MapPost("", async (WorkshopQuotes service, WorkshopQuoteInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/orcamentos/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (WorkshopQuotes service, Guid id, WorkshopQuoteInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/apresentar", async (WorkshopQuotes service, Guid id, VersionInput input, CancellationToken ct) =>
        {
            await service.PresentAsync(id, input.Version, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/decisao", async (WorkshopQuotes service, Guid id, WorkshopQuoteDecision input, CancellationToken ct) =>
        {
            await service.DecideAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/pdf", async (WorkshopQuotes service, Guid id, CancellationToken ct) =>
        {
            var document = await service.DocumentAsync(id, ct);
            return Results.File(document.Content, "application/pdf", document.Name);
        });
    }
}
