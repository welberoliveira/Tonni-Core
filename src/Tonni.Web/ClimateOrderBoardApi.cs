using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateOrderBoardApi
{
    private sealed record ArrivalInput(int Version);

    internal static void MapClimateOrderBoardApi(this WebApplication app)
    {
        var board = app.MapGroup("/api/v1" + ClimateOrderBoard.Path).RequireAuthorization();
        board.MapGet("", (ClimateOrderBoard service, string? q, Guid? tecnico, DateOnly? inicio, DateOnly? fim, int? abertas,
            int? agendadas, int? atendimento, int? pecas, int? concluidas, CancellationToken ct) =>
            service.ReadAsync(new(q, tecnico, inicio, fim, abertas ?? 1, agendadas ?? 1, atendimento ?? 1, pecas ?? 1, concluidas ?? 1), ct));

        var directory = app.MapGroup("/api/v1/ordens/carteira").RequireAuthorization();
        directory.MapGet("", async (ClimateOrderDirectory service, ClimateOrderDirectorySettings settings, string? q, string? situacao,
            Guid? cliente, Guid? tecnico, int? p, int? tamanho, string? prazo, CancellationToken ct) =>
        {
            var size = tamanho ?? (await settings.ReadAsync(ct)).PageSize;
            return await service.ReadAsync(new(q, situacao, cliente, tecnico, p ?? 1, size, prazo), ct);
        });
        directory.MapGet("/preferencias", (ClimateOrderDirectorySettings settings, HttpContext http, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return settings.ReadAsync(ct);
        });
        directory.MapPut("/preferencias", async (ClimateOrderDirectorySettings settings, ClimateOrderDirectoryPreferenceInput input,
            CancellationToken ct) =>
        {
            await settings.SaveAsync(input, ct);
            return Results.NoContent();
        });

        app.MapPut("/api/v1/ordens/{id:guid}/atribuicao", async (WorkService work, Guid id, ClimateOrderAssignment input, CancellationToken ct) =>
        {
            await work.AssignClimateOrderAsync(id, input, ct);
            return Results.NoContent();
        }).RequireAuthorization();

        app.MapPost("/api/v1/ordens/{id:guid}/chegada", async (WorkService work, Guid id, ArrivalInput input, CancellationToken ct) =>
            new { arrivedAt = await work.RecordClimateArrivalAsync(id, input.Version, ct) }).RequireAuthorization();

        var parts = app.MapGroup("/api/v1/ordens/{id:guid}/pecas").RequireAuthorization();
        parts.MapGet("", (ClimateOrderParts service, Guid id, int? p, CancellationToken ct) => service.ReadAsync(id, p ?? 1, ct));
        parts.MapGet("/estoque", (ClimateOrderParts service, Guid id, string? q, int? p, CancellationToken ct) =>
            service.OptionsAsync(id, q, p ?? 1, ct));
        parts.MapPost("", async (ClimateOrderParts service, Guid id, ClimateOrderPartInput input, HttpRequest request, CancellationToken ct) =>
        {
            var need = await service.OpenAsync(id, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/ordens/{id:D}/pecas", new { id = need });
        });
        parts.MapPost("/{need:guid}/resolver", async (ClimateOrderParts service, Guid id, Guid need, ClimateOrderPartDecision input, CancellationToken ct) =>
        {
            await service.CloseAsync(id, need, input, ct);
            return Results.NoContent();
        });
    }
}
