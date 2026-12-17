using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstAgendaApi
{
    internal sealed class Filters
    {
        [FromQuery(Name = "pai")] public Guid? Site { get; init; }
        [FromQuery(Name = "empregador")] public Guid? Employer { get; init; }
        [FromQuery(Name = "ghe")] public Guid? Group { get; init; }
        [FromQuery(Name = "responsavel")] public Guid? Responsible { get; init; }
        [FromQuery(Name = "tipo")] public string? Kind { get; init; }
        [FromQuery(Name = "q")] public string? Search { get; init; }
        [FromQuery(Name = "de")] public DateOnly? From { get; init; }
        [FromQuery(Name = "ate")] public DateOnly? To { get; init; }
        [FromQuery(Name = "situacao")] public string? Status { get; init; }
        [FromQuery(Name = "minha")] public bool? Mine { get; init; }
        [FromQuery(Name = "page")] public int? Page { get; init; }
        public SstAgendaFilter ToFilter() => new(Site, Employer, Group, Responsible, Kind, Search, From, To, Status, Mine ?? false);
    }
    public static void MapSstAgendaApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/agenda").RequireAuthorization();
        api.MapGet("", (SstAgenda service, [AsParameters] Filters filters, CancellationToken ct) =>
            service.ListAsync(filters.ToFilter(), false, filters.Page ?? 1, ct));
        api.MapGet("/calendario", (SstAgenda service, [AsParameters] Filters filters, CancellationToken ct) =>
            service.CalendarAsync(filters.ToFilter(), ct));
        api.MapGet("/obrigacoes", (SstAgenda service, [AsParameters] Filters filters, [FromQuery(Name = "por-pagina")] int? perPage, CancellationToken ct) =>
            service.ObligationsAsync(filters.ToFilter(), filters.Page ?? 1, perPage ?? SstAgenda.PageSize, ct));
        api.MapPost("/obrigacoes/situacao", async (SstAgenda service, SstObligationChange input, CancellationToken ct) =>
        {
            await service.DismissAsync(input, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}", (SstAgenda service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        api.MapPost("", async (SstAgenda service, SstAgendaInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/agenda/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstAgenda service, Guid id, SstAgendaInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (SstAgenda service, Guid id, SstAgendaTransition input, CancellationToken ct) =>
        {
            await service.ChangeAsync(id, input, ct);
            return Results.NoContent();
        });
    }
}
