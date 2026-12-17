using Tonni.Application;

namespace Tonni.Web;

internal static class PestEquipmentApi
{
    public static void MapPestEquipmentApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/equipamentos").RequireAuthorization();
        api.MapGet("", (PestEquipmentService service, string? q, string? tipo, string? situacao, Guid? responsavel, int? page, CancellationToken ct) =>
            service.ListAsync(q, tipo, situacao, responsavel, page ?? 1, ct));
        api.MapGet("/{id:guid}", (PestEquipmentService service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct));
        api.MapPost("", async (PestEquipmentService service, PestEquipmentInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/equipamentos/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (PestEquipmentService service, Guid id, PestEquipmentInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (PestEquipmentService service, Guid id, PestActivation input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/revisoes", async (PestEquipmentService service, Guid id, PestEquipmentReviewInput input, CancellationToken ct) =>
            Results.Ok(new { id = await service.ReviewAsync(id, input, ct) }));
        api.MapGet("/ordem/{id:guid}", (PestEquipmentService service, Guid id, string? q, CancellationToken ct) => service.OrderAsync(id, q, ct));
        api.MapPost("/ordem/{id:guid}/retiradas", async (PestEquipmentService service, Guid id, PestEquipmentIssueInput input, CancellationToken ct) =>
            Results.Ok(new { id = await service.IssueAsync(id, input, ct) }));
        api.MapPost("/ordem/{id:guid}/retiradas/{use:guid}/devolver", async (PestEquipmentService service, Guid id, Guid use,
            PestEquipmentReturnInput input, CancellationToken ct) =>
        {
            await service.ReturnAsync(id, use, input, ct);
            return Results.NoContent();
        });
    }
}
