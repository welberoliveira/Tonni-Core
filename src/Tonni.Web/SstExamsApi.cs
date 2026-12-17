using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstExamsApi
{
    internal sealed class Filters
    {
        [FromQuery(Name = "trabalhador")] public Guid? Worker { get; init; }
        [FromQuery(Name = "ordem")] public Guid? Order { get; init; }
        [FromQuery(Name = "pai")] public Guid? Site { get; init; }
        [FromQuery(Name = "ghe")] public Guid? Group { get; init; }
        [FromQuery(Name = "q")] public string? Search { get; init; }
        [FromQuery(Name = "tipo")] public string? Kind { get; init; }
        [FromQuery(Name = "situacao")] public string? Status { get; init; }
        [FromQuery(Name = "de")] public DateOnly? From { get; init; }
        [FromQuery(Name = "ate")] public DateOnly? To { get; init; }
        [FromQuery(Name = "page")] public int? Page { get; init; }
    }

    public static void MapSstExamsApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/exames").RequireAuthorization();
        api.MapGet("", (SstExams service, [AsParameters] Filters f, CancellationToken ct) =>
            service.ListAsync(new(f.Worker, f.Order, f.Site, f.Group, f.Search, f.Kind, f.Status, f.From, f.To), f.Page ?? 1, ct));
        api.MapGet("/realizados", (SstExams service, [AsParameters] Filters f, CancellationToken ct) =>
            service.ActivityAsync(new(f.Worker, f.Order, f.Site, f.Group, f.Search, f.Kind, f.Status, f.From, f.To), f.Page ?? 1, ct));
        api.MapGet("/{id:guid}", (SstExams service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        api.MapGet("/{id:guid}/valor", (SstExams service, Guid id, CancellationToken ct) => service.ReadValueAsync(id, ct));
        api.MapPut("/{id:guid}/valor", async (SstExams service, Guid id, SstExamValueInput input, CancellationToken ct) =>
            Results.Ok(new { version = await service.SaveValueAsync(id, input, ct) }));
        api.MapPost("", async (SstExams service, SstExamInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/exames/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstExams service, Guid id, SstExamInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (SstExams service, Guid id, SstExamTransition input, CancellationToken ct) =>
        {
            await service.ChangeAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/audiometria", async (SstExams service, Guid id, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return await service.HearingAsync(id, ct);
        });
        api.MapGet("/{id:guid}/classificacao", (SstExams service, Guid id, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.ClassificationAsync(id, ct);
        });
        api.MapPut("/{id:guid}/classificacao", async (SstExams service, Guid id, SstExamClassificationInput input, CancellationToken ct) =>
        {
            await service.ClassifyAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/convocacao", async (SstExams service, Guid id, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            var file = await service.InvitationAsync(id, ct);
            return Results.File(file.Content, file.MediaType, file.Name);
        });
        api.MapGet("/{id:guid}/convocacoes", (SstExamNotices notices, Guid id, CancellationToken ct) => notices.ReadAsync(id, ct));
        api.MapPost("/{id:guid}/convocacoes", async (SstExamNotices notices, Guid id, SstExamNoticeInput input, HttpRequest request, CancellationToken ct) =>
        {
            var notice = await notices.QueueAsync(id, input, ct);
            return Results.Accepted($"{request.PathBase}/api/v1/exames/{id:D}/convocacoes", new { id = notice });
        });
        var contacts = app.MapGroup("/api/v1/estrutura/trabalhadores/{id:guid}/contato-convocacao").RequireAuthorization();
        contacts.MapGet("", (SstExamNotices notices, Guid id, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return notices.ReadContactAsync(id, ct);
        });
        contacts.MapPut("", async (SstExamNotices notices, Guid id, SstExamContactInput input, CancellationToken ct) =>
        {
            await notices.SaveContactAsync(id, input, ct);
            return Results.NoContent();
        });
    }
}
