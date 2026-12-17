using Tonni.Application;

namespace Tonni.Web;

internal static class SstPcmsoSurveillanceApi
{
    public static void MapSstPcmsoSurveillanceApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/pcmso/{id:guid}/acompanhamento").RequireAuthorization();
        api.MapGet("/opcoes", (SstPcmso service, Guid id, bool? casos, string? q, Guid? selecionado, CancellationToken ct) =>
            service.SurveillanceOptionsAsync(id, casos ?? false, q, selecionado, ct));
        var followups = api.MapGroup("/vinculos");
        followups.MapGet("", (SstPcmso service, Guid id, bool? arquivados, int? page, CancellationToken ct) =>
            service.FollowupListAsync(id, arquivados ?? false, page ?? 1, ct));
        followups.MapPost("", async (SstPcmso service, Guid id, SstPcmsoFollowupInput input, HttpRequest request, CancellationToken ct) =>
        {
            var saved = await service.SaveFollowupAsync(id, null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/pcmso/{id:D}/acompanhamento/vinculos/{saved:D}", new { id = saved });
        });
        followups.MapGet("/{record:guid}", (SstPcmso service, Guid id, Guid record, CancellationToken ct) => service.ReadFollowupAsync(id, record, ct));
        followups.MapPut("/{record:guid}", async (SstPcmso service, Guid id, Guid record, SstPcmsoFollowupInput input, CancellationToken ct) =>
        {
            await service.SaveFollowupAsync(id, record, input, ct);
            return Results.NoContent();
        });
        followups.MapPost("/{record:guid}/situacao", async (SstPcmso service, Guid id, Guid record, SstPcmsoActivation input, CancellationToken ct) =>
        {
            await service.SetFollowupActiveAsync(id, record, input, ct);
            return Results.NoContent();
        });
        var diseases = api.MapGroup("/casos");
        diseases.MapGet("", (SstPcmso service, Guid id, bool? arquivados, int? page, CancellationToken ct) =>
            service.DiseaseListAsync(id, arquivados ?? false, page ?? 1, ct));
        diseases.MapPost("", async (SstPcmso service, Guid id, SstPcmsoDiseaseInput input, HttpRequest request, CancellationToken ct) =>
        {
            var saved = await service.SaveDiseaseAsync(id, null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/pcmso/{id:D}/acompanhamento/casos/{saved:D}", new { id = saved });
        });
        diseases.MapGet("/{record:guid}", (SstPcmso service, Guid id, Guid record, CancellationToken ct) => service.ReadDiseaseAsync(id, record, ct));
        diseases.MapPut("/{record:guid}", async (SstPcmso service, Guid id, Guid record, SstPcmsoDiseaseInput input, CancellationToken ct) =>
        {
            await service.SaveDiseaseAsync(id, record, input, ct);
            return Results.NoContent();
        });
        diseases.MapPost("/{record:guid}/situacao", async (SstPcmso service, Guid id, Guid record, SstPcmsoActivation input, CancellationToken ct) =>
        {
            await service.SetDiseaseActiveAsync(id, record, input, ct);
            return Results.NoContent();
        });
    }
}
