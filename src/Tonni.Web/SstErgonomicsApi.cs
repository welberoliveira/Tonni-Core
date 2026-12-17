using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstErgonomicsApi
{
    internal static void MapSstErgonomicsApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/ergonomia").RequireAuthorization();
        api.MapGet("", (SstErgonomics service, [AsParameters] Filters filters, CancellationToken ct) => service.ListAsync(filters.ToFilter(), filters.P ?? 1, ct));
        api.MapGet("/relatorio", async (SstErgonomics service, [AsParameters] Filters filters, CancellationToken ct) =>
            File(await service.DashboardPdfAsync(filters.ToFilter(), ct)));
        api.MapGet("/{id:guid}", (SstErgonomics service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct));
        api.MapGet("/{id:guid}/previa", (SstErgonomics service, Guid id, CancellationToken ct) => service.PreviewAsync(id, ct));
        api.MapGet("/{id:guid}/arquivo", async (SstErgonomics service, Guid id, int? revisao, bool? word, string? fingerprint, CancellationToken ct) =>
            File(await service.ExportAsync(id, revisao, word == true, ct, fingerprint)));
        api.MapPost("", async (SstErgonomics service, HttpRequest request, CancellationToken ct) =>
        {
            var id = await SaveAsync(service, request, null, ct);
            return Results.Created($"{request.PathBase}/api/v1/ergonomia/{id:D}", new { id });
        }).Accepts<SstErgonomicInput>("application/json", "multipart/form-data");
        api.MapPut("/{id:guid}", async (SstErgonomics service, Guid id, HttpRequest request, CancellationToken ct) =>
        {
            await SaveAsync(service, request, id, ct);
            return Results.NoContent();
        }).Accepts<SstErgonomicInput>("application/json", "multipart/form-data");
        api.MapPost("/{id:guid}/revisoes", async (SstErgonomics service, Guid id, SstErgonomicPublication input, CancellationToken ct) =>
            Results.Ok(new { id = await service.PublishAsync(id, input, ct) }));
        api.MapPost("/{id:guid}/revisoes/{revisao:int}/arquivo-digital", async (SstErgonomics service, Guid id, int revisao, CancellationToken ct) =>
            Results.Ok(new { arquivo = await service.RegisterArchiveAsync(id, revisao, ct) }));
        api.MapPost("/{id:guid}/riscos", async (SstErgonomics service, Guid id, SstErgonomicRiskAction input, CancellationToken ct) =>
            Results.Ok(new { risco = await service.LinkRiskAsync(id, input, ct) }));
        api.MapPost("/{id:guid}/situacao", async (SstErgonomics service, Guid id, StatusInput input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
    }

    private static Task<Guid> SaveAsync(SstErgonomics service, HttpRequest request, Guid? id, CancellationToken ct)
    {
        service.Require();
        return SstDocumentUpload.SaveAsync<SstErgonomicInput>(request, "da avaliação", true, (input, cover, token) => service.SaveAsync(id, input, cover, token), ct);
    }

    private static IResult File(SstPreventionFile value) => Results.File(value.Content, value.MediaType, value.Name);
    private sealed record StatusInput(int Version, bool Active);

    private sealed record Filters([FromQuery(Name = "q")] string? Q, int? P, Guid? Empregador, Guid? Estabelecimento, Guid? Ghe,
        string? Tipo, string? Situacao, DateOnly? De, DateOnly? Ate)
    {
        public SstErgonomicFilter ToFilter() => new(Q, Empregador, Estabelecimento, Ghe, Tipo, Situacao, De, Ate);
    }
}
