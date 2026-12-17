using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstTrainingApi
{
    internal sealed class Filters
    {
        [FromQuery(Name = "pai")] public Guid? Site { get; init; }
        [FromQuery(Name = "trabalhador")] public Guid? Worker { get; init; }
        [FromQuery(Name = "q")] public string? Search { get; init; }
        [FromQuery(Name = "situacao")] public string? Status { get; init; }
        [FromQuery(Name = "de")] public DateOnly? From { get; init; }
        [FromQuery(Name = "ate")] public DateOnly? To { get; init; }
        [FromQuery(Name = "solicitacoes")] public bool? Requests { get; init; }
        [FromQuery(Name = "page")] public int? Page { get; init; }
        public SstTrainingFilter ToFilter() => new(Site, Worker, Search, Status, From, To, Requests ?? false);
    }
    private sealed record CatalogStatus(int Version, bool Active);

    public static void MapSstTrainingApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/treinamentos").RequireAuthorization();
        api.MapGet("", (SstTrainings service, [AsParameters] Filters query, CancellationToken ct) =>
            service.ListAsync(query.ToFilter(), query.Page ?? 1, ct));
        api.MapGet("/painel", (SstTrainings service, [AsParameters] Filters query, CancellationToken ct) => service.TotalsAsync(query.ToFilter(), ct));
        api.MapGet("/calendario", (SstTrainings service, [AsParameters] Filters query, CancellationToken ct) =>
        {
            var day = query.From ?? SstTrainings.Today;
            return service.CalendarAsync(query.ToFilter(), new DateOnly(day.Year, day.Month, 1), ct);
        });
        api.MapGet("/pessoas", (SstTrainings service, [AsParameters] Filters query, CancellationToken ct) =>
            service.PeopleAsync(query.ToFilter(), query.Page ?? 1, ct));
        api.MapGet("/instrutores", (SstTrainings service, Guid estabelecimento, Guid? modelo, DateOnly? dia, CancellationToken ct) =>
            service.AvailableInstructorsAsync(estabelecimento, modelo, dia, ct));
        api.MapGet("/{id:guid}", (SstTrainings service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        api.MapPost("", (SstTrainings service, SstTrainingInput input, HttpRequest request, CancellationToken ct) =>
            CreateAsync(service, SstTrainingMode.New, input, request, ct));
        api.MapPost("/solicitacoes", (SstTrainings service, SstTrainingInput input, HttpRequest request, CancellationToken ct) =>
            CreateAsync(service, SstTrainingMode.Request, input, request, ct));
        api.MapPut("/{id:guid}", async (SstTrainings service, Guid id, SstTrainingInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, SstTrainingMode.Edit, input, null, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/programar", async (SstTrainings service, Guid id, SstTrainingInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, SstTrainingMode.Schedule, input, null, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/presenca", async (SstTrainings service, Guid id, SstTrainingAttendance input, CancellationToken ct) =>
        {
            await service.CompleteAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/cancelar", async (SstTrainings service, Guid id, SstTrainingCancel input, CancellationToken ct) =>
        {
            await service.CancelAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/arquivos", async (SstTrainings service, Guid id, int version, Guid? operation, HttpRequest request, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) throw new InvalidData("Envie um arquivo em formulário.");
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1 || form.Files.GetFile("arquivo") is not { } file) throw new InvalidData("Selecione um PDF.");
            var selected = await service.ReadAsync(id, ct);
            await using var stream = file.OpenReadStream();
            await service.SaveAsync(id, SstTrainingMode.Edit, selected.ToInput() with { Version = version, Operation = operation },
                new Upload(file.FileName, stream, file.Length), ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/arquivos/{file:guid}", async (SstTrainings service, Guid id, Guid file, CancellationToken ct) =>
            Download(await service.FileAsync(id, file, ct)));
        api.MapGet("/{id:guid}/certificados/{worker:guid}", async (SstTrainings service, Guid id, Guid worker, CancellationToken ct) =>
            Download(await service.CertificateAsync(id, worker, ct)));
        MapCatalog(api.MapGroup("/catalogo"));
        var passes = api.MapGroup("/solicitacoes/codigos");
        passes.MapGet("", (SstTrainingRequestPortal portal, Guid? pai, int? page, CancellationToken ct) => portal.ListAsync(pai, page ?? 1, ct));
        passes.MapGet("/{id:guid}", (SstTrainingRequestPortal portal, Guid id, CancellationToken ct) => portal.DetailAsync(id, ct));
        passes.MapPost("", async (SstTrainingRequestPortal portal, SstTrainingPassInput input, HttpRequest request, CancellationToken ct) =>
        {
            var saved = await portal.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{SstTrainingRequestPortal.Path}/{saved.Id:D}", saved);
        });
        passes.MapPut("/{id:guid}", async (SstTrainingRequestPortal portal, Guid id, SstTrainingPassInput input, CancellationToken ct) =>
        {
            await portal.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        passes.MapPost("/{id:guid}/revogar", async (SstTrainingRequestPortal portal, Guid id, PassVersion input, CancellationToken ct) =>
        {
            await portal.RevokeAsync(id, input.Version, ct);
            return Results.NoContent();
        });
    }

    private sealed record PassVersion(int Version);

    private static void MapCatalog(RouteGroupBuilder catalog)
    {
        catalog.MapGet("/grupos", (SstTrainings service, Guid? pai, bool? arquivados, CancellationToken ct) =>
            service.GroupsAsync(pai, arquivados ?? false, ct));
        catalog.MapGet("/modelos", (SstTrainings service, Guid? pai, bool? arquivados, CancellationToken ct) =>
            service.CoursesAsync(pai, arquivados ?? false, ct));
        catalog.MapGet("/grupos/{id:guid}", (SstTrainings service, Guid id, CancellationToken ct) => service.GroupAsync(id, ct));
        catalog.MapGet("/modelos/{id:guid}", (SstTrainings service, Guid id, CancellationToken ct) => service.CourseAsync(id, ct));
        catalog.MapPost("/grupos", async (SstTrainings service, SstTrainingGroupInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveGroupAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/treinamentos/catalogo/grupos/{id:D}", new { id });
        });
        catalog.MapPost("/modelos", async (SstTrainings service, SstTrainingCourseInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveCourseAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/treinamentos/catalogo/modelos/{id:D}", new { id });
        });
        catalog.MapPut("/grupos/{id:guid}", async (SstTrainings service, Guid id, SstTrainingGroupInput input, CancellationToken ct) =>
        {
            await service.SaveGroupAsync(id, input, ct);
            return Results.NoContent();
        });
        catalog.MapPut("/modelos/{id:guid}", async (SstTrainings service, Guid id, SstTrainingCourseInput input, CancellationToken ct) =>
        {
            await service.SaveCourseAsync(id, input, ct);
            return Results.NoContent();
        });
        catalog.MapPost("/{resource:regex(^(grupos|modelos)$)}/{id:guid}/situacao", async
            (SstTrainings service, string resource, Guid id, CatalogStatus input, CancellationToken ct) =>
        {
            await service.SetCatalogActiveAsync(id, resource.Equals("modelos", StringComparison.OrdinalIgnoreCase), input.Version, input.Active, ct);
            return Results.NoContent();
        });
    }

    private static async Task<IResult> CreateAsync(SstTrainings service, SstTrainingMode mode, SstTrainingInput input, HttpRequest request, CancellationToken ct)
    {
        var id = await service.SaveAsync(null, mode, input, null, ct);
        return Results.Created($"{request.PathBase}/api/v1/treinamentos/{id:D}", new { id });
    }
    private static IResult Download(SstPreventionFile file) => Results.File(file.Content, file.MediaType, file.Name);
}
