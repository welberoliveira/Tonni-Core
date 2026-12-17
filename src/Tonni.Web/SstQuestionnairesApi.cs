using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstQuestionnairesApi
{
    public static void MapSstQuestionnairesApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + SstQuestionnaires.Path).RequireAuthorization();
        api.MapGet("", (SstQuestionnaires service, string? q, Guid? avaliacao, Guid? estabelecimento, string? situacao, int? page,
            Guid? empregador, Guid? grupo, CancellationToken ct) => service.ListAsync(q, avaliacao, estabelecimento, situacao, page ?? 1, ct, empregador, grupo));
        var climate = api.MapGroup("/relatorios").AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
        climate.MapGet("", (SstQuestionnaires service, [AsParameters] ClimateFilters filters, CancellationToken ct) =>
            service.ClimateReportAsync(filters.ToFilter(), false, ct));
        climate.MapGet("/exportar", async (SstQuestionnaires service, [AsParameters] ClimateFilters filters, string formato, CancellationToken ct) =>
        {
            service.Require();
            if (formato is not ("pdf" or "csv")) throw new InvalidData("Selecione PDF ou CSV para exportar o relatório.");
            var file = SstQuestionnaireOutput.Climate(await service.ClimateReportAsync(filters.ToFilter(), true, ct), formato);
            return Results.File(file.Content, file.MediaType, file.Name);
        });
        var reviews = api.MapGroup("/respostas").AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
        reviews.MapGet("", (SstQuestionnaires service, [AsParameters] ReviewFilters filters, CancellationToken ct) =>
            service.ReviewListAsync(filters.ToFilter(), filters.Page ?? 1, ct));
        reviews.MapPut("/{id:guid}", async (SstQuestionnaires service, Guid id, SstQuestionnaireReviewInput input, CancellationToken ct) =>
        {
            await service.ReviewTextAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/encerrar-selecao", async (SstQuestionnaires service, SstQuestionnaireSelection[] selection, CancellationToken ct) =>
        {
            await service.CloseSelectedAsync(selection, ct);
            return Results.NoContent();
        });
        api.MapPost("/resultados.csv", async (SstQuestionnaires service, Guid[] selection, CancellationToken ct) =>
            Results.File(SstQuestionnaireOutput.Selection(await service.ExportSelectedAsync(selection, ct)),
                "text/csv; charset=utf-8", "questionarios-resultados-coletivos.csv"));
        api.MapGet("/avaliacoes", (SstQuestionnaires service, CancellationToken ct) => service.AssessmentOptionsAsync(true, ct));
        api.MapGet("/{id:guid}", (SstQuestionnaires service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct));
        api.MapGet("/{id:guid}/pesos", (SstQuestionnaires service, Guid id, CancellationToken ct) => service.ReadWeightsAsync(id, ct));
        api.MapPut("/{id:guid}/pesos", async (SstQuestionnaires service, Guid id, SstQuestionnaireWeightChange input, CancellationToken ct) =>
        {
            await service.SaveWeightsAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("", async (SstQuestionnaires service, HttpRequest request, SstQuestionnaireDraft input, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{SstQuestionnaires.Path}/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstQuestionnaires service, Guid id, SstQuestionnaireDraft input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (SstQuestionnaires service, Guid id, SstQuestionnaireStatus input, CancellationToken ct) =>
        {
            await service.ChangeStatusAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/lotes", async (SstQuestionnaires service, ProductSession session, HttpRequest request, Guid id,
            SstQuestionnaireBatch input, CancellationToken ct) => Results.Ok(new { lote = input.Operation,
                endereco = SstQuestionnaireOutput.Address(request, session, id), codigos = await service.IssueAsync(id, input, ct) }));
        api.MapPost("/{id:guid}/lotes/{batch:guid}/baixar", async (SstQuestionnaires service, ProductSession session, HttpRequest request,
            Guid id, Guid batch, CancellationToken ct) => Results.File(SstQuestionnaireOutput.Codes(await service.DownloadCodesAsync(id, batch, ct),
                SstQuestionnaireOutput.Address(request, session, id)), "text/csv; charset=utf-8", "codigos-de-participacao.csv"));
        api.MapPost("/{id:guid}/avaliacao", async (SstQuestionnaires service, Guid id, SstQuestionnaireEvidence input, CancellationToken ct) =>
        {
            await service.SetEvidenceAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/resultados.csv", async (SstQuestionnaires service, Guid id, CancellationToken ct) =>
            Results.File(SstQuestionnaireOutput.Results(await service.ExportAsync(id, ct)), "text/csv; charset=utf-8", "resultados-coletivos.csv"));
    }

    private sealed class ClimateFilters
    {
        [FromQuery(Name = "avaliacao")] public Guid? Assessment { get; init; }
        [FromQuery(Name = "estabelecimento")] public Guid? Site { get; init; }
        [FromQuery(Name = "empregador")] public Guid? Employer { get; init; }
        [FromQuery(Name = "grupo")] public Guid? Group { get; init; }
        [FromQuery(Name = "periodo")] public string? Period { get; init; }
        public SstQuestionnaireClimateFilter ToFilter() => new(Assessment, Site, Employer, Group, Period);
    }

    private sealed class ReviewFilters
    {
        [FromQuery(Name = "avaliacao")] public Guid? Assessment { get; init; }
        [FromQuery(Name = "estabelecimento")] public Guid? Site { get; init; }
        [FromQuery(Name = "empregador")] public Guid? Employer { get; init; }
        [FromQuery(Name = "grupo")] public Guid? Group { get; init; }
        [FromQuery(Name = "questionario")] public Guid? Questionnaire { get; init; }
        [FromQuery(Name = "situacao")] public string? Status { get; init; }
        [FromQuery(Name = "categoria")] public string? Category { get; init; }
        [FromQuery(Name = "page")] public int? Page { get; init; }
        public SstQuestionnaireReviewFilter ToFilter() => new(Assessment, Site, Employer, Group, Questionnaire, Status, Category);
    }
}
