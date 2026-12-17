using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstPcmsoApi
{
    internal sealed record AnnualExport(DateOnly? From, DateOnly? To, string? Remarks, string Format);

    public static void MapSstPcmsoApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/pcmso").RequireAuthorization();
        api.MapGet("/conferencia", (SstPcmso service, Guid? unidade, string? situacao, bool? falhas, int? page, int? avisos, CancellationToken ct) =>
            service.ConferenceAsync(new(unidade, situacao, falhas ?? false, page ?? 1, avisos ?? 1), ct));
        api.MapGet("/conferencia/planilha", async (SstPcmso service, Guid? unidade, CancellationToken ct) =>
            Results.File(SstPcmsoConferenceOutput.Csv(await service.ExportConferenceAsync(unidade, ct)), "text/csv; charset=utf-8", SstPcmsoConferenceOutput.Name));
        api.MapGet("/conferencia/{id:guid}/convocacao", (SstPcmso service, Guid id, CancellationToken ct) => service.ReadNoticeSettingAsync(id, ct));
        api.MapPut("/conferencia/{id:guid}/convocacao", async (SstPcmso service, Guid id, SstPcmsoNoticeInput input, CancellationToken ct) =>
        {
            await service.SaveNoticeSettingAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapGet("", (SstPcmso service, Guid? pai, string? q, string? situacao, int? page, CancellationToken ct) =>
            service.ListAsync(new(pai, q, situacao), page ?? 1, ct));
        api.MapGet("/protocolos", (SstPcmso service, Guid? pai, Guid? funcao, string? tipo, string? q, int? page, CancellationToken ct) =>
            service.ProtocolListAsync(new(pai, funcao, tipo, q), page ?? 1, ct));
        api.MapGet("/{id:guid}", (SstPcmso service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        api.MapPost("", async (SstPcmso service, HttpRequest request, CancellationToken ct) =>
        {
            var id = await SaveAsync(service, request, null, ct);
            return Results.Created($"{request.PathBase}/api/v1/pcmso/{id:D}", new { id });
        }).Accepts<SstPcmsoInput>("application/json", "multipart/form-data");
        api.MapPut("/{id:guid}", async (SstPcmso service, Guid id, HttpRequest request, CancellationToken ct) =>
        {
            await SaveAsync(service, request, id, ct);
            return Results.NoContent();
        }).Accepts<SstPcmsoInput>("application/json", "multipart/form-data");
        api.MapPost("/{id:guid}/situacao", async (SstPcmso service, Guid id, SstPcmsoActivation input, CancellationToken ct) =>
        {
            await service.ActivateAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/previa", async (SstPcmso service, Guid id, bool? word, string? fingerprint, HttpResponse response, CancellationToken ct) =>
            File(await service.PreviewAsync(id, word == true, ct, fingerprint), response));
        api.MapGet("/{id:guid}/previa/dados", (SstPcmso service, Guid id, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.ReviewProgramAsync(id, ct);
        });
        api.MapPost("/{id:guid}/publicacoes", async (SstPcmso service, Guid id, SstPcmsoPublication input, HttpRequest request, CancellationToken ct) =>
        {
            var revision = await service.PublishAsync(id, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/pcmso/{id:D}/publicacoes/{revision:D}", new { id = revision });
        });
        api.MapGet("/{id:guid}/publicacoes/{revision:guid}", async (SstPcmso service, Guid id, Guid revision, bool? word, HttpResponse response, CancellationToken ct) =>
            File(await service.DownloadAsync(id, revision, word == true, ct), response));
        api.MapPost("/{id:guid}/agendamentos/previa", (SstPcmso service, Guid id, SstPcmsoPlanInput input, CancellationToken ct) => service.PlanAsync(id, input, ct));
        api.MapPost("/{id:guid}/agendamentos", (SstPcmso service, Guid id, SstPcmsoPlanInput input, CancellationToken ct) => service.ScheduleAsync(id, input, ct));
        api.MapGet("/{id:guid}/relatorio-anual", (SstPcmso service, Guid id, DateOnly? de, DateOnly? ate, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.AnnualAsync(id, de, ate, null, ct);
        });
        api.MapPost("/{id:guid}/relatorio-anual/exportacao", async (SstPcmso service, Guid id, AnnualExport input, HttpResponse response, CancellationToken ct) =>
        {
            if (input.Format is not ("pdf" or "word")) throw new InvalidData("Selecione PDF ou Word para exportar.");
            return File(await service.AnnualFileAsync(id, input.From, input.To, input.Remarks, input.Format == "word", ct), response);
        });
        var issues = api.MapGroup("/{id:guid}/relatorio-anual/emissoes");
        issues.MapGet("", (SstPcmsoAnnualIssuance service, Guid id, int? page, CancellationToken ct) =>
            service.HistoryAsync(id, page ?? 1, ct));
        issues.MapGet("/{issue:guid}", (SstPcmsoAnnualIssuance service, Guid id, Guid issue, CancellationToken ct) =>
            service.ReadAsync(id, issue, ct));
        issues.MapPost("/revisao", (SstPcmsoAnnualIssuance service, Guid id, SstPcmsoAnnualReviewInput input, CancellationToken ct) =>
            service.ReviewAsync(id, input, ct));
        issues.MapPost("", async (SstPcmsoAnnualIssuance service, Guid id, SstPcmsoAnnualConfirmation input, HttpRequest request, CancellationToken ct) =>
        {
            var issue = await service.IssueAsync(id, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/pcmso/{id:D}/relatorio-anual/emissoes/{issue:D}", new { id = issue });
        });
        issues.MapGet("/{issue:guid}/arquivo", async (SstPcmsoAnnualIssuance service, Guid id, Guid issue, string formato, HttpResponse response, CancellationToken ct) =>
        {
            if (formato is not ("pdf" or "word")) throw new InvalidData("Selecione PDF ou Word.");
            return File(await service.DownloadAsync(id, issue, formato == "word", ct), response);
        });
        var cats = api.MapGroup("/{id:guid}/cat");
        cats.MapGet("", (SstPcmso service, Guid id, DateOnly? de, DateOnly? ate, bool? arquivadas, int? page, CancellationToken ct) =>
            service.ListCatsAsync(id, de, ate, arquivadas ?? false, page ?? 1, ct));
        cats.MapGet("/opcoes", (SstPcmso service, Guid id, string? q, Guid? selecionado, CancellationToken ct) =>
            service.CatOptionsAsync(id, q, selecionado, ct));
        cats.MapGet("/{record:guid}", (SstPcmso service, Guid id, Guid record, CancellationToken ct) => service.ReadCatAsync(id, record, ct));
        cats.MapPost("", async (SstPcmso service, Guid id, SstPcmsoCatInput input, HttpRequest request, CancellationToken ct) =>
        {
            var record = await service.SaveCatAsync(id, null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/pcmso/{id:D}/cat/{record:D}", new { id = record });
        });
        cats.MapPut("/{record:guid}", async (SstPcmso service, Guid id, Guid record, SstPcmsoCatInput input, CancellationToken ct) =>
        {
            await service.SaveCatAsync(id, record, input, ct);
            return Results.NoContent();
        });
        cats.MapPost("/{record:guid}/situacao", async (SstPcmso service, Guid id, Guid record, SstPcmsoActivation input, CancellationToken ct) =>
        {
            await service.SetCatActiveAsync(id, record, input, ct);
            return Results.NoContent();
        });
    }

    private static Task<Guid> SaveAsync(SstPcmso service, HttpRequest request, Guid? id, CancellationToken ct)
    {
        service.RequireManage();
        return SstDocumentUpload.SaveAsync<SstPcmsoInput>(request, "do PCMSO", true, (input, cover, token) => service.SaveAsync(id, input, cover, token), ct);
    }

    private static IResult File(SstPreventionFile file, HttpResponse response)
    {
        response.Headers.CacheControl = "no-store";
        return Results.File(file.Content, file.MediaType, file.Name);
    }
}
