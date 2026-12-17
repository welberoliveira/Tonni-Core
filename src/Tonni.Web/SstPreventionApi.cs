using Tonni.Application;

namespace Tonni.Web;

internal static class SstPreventionApi
{
    private sealed record Change(bool Active, int Version);
    private sealed record Issue(Guid Operation, string? Fingerprint, bool ConfirmReviews = false);
    private sealed record CancelReview(string? Reason);

    public static void MapSstPreventionApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/prevencao").RequireAuthorization();
        api.MapGet("/{recurso}", (SstPrevention prevention, string recurso, string? q, Guid? ghe, Guid? origem,
            string? filtro, bool? arquivados, int? page, Guid? estabelecimento, Guid? ambienteExterno, string? cbo, string? monitoramento,
            byte? prioridade, string? situacao, string? grupo, Guid? empregador, CancellationToken ct) =>
            prevention.ListAsync(recurso, q, ghe, origem, filtro, arquivados ?? false, page ?? 1, ct,
                estabelecimento, ambienteExterno, cbo, monitoramento, prioridade, situacao, grupo, empregador));
        api.MapGet("/{recurso}/{id:guid}", (SstPrevention prevention, string recurso, Guid id, CancellationToken ct) => prevention.ReadAsync(recurso, id, ct));
        api.MapPost("/{recurso}", async (SstPrevention prevention, string recurso, HttpRequest request, CancellationToken ct) =>
        {
            var id = await SaveAsync(prevention, recurso, null, request, ct);
            return Results.Created($"{request.PathBase}/api/v1/prevencao/{recurso}/{id:D}", new { id });
        }).Accepts<SstPreventionInput>("application/json", "multipart/form-data");
        api.MapPut("/{recurso}/{id:guid}", async (SstPrevention prevention, string recurso, Guid id, HttpRequest request, CancellationToken ct) =>
        {
            await SaveAsync(prevention, recurso, id, request, ct);
            return Results.NoContent();
        }).Accepts<SstPreventionInput>("application/json", "multipart/form-data");
        api.MapPost("/{recurso}/{id:guid}/situacao", async (SstPrevention prevention, string recurso, Guid id, Change input, CancellationToken ct) =>
        {
            await prevention.SetActiveAsync(recurso, id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
        api.MapGet("/inventario-riscos/matriz", (SstPrevention prevention, string? q, Guid? ghe, Guid? origem, string? filtro,
            bool? arquivados, string? cbo, string? monitoramento, byte? prioridade, string? situacao, string? grupo, Guid? empregador,
            Guid? estabelecimento, CancellationToken ct) =>
            prevention.MatrixAsync(new(q, ghe, origem, filtro, arquivados == true, cbo, monitoramento, prioridade, situacao,
                grupo, empregador, estabelecimento), ct));
        api.MapGet("/inventario-riscos/recortes", (SstPrevention prevention, CancellationToken ct) => prevention.RiskInventoryChoicesAsync(ct));
        var matrices = api.MapGroup("/matrizes-de-risco");
        matrices.MapGet("", (SstPrevention prevention, bool? arquivados, int? page, CancellationToken ct) =>
            prevention.RiskMatricesAsync(arquivados == true, page ?? 1, ct));
        matrices.MapGet("/{id:guid}", (SstPrevention prevention, Guid id, CancellationToken ct) => prevention.RiskMatrixAsync(id, ct));
        matrices.MapGet("/opcoes", (SstPrevention prevention, Guid? revisao, CancellationToken ct) => prevention.RiskMatrixChoicesAsync(revisao, ct));
        matrices.MapPost("", async (SstPrevention prevention, SstRiskMatrixInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await prevention.SaveRiskMatrixAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/prevencao/matrizes-de-risco/{id:D}", new { id });
        });
        matrices.MapPut("/{id:guid}", async (SstPrevention prevention, Guid id, SstRiskMatrixInput input, CancellationToken ct) =>
        {
            await prevention.SaveRiskMatrixAsync(id, input, ct);
            return Results.NoContent();
        });
        matrices.MapPost("/{id:guid}/situacao", async (SstPrevention prevention, Guid id, Change input, CancellationToken ct) =>
        {
            await prevention.SetRiskMatrixActiveAsync(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
        api.MapGet("/acoes/relatorio", async (SstPrevention prevention, string? q, Guid? ghe, Guid? origem, string? filtro, bool? arquivados, CancellationToken ct) =>
            File(await prevention.ActionReportAsync(q, ghe, origem, filtro, arquivados ?? false, ct)));
        api.MapGet("/acoes/{id:guid}/evidencias", (SstPrevention prevention, Guid id, CancellationToken ct) => prevention.EvidenceAsync(id, ct));
        api.MapPost("/acoes/{id:guid}/evidencias", async (SstPrevention prevention, Guid id, Guid? operation, HttpRequest request, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) throw new InvalidData("Envie a evidência em um formulário.");
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1 || form.Files.GetFile("arquivo") is not { } upload) throw new InvalidData("Selecione uma evidência.");
            await using var content = upload.OpenReadStream();
            var saved = await prevention.AddEvidenceAsync(id, operation, new Upload(upload.FileName, content, upload.Length), ct);
            return Results.Created($"{request.PathBase}/api/v1/prevencao/acoes/{id:D}/evidencias/{saved:D}", new { id = saved });
        });
        api.MapGet("/acoes/{id:guid}/evidencias/{file:guid}", async (SstPrevention prevention, Guid id, Guid file, CancellationToken ct) =>
            File(await prevention.EvidenceFileAsync(id, file, ct)));
        api.MapGet("/pgr/{id:guid}/ocorrencias", (SstPrevention prevention, Guid id, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return prevention.ReviewOccurrencesAsync(id, ct);
        });
        api.MapPost("/pgr/{id:guid}/ocorrencias", async (SstPrevention prevention, Guid id, SstPgrReviewInput input, HttpRequest request, CancellationToken ct) =>
        {
            var occurrence = await prevention.RegisterReviewAsync(id, input, ct);
            return Results.Created($"{request.PathBase}/pgr/{id:D}#ocorrencias-pgr", new { id = occurrence });
        });
        api.MapPost("/pgr/{id:guid}/ocorrencias/{occurrence:guid}/cancelar", async (SstPrevention prevention, Guid id, Guid occurrence,
            CancelReview input, CancellationToken ct) =>
        {
            await prevention.CancelReviewAsync(id, occurrence, input.Reason, ct);
            return Results.NoContent();
        });
        api.MapGet("/pgr/{id:guid}/previa", (SstPrevention prevention, Guid id, CancellationToken ct) => prevention.PreviewAsync(id, ct));
        api.MapGet("/pgr/{id:guid}/previa.pdf", async (SstPrevention prevention, Guid id, CancellationToken ct) =>
            File(SstPrevention.PreviewPdf(await prevention.PreviewAsync(id, ct))));
        api.MapGet("/pgr/{id:guid}/previa.docx", async (SstPrevention prevention, Guid id, CancellationToken ct) =>
            File(SstPrevention.PreviewWord(await prevention.PreviewAsync(id, ct))));
        api.MapGet("/pgr/{id:guid}/revisoes", (SstPrevention prevention, Guid id, CancellationToken ct) => prevention.RevisionsAsync(id, ct));
        api.MapPost("/pgr/{id:guid}/revisoes", async (SstPrevention prevention, Guid id, Issue input, HttpRequest request, CancellationToken ct) =>
        {
            var revision = await prevention.IssueAsync(id, input.Operation, input.Fingerprint, ct, input.ConfirmReviews);
            return Results.Created($"{request.PathBase}/api/v1/prevencao/pgr/{id:D}/revisoes/{revision:D}", new { id = revision });
        });
        api.MapGet("/pgr/{id:guid}/revisoes/{revision:guid}", async (SstPrevention prevention, Guid id, Guid revision, bool? word, CancellationToken ct) =>
            File(await prevention.IssuedFileAsync(id, revision, word == true, ct)));
    }

    private static Task<Guid> SaveAsync(SstPrevention prevention, string resource, Guid? id, HttpRequest request, CancellationToken ct)
    {
        prevention.Require(resource);
        var program = resource == SstPrevention.Programs;
        return SstDocumentUpload.SaveAsync<SstPreventionInput>(request, program ? "do PGR" : "do registro", program,
            (input, cover, token) => prevention.SaveAsync(resource, id, input, cover, token), ct);
    }

    private static IResult File(SstPreventionFile report) => Results.File(report.Content, report.MediaType, report.Name);
}
