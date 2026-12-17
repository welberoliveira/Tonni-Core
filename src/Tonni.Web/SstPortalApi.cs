using Tonni.Application;

namespace Tonni.Web;

internal static class SstPortalApi
{
    private sealed record VersionInput(int Version);
    private sealed record ArchiveInput(int Version, bool Archived);
    private sealed record PracticeInput(int Version, string? Note);
    private sealed record RenewInput(int Version, int Days);

    public static void MapSstPortalApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + SstPortal.Path).RequireAuthorization();
        api.MapGet("", (SstPortal portal, string? q, bool? arquivados, int? p, CancellationToken ct) =>
            portal.CoursesAsync(q, arquivados ?? false, p ?? 1, ct));
        api.MapGet("/painel", (SstPortal portal, CancellationToken ct) => portal.TotalsAsync(ct));
        api.MapGet("/{id:guid}", (SstPortal portal, Guid id, CancellationToken ct) => portal.DraftAsync(id, ct));
        api.MapPost("", async (SstPortal portal, SstPortalCourseInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await portal.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{SstPortal.Path}/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstPortal portal, Guid id, SstPortalCourseInput input, CancellationToken ct) =>
        {
            await portal.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/publicar", async (SstPortal portal, Guid id, VersionInput input, CancellationToken ct) =>
        {
            await portal.PublishAsync(id, input.Version, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/arquivar", async (SstPortal portal, Guid id, ArchiveInput input, CancellationToken ct) =>
        {
            await portal.ArchiveAsync(id, input.Version, input.Archived, ct);
            return Results.NoContent();
        });
        api.MapGet("/matriculas", (SstPortal portal, string? q, string? situacao, Guid? curso, int? p, CancellationToken ct) =>
            portal.EnrollmentsAsync(q, situacao, curso, p ?? 1, ct));
        api.MapGet("/matriculas/{id:guid}", (SstPortal portal, Guid id, CancellationToken ct) => portal.EnrollmentAsync(id, ct));
        api.MapPost("/matriculas", async (SstPortal portal, SstPortalEnrollInput input, HttpRequest request, CancellationToken ct) =>
        {
            var result = await portal.EnrollAsync(input, ct);
            return Results.Created($"{request.PathBase}/api/v1{SstPortal.Path}/matriculas/{result.Id:D}", result);
        });
        api.MapPost("/matriculas/{id:guid}/renovar", (SstPortal portal, Guid id, RenewInput input, CancellationToken ct) =>
            portal.ReissueAsync(id, input.Version, input.Days, ct));
        api.MapPost("/matriculas/{id:guid}/pratica", async (SstPortal portal, Guid id, PracticeInput input, CancellationToken ct) =>
        {
            await portal.PracticeAsync(id, input.Version, input.Note, ct);
            return Results.NoContent();
        });
        api.MapPost("/matriculas/{id:guid}/cancelar", async (SstPortal portal, Guid id, VersionInput input, CancellationToken ct) =>
        {
            await portal.CancelAsync(id, input.Version, ct);
            return Results.NoContent();
        });
    }
}
