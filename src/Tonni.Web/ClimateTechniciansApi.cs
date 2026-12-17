using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateTechniciansApi
{
    public static void MapClimateTechniciansApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + ClimateTechnicians.Path).RequireAuthorization();
        api.MapGet("", (ClimateTechnicians service, string? q, string? situacao, int? p, int? tamanho, CancellationToken ct) =>
            service.DirectoryAsync(q, situacao, p ?? 1, tamanho ?? 30, ct));
        api.MapGet("/{id:guid}", (ClimateTechnicians service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        api.MapPost("", async (HttpRequest request, ClimateTechnicians service, ClimateTechnicianInput input, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{ClimateTechnicians.Path}/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ClimateTechnicians service, Guid id, ClimateTechnicianInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
    }
}
