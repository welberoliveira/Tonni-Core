using Tonni.Application;

namespace Tonni.Web;

internal static class PestCommissionApi
{
    private sealed record PreviewInput(string? Month, string? Person);
    private sealed record ConfirmInput(string? Token);
    private sealed record ReopenInput(int Version, string? Reason);

    public static void MapPestCommissionApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + PestCommissionClosings.Path).RequireAuthorization();
        api.MapGet("", (PestCommissionClosings service, string? mes, string? q, string? pessoa, string? situacao, CancellationToken ct) =>
            service.DashboardAsync(new(mes, q, pessoa, situacao), false, ct));
        api.MapGet("/exportar", async (PestCommissionClosings service, string? mes, string? q, string? pessoa, string? situacao, CancellationToken ct) =>
        {
            var file = PestCommissionExport.File(await service.DashboardAsync(new(mes, q, pessoa, situacao), true, ct));
            return Results.File(file.FileContents, file.ContentType, file.FileDownloadName);
        });
        api.MapGet("/{id:guid}", (PestCommissionClosings service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct));
        api.MapPost("/previa", (PestCommissionClosings service, PreviewInput input, CancellationToken ct) =>
            service.PreviewAsync(input.Month, input.Person, ct));
        api.MapPost("", async (PestCommissionClosings service, ConfirmInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.ConfirmAsync(input.Token, ct);
            return Results.Created($"{request.PathBase}/api/v1{PestCommissionClosings.Path}/{id:D}", new { id });
        });
        api.MapPost("/{id:guid}/pagamentos", async (PestCommissionClosings service, Guid id, PestCommissionPayoutInput input, CancellationToken ct) =>
            Results.Ok(new { id = await service.PayoutAsync(id, input, ct) }));
        api.MapPost("/{id:guid}/reabrir", async (PestCommissionClosings service, Guid id, ReopenInput input, CancellationToken ct) =>
        {
            await service.ReopenAsync(id, input.Version, input.Reason, ct);
            return Results.NoContent();
        });
    }
}
