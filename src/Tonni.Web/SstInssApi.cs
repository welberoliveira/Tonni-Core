using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstInssApi
{
    internal sealed class Filters
    {
        [FromQuery(Name = "grupo")] public string? EmployerGroup { get; init; }
        [FromQuery(Name = "empregador")] public Guid? Employer { get; init; }
        [FromQuery(Name = "pai")] public Guid? Establishment { get; init; }
        [FromQuery(Name = "trabalhador")] public Guid? Worker { get; init; }
        [FromQuery(Name = "especie")] public string? Kind { get; init; }
        [FromQuery(Name = "de")] public DateOnly? From { get; init; }
        [FromQuery(Name = "ate")] public DateOnly? To { get; init; }
        [FromQuery(Name = "arquivados")] public bool? Archived { get; init; }
        [FromQuery(Name = "q")] public string? Search { get; init; }
        [FromQuery(Name = "p")] public int? Page { get; init; }

        public SstInssFilter Input() => new(EmployerGroup, Employer, Establishment, Worker, Kind, From, To, Archived == true, Search);
    }

    public static void MapSstInssApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/beneficios-inss").RequireAuthorization();
        api.MapGet("", (SstInssBenefits service, HttpResponse response, [AsParameters] Filters filter, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.ListAsync(filter.Input(), filter.Page ?? 1, ct);
        });
        api.MapGet("/{id:guid}", (SstInssBenefits service, HttpResponse response, Guid id, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.ReadAsync(id, ct);
        });
        api.MapGet("/{id:guid}/edicao", (SstInssBenefits service, HttpResponse response, Guid id, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.EditAsync(id, ct);
        });
        api.MapPost("", async (SstInssBenefits service, HttpRequest request, SstInssInput input, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/beneficios-inss/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstInssBenefits service, Guid id, SstInssInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (SstInssBenefits service, Guid id, SstInssStatusInput input, CancellationToken ct) =>
        {
            await service.ChangeStatusAsync(id, input, ct);
            return Results.NoContent();
        });
    }
}
