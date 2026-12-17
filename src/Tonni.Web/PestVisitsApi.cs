using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web;

internal static class PestVisitsApi
{
    internal sealed class Filters
    {
        [FromQuery(Name = "q")] public string? Search { get; init; }
        [FromQuery(Name = "ordem")] public Guid? Order { get; init; }
        [FromQuery(Name = "tecnico")] public Guid? Technician { get; init; }
        [FromQuery(Name = "situacao")] public string? State { get; init; }
        [FromQuery(Name = "de")] public DateOnly? From { get; init; }
        [FromQuery(Name = "ate")] public DateOnly? To { get; init; }
        [FromQuery(Name = "retornos")] public bool? Returns { get; init; }
        [FromQuery(Name = "page")] public int? Page { get; init; }
    }

    public static void MapPestVisitsApi(this WebApplication app)
    {
        var routes = app.MapGroup("/api/v1/visitas").RequireAuthorization();
        routes.MapGet("", (PestVisits visits, [AsParameters] Filters filter, CancellationToken ct) => visits.ListAsync(
            new(filter.Search, filter.Order, filter.Technician, filter.State, filter.From, filter.To, filter.Returns == true), filter.Page ?? 1, ct));
        routes.MapGet("/{id:guid}", (PestVisits visits, Guid id, CancellationToken ct) => visits.DetailAsync(id, ct));
        routes.MapGet("/origem/{ordem:guid}", (PestVisits visits, Guid ordem, CancellationToken ct) => visits.SourceAsync(ordem, ct));
        routes.MapPost("", async (PestVisits visits, PestVisitInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await visits.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/visitas/{id:D}", new { id });
        });
        routes.MapPut("/{id:guid}", async (PestVisits visits, Guid id, PestVisitInput input, CancellationToken ct) =>
        {
            await visits.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        routes.MapPost("/{id:guid}/cancelar", async (PestVisits visits, Guid id, PestVisitChange input, CancellationToken ct) =>
        {
            await visits.ChangeAsync(id, input, true, ct);
            return Results.NoContent();
        });
        routes.MapPost("/{id:guid}/concluir", async (PestVisits visits, Guid id, PestVisitChange input, CancellationToken ct) =>
        {
            await visits.ChangeAsync(id, input, false, ct);
            return Results.NoContent();
        });
        routes.MapPost("/{id:guid}/area", async (PestVisits visits, Guid id, PestVisitChange input, CancellationToken ct) =>
        {
            await visits.SetTreatedAreaAsync(id, input.Version, input.TreatedArea, ct);
            return Results.NoContent();
        });
    }
}
