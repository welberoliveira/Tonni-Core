using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateSitePmocApi
{
    private sealed record ArchiveInput(int Version, bool Archived);

    internal static void MapClimateSitePmocApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + ClimateSitePmocs.Path).RequireAuthorization();
        api.MapGet("", (ClimateSitePmocs service, string? q, string? situacao, Guid? local, int? p, CancellationToken ct) =>
            service.ListAsync(q, situacao, local, p ?? 1, ct));
        api.MapGet("/responsavel-padrao", async (ClimateSitePmocs service, CancellationToken ct) =>
            Results.Ok(await service.DefaultTechnicalAsync(ct) ?? new(null, null)));
        api.MapGet("/clientes", (ClimateSitePmocs service, string? q, CancellationToken ct) => service.ClientsAsync(q, null, ct));
        api.MapGet("/locais", (ClimateSitePmocs service, Guid cliente, CancellationToken ct) => service.PlacesAsync(cliente, null, ct));
        api.MapGet("/equipamentos", (ClimateSitePmocs service, Guid cliente, Guid local, CancellationToken ct) => service.EquipmentAsync(cliente, local, ct));
        api.MapPost("/rapido/previa", (ClimateQuickPmoc service, ClimateQuickPmocInput input, CancellationToken ct) => service.PreviewAsync(input, ct));
        api.MapPost("/rapido", async (ClimateQuickPmoc service, ClimateQuickPmocConfirmation input, HttpRequest request, CancellationToken ct) =>
        {
            var saved = await service.SaveAsync(input, ct);
            return Results.Created($"{request.PathBase}/api/v1{ClimateSitePmocs.Path}/{saved.Id:D}", saved);
        });
        api.MapGet("/{id:guid}", (ClimateSitePmocs service, Guid id, int? p, CancellationToken ct) => service.ReadAsync(id, p ?? 1, ct));
        api.MapPost("", async (ClimateSitePmocs service, ClimateSitePmocInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{ClimateSitePmocs.Path}/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ClimateSitePmocs service, Guid id, ClimateSitePmocInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (ClimateSitePmocs service, Guid id, ArchiveInput input, CancellationToken ct) =>
        {
            await service.SetArchivedAsync(id, input.Version, input.Archived, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/previa", (ClimateSitePmocs service, Guid id, CancellationToken ct) => service.PreviewAsync(id, ct));
        api.MapPost("/{id:guid}/emissoes", async (ClimateSitePmocs service, Guid id, ClimateSitePmocConfirmation input, HttpRequest request, CancellationToken ct) =>
        {
            var edition = await service.IssueAsync(id, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{ClimateSitePmocs.Path}/{id:D}/emissoes/{edition:D}/pdf", new { id = edition });
        });
        api.MapGet("/{id:guid}/emissoes/{edition:guid}/pdf", async (ClimateSitePmocs service, Guid id, Guid edition, CancellationToken ct) =>
        {
            var file = await service.DownloadAsync(id, edition, ct);
            return Results.File(file.Content, "application/pdf", file.Name);
        });
        api.MapPost("/{id:guid}/emissoes/{edition:guid}/revogar", async (ClimateSitePmocs service, Guid id, Guid edition,
            ClimateSitePmocRevocation input, CancellationToken ct) =>
        {
            await service.RevokeAsync(id, edition, input, ct);
            return Results.NoContent();
        });
    }
}
