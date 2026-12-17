using Tonni.Application;

namespace Tonni.Web;

internal static class SstInspectionApi
{
    private sealed record Change(bool Active, int Version);
    private sealed record ChecklistBatchChange(bool? Active, SstChecklistSelection[]? Selection);

    public static void MapSstInspectionApi(this WebApplication app)
    {
        var templates = app.MapGroup("/api/v1/checklists").RequireAuthorization();
        templates.MapGet("", (SstInspections service, string? q, bool? arquivados, int? page, CancellationToken ct) =>
            service.ListChecklistsAsync(q, arquivados ?? false, page ?? 1, ct));
        templates.MapGet("/{id:guid}", (SstInspections service, Guid id, int? revisao, CancellationToken ct) => service.ChecklistAsync(id, revisao, ct));
        templates.MapGet("/{id:guid}/revisoes", (SstInspections service, Guid id, CancellationToken ct) => service.RevisionNumbersAsync(id, ct));
        templates.MapPost("", async (SstInspections service, SstChecklistInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveChecklistAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/checklists/{id:D}", new { id });
        });
        templates.MapPut("/{id:guid}", async (SstInspections service, Guid id, SstChecklistInput input, CancellationToken ct) =>
        {
            await service.SaveChecklistAsync(id, input, ct);
            return Results.NoContent();
        });
        templates.MapPost("/{id:guid}/situacao", async (SstInspections service, Guid id, Change input, CancellationToken ct) =>
        {
            await service.SetChecklistActiveAsync(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });

        templates.MapPost("/situacao-em-lote", async (SstInspections service, ChecklistBatchChange input, CancellationToken ct) =>
        {
            if (input.Active is not bool active) throw new InvalidData("Escolha arquivar ou restaurar os checklists.");
            return Results.Ok(new { changed = await service.SetChecklistsActiveAsync(input.Selection, active, ct) });
        });

        var api = app.MapGroup("/api/v1/inspecoes").RequireAuthorization();
        api.MapGet("", (SstInspections service, string? q, Guid? pai, string? tipo, string? situacao, bool? arquivados, int? page, DateOnly? de, DateOnly? ate, CancellationToken ct) =>
            service.ListAsync(q, pai, tipo, situacao, arquivados ?? false, page ?? 1, ct, de, ate));
        api.MapGet("/painel", (SstInspections service, Guid? pai, DateOnly? de, DateOnly? ate, CancellationToken ct) => service.TotalsAsync(pai, de, ate, ct));
        api.MapGet("/relatorio", async (SstInspections service, Guid? pai, string? setor, Guid? checklist, DateOnly? de, DateOnly? ate,
            string? situacao, bool? acoes, string? situacaoAcao, string? formato, string? tipo, CancellationToken ct) =>
        {
            var format = formato ?? "pdf";
            SstInspectionReportFiles.CheckFormat(format);
            var report = await service.ReportAsync(new(pai, setor, checklist, de, ate, situacao, acoes ?? true, situacaoAcao, tipo), true, ct);
            return Download(SstInspectionReportFiles.Create(report, format));
        });
        api.MapGet("/{id:guid}", (SstInspections service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        api.MapPost("", async (SstInspections service, SstInspectionInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, null, ct);
            return Results.Created($"{request.PathBase}/api/v1/inspecoes/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstInspections service, Guid id, SstInspectionInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, null, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (SstInspections service, Guid id, Change input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/evidencias", async (SstInspections service, Guid id, int version, Guid? operation, HttpRequest request, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) throw new InvalidData("Envie a evidência em um formulário.");
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1 || form.Files.GetFile("arquivo") is not { } upload) throw new InvalidData("Selecione uma evidência.");
            await using var content = upload.OpenReadStream();
            var file = await service.AddEvidenceAsync(id, version, operation, new Upload(upload.FileName, content, upload.Length), ct);
            return Results.Created($"{request.PathBase}/api/v1/inspecoes/{id:D}/evidencias/{file:D}", new { id = file });
        });
        api.MapGet("/{id:guid}/evidencias/{file:guid}", async (SstInspections service, Guid id, Guid file, CancellationToken ct) =>
            Download(await service.EvidenceFileAsync(id, file, ct)));
        api.MapGet("/{id:guid}/relatorio", async (SstInspections service, Guid id, CancellationToken ct) => Download(await service.ExportAsync(id, ct)));
    }

    private static IResult Download(SstPreventionFile report) => Results.File(report.Content, report.MediaType, report.Name);
}
