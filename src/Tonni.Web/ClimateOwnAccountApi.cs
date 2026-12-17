using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateOwnAccountApi
{
    private sealed record CancellationInput(int Version);

    internal static void MapClimateOwnAccountApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + ClimateOwnAccounts.Path).RequireAuthorization();
        api.MapGet("", (ClimateOwnAccounts service, string? aba, string? q, int? p, CancellationToken ct) =>
            service.ListAsync(aba, q, p ?? 1, ct));
        api.MapGet("/{id:guid}", (ClimateOwnAccounts service, Guid id, CancellationToken ct) => service.GetAsync(id, ct));
        api.MapPost("", async (ClimateOwnAccounts service, ProductSession session, IWebHostEnvironment environment, HttpRequest request,
            ClimateOwnAccountInput input, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, session.PublicOrigin, environment.IsDevelopment(), ct);
            return Results.Created($"{request.PathBase}/api/v1{ClimateOwnAccounts.Path}/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ClimateOwnAccounts service, ProductSession session, IWebHostEnvironment environment,
            Guid id, ClimateOwnAccountInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, session.PublicOrigin, environment.IsDevelopment(), ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/cancelar", async (ClimateOwnAccounts service, Guid id, CancellationInput input, CancellationToken ct) =>
        {
            await service.CancelAsync(id, input.Version, ct);
            return Results.NoContent();
        });
    }
}
