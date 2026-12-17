using Tonni.Application;

namespace Tonni.Web;

internal static class ExtinguisherBoardApi
{
    public static void MapExtinguisherBoardApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/ordens").RequireAuthorization();
        api.MapGet("/quadro", (ExtinguisherBoard board, string? visao, string? q, Guid? tecnico, DateOnly? inicio, DateOnly? fim,
            string? coluna, int? p, CancellationToken ct) => board.ReadAsync(new(visao, q, tecnico, inicio, fim, coluna, p ?? 1), ct));
        api.MapGet("/{id:guid}/tentativas-agenda", (ExtinguisherBoard board, Guid id, CancellationToken ct) => board.HistoryAsync(id, ct));
        api.MapPost("/{id:guid}/tentativas-agenda", async (ExtinguisherBoard board, Guid id, ExtinguisherAttemptInput input,
            HttpRequest request, CancellationToken ct) =>
        {
            var attempt = await board.AddAttemptAsync(id, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/ordens/{id:D}/tentativas-agenda", new { id = attempt });
        });
    }
}
