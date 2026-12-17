using Tonni.Application;

namespace Tonni.Web;

internal static class SstEsocialProfilesApi
{
    private sealed record StatusInput(int Version, bool Active);

    public static void MapSstEsocialProfilesApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/config-esocial").RequireAuthorization();
        api.MapGet("", (SstEsocialProfiles profiles, string? q, string? ambiente, bool? arquivados, int? p, CancellationToken ct) =>
            profiles.ListAsync(q, ambiente, arquivados ?? false, p ?? 1, ct));
        api.MapGet("/{id:guid}", (SstEsocialProfiles profiles, Guid id, int? p, CancellationToken ct) => profiles.DetailAsync(id, p ?? 1, ct));
        api.MapPost("/previa", (SstEsocialProfiles profiles, Guid? id, EsocialProfileInput input, CancellationToken ct) => profiles.PreviewAsync(id, input, ct));
        api.MapPost("", async (SstEsocialProfiles profiles, EsocialProfileInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await profiles.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/config-esocial/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstEsocialProfiles profiles, Guid id, EsocialProfileInput input, CancellationToken ct) =>
        {
            await profiles.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/conferencias", async (SstEsocialProfiles profiles, Guid id, EsocialProfileCheckInput input, CancellationToken ct) =>
            Results.Accepted(value: new { id = await profiles.QueueCheckAsync(id, input, ct) }));
        api.MapPost("/{id:guid}/situacao", async (SstEsocialProfiles profiles, Guid id, StatusInput input, CancellationToken ct) =>
        {
            await profiles.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
    }
}
