using System.Text;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstEsocialEventsApi
{
    private sealed record ExposureDispatchConfirmation(string? Previa);
    public static void MapSstEsocialEventsApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/eventos-esocial").RequireAuthorization();
        api.MapGet("/painel", async Task<IResult> (SstEsocialEvents service, HttpResponse response, Guid? projeto, Guid? estabelecimento,
            string? q, string? tipo, string? situacao, string? ambiente, DateOnly? de, DateOnly? ate, int? p, string? formato, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            service.Require();
            if (formato is not (null or "csv")) throw new InvalidData("Selecione um formato válido para o painel.");
            var export = formato == "csv";
            var result = await service.DashboardAsync(new(projeto, estabelecimento, q, tipo, situacao, ambiente, de, ate), p ?? 1, export, ct);
            return export
                ? Results.File(SstEsocialDashboardFile.Summary(result), SstEsocialDashboardFile.ContentType, SstEsocialDashboardFile.Name)
                : Results.Ok(result);
        });
        api.MapPost("/acoes-em-massa/previa", (SstEsocialEvents service, SstExposureDispatchInput input, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.PreviewExposureDispatchAsync(input, ct);
        });
        api.MapPost("/acoes-em-massa/confirmar", (SstEsocialEvents service, ExposureDispatchConfirmation input, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.ConfirmExposureDispatchAsync(input.Previa, ct);
        });
        var medical = api.MapGroup("/s-2220/acoes-em-massa");
        medical.MapPost("/previa", (SstEsocialEvents service, SstMedicalDispatchInput input, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.PreviewMedicalDispatchAsync(input, ct);
        });
        medical.MapPost("/confirmar", (SstEsocialEvents service, ExposureDispatchConfirmation input, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.ConfirmMedicalDispatchAsync(input.Previa, ct);
        });
        api.MapGet("/sinalizacoes", (SstEsocialEvents service, HttpResponse response, Guid? empregador, Guid? estabelecimento, Guid? ghe,
            string? ambiente, bool? confirmados, int? p, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.ExposureSignalsAsync(new(empregador, estabelecimento, ghe, ambiente, confirmados == true), p ?? 1, ct);
        });
        api.MapPost("/sinalizacoes/preparar", (SstEsocialEvents service, HttpResponse response, SstExposureSignalBatch input, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.PrepareExposureSignalsAsync(input, ct);
        });
        api.MapGet("", async (SstEsocialEvents events, HttpResponse response, string? q, string? tipo, Guid? empregador,
            string? ambiente, string? situacao, int? p, bool? retornos, string? estabelecimento, string? trabalhador, string? medico,
            string? exame, string? ghe, DateOnly? de, DateOnly? ate, bool? inativos, int? limite, string? grupo, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            var page = await events.ListAsync(new(q, tipo, empregador, ambiente, situacao, estabelecimento, trabalhador,
                medico, exame, ghe, de, ate, inativos == true, limite, grupo), p ?? 1, retornos == true, ct);
            return new { page.Rows, page.HasNext };
        });
        api.MapGet("/origens", (SstEsocialEvents events, SstEsocialSources sources, string tipo, Guid empregador, string? q, CancellationToken ct) =>
        {
            events.Require();
            return sources.OptionsAsync(tipo, empregador, q, null, ct);
        });
        api.MapGet("/{id:guid}", (SstEsocialEvents events, Guid id, CancellationToken ct) => events.DetailAsync(id, ct));
        api.MapGet("/{id:guid}/termino", (SstEsocialEvents events, Guid id, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return events.BeginAbsenceEndAsync(id, ct);
        });
        api.MapPost("/previa", (SstEsocialEvents events, Guid? id, EsocialEventInput input, CancellationToken ct) => events.PreviewAsync(id, input, ct));
        api.MapPost("", async (SstEsocialEvents events, EsocialEventInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await events.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/eventos-esocial/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstEsocialEvents events, Guid id, EsocialEventInput input, CancellationToken ct) =>
        {
            await events.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/validacao", (SstEsocialEvents events, Guid id, EsocialXmlInput input, CancellationToken ct) =>
            events.ValidateXmlAsync(id, input.Version, input.Xml ?? "", input.Confirmed, ct));
        api.MapPost("/{id:guid}/assinaturas", async (SstEsocialEvents events, Guid id, EsocialSignatureInput input, CancellationToken ct) =>
            Results.Accepted(value: new { job = await events.QueueSignatureAsync(id, new(input.Operation, input.Version, input.Confirmed), input.Xml ?? "", ct) }));
        api.MapGet("/{id:guid}/revisoes/{number:int}/xml", async (SstEsocialEvents events, Guid id, int number, HttpResponse response, CancellationToken ct) =>
        {
            var (xml, name) = await events.SignedXmlAsync(id, number, ct);
            response.Headers.CacheControl = "no-store";
            return Results.File(Encoding.UTF8.GetBytes(xml), "application/xml; charset=utf-8", name);
        });
        api.MapPost("/{id:guid}/envios", async (SstEsocialEvents events, Guid id, EsocialEventAction input, CancellationToken ct) =>
            Results.Accepted(value: new { job = await events.SendAsync(id, input, ct) }));
        api.MapPost("/{id:guid}/consultas", async (SstEsocialEvents events, Guid id, EsocialEventAction input, CancellationToken ct) =>
            Results.Accepted(value: new { job = await events.QueryAsync(id, input, ct) }));
        api.MapPost("/{id:guid}/retificacoes", (SstEsocialEvents events, Guid id, EsocialEventAction input, CancellationToken ct) =>
            events.CorrectAsync(id, input, input.Confirmed, ct));
    }

    private sealed record EsocialXmlInput(int Version, string? Xml, bool Confirmed);
    private sealed record EsocialSignatureInput(Guid Operation, int Version, bool Confirmed, string? Xml);
}
