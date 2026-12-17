using Tonni.Application;

namespace Tonni.Web;

internal static class SstAccidentApi
{
    private sealed record Change(int Version, bool Active);
    private sealed record AbsenceChange(Guid Certificate, int Version, bool Detach);

    public static void MapSstAccidentApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/acidentes").RequireAuthorization();
        api.MapGet("", async (SstAccidents service, HttpResponse response, string? q, Guid? pai, string? situacao, bool? arquivados,
            int? page, DateOnly? de, DateOnly? ate, string? situacaoEsocial, string? ambienteEsocial, bool? incluirArquivadas, int? limite,
            string? tipo, Guid? empregador, string? grupo, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            var result = await service.BrowseAsync(new(q, pai, situacao, arquivados == true, de, ate, situacaoEsocial, ambienteEsocial,
                incluirArquivadas == true, limite, tipo, empregador, grupo), page ?? 1, ct);
            return result.Rows;
        });
        api.MapGet("/painel", (SstAccidents service, HttpResponse response, Guid? pai, DateOnly? de, DateOnly? ate,
            Guid? empregador, string? grupo, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.TotalsAsync(pai, de, ate, ct, empregador, grupo);
        });
        api.MapGet("/{id:guid}", (SstAccidents service, HttpResponse response, Guid id, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.ReadAsync(id, ct);
        });
        api.MapGet("/{id:guid}/afastamentos", async (SstAccidents service, HttpResponse response, Guid id, string? protocolo, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            var eligible = await service.AbsenceCandidatesAsync(id, protocolo, ct);
            var detail = await service.ReadAsync(id, ct);
            return new { vinculados = detail.Absences, elegiveis = eligible };
        });
        api.MapPost("/{id:guid}/afastamentos", async (SstAccidents service, Guid id, AbsenceChange input, CancellationToken ct) =>
        {
            await service.SetAbsenceAsync(id, input.Certificate, input.Version, !input.Detach, ct);
            return Results.NoContent();
        });
        api.MapPost("", async (SstAccidents service, SstAccidentInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, null, ct);
            return Results.Created($"{request.PathBase}/api/v1/acidentes/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstAccidents service, Guid id, SstAccidentInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, null, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (SstAccidents service, Guid id, Change input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/evidencias", async (SstAccidents service, Guid id, int version, Guid? operation, HttpRequest request, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) throw new InvalidData("Envie a evidência em um formulário.");
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1 || form.Files.GetFile("arquivo") is not { } file) throw new InvalidData("Selecione uma evidência.");
            var row = (await service.ReadAsync(id, ct)).Record;
            var input = new SstAccidentInput(row.EstablishmentId, row.WorkerId, row.GroupId, row.InvestigatorId, row.Occurred,
                row.Description, row.Findings, row.Status, version, operation);
            await using var stream = file.OpenReadStream();
            await service.SaveAsync(id, input, new Upload(file.FileName, stream, file.Length), ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/evidencias/{file:guid}", async (SstAccidents service, Guid id, Guid file, CancellationToken ct) =>
            File(await service.EvidenceAsync(id, file, ct)));
        api.MapGet("/{id:guid}/relatorio", async (SstAccidents service, Guid id, CancellationToken ct) => File(await service.ReportAsync(id, ct)));
        api.MapPost("/{id:guid}/rascunho-s2210", async (SstAccidents service, Guid id, CancellationToken ct) =>
            Results.Ok(await service.DraftAsync(id, true, ct)));
        api.MapGet("/{id:guid}/rascunho-s2210", async (SstAccidents service, Guid id, CancellationToken ct) =>
            await service.DraftAsync(id, false, ct) is { } draft ? Results.Ok(draft) : Results.NotFound());
    }

    private static IResult File(SstPreventionFile result) => Results.File(result.Content, result.MediaType, result.Name);
}
