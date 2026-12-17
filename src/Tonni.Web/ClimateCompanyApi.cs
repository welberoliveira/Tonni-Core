using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateCompanyApi
{
    internal static void MapClimateCompanyApi(this WebApplication app)
    {
        var report = app.MapGroup("/api/v1" + ClimateReportLayout.Path).RequireAuthorization();
        report.MapGet("", (ClimateCompanyIdentity service, CancellationToken ct) => service.ReadOrderReportAsync(ct));
        report.MapPut("", async (ClimateCompanyIdentity service, ClimateReportInput input, CancellationToken ct) =>
        {
            await service.SaveOrderReportAsync(input, ct);
            return Results.NoContent();
        });
        report.MapPost("/previa", async (ClimateCompanyIdentity service, ClimateReportInput input, CancellationToken ct) =>
            Results.File(await service.PreviewOrderReportAsync(input, ct), "application/pdf", "exemplo-relatorio-de-os.pdf"));
        var style = app.MapGroup("/api/v1" + ClimateQuotePresentation.Path).RequireAuthorization();
        style.MapGet("", (ClimateCompanyIdentity service, CancellationToken ct) => service.ReadQuoteStyleAsync(ct));
        style.MapPut("", async (ClimateCompanyIdentity service, ClimateQuoteStyleInput input, CancellationToken ct) =>
        {
            await service.SaveQuoteStyleAsync(input, ct);
            return Results.NoContent();
        });
        var alarms = app.MapGroup("/api/v1" + ClimateAlarmOrderSettings.Path).RequireAuthorization();
        alarms.MapGet("", (ClimateCompanyIdentity service, CancellationToken ct) => service.ReadAlarmOrderSettingsAsync(ct));
        alarms.MapPut("", async (ClimateCompanyIdentity service, ClimateAlarmOrderSettings input, CancellationToken ct) =>
        {
            await service.SaveAlarmOrderSettingsAsync(input, ct);
            return Results.NoContent();
        });
        var api = app.MapGroup("/api/v1" + ClimateCompanyIdentity.Path).RequireAuthorization();
        api.MapGet("", (ClimateCompanyIdentity service, CancellationToken ct) => service.ReadAsync(ct));
        api.MapPut("/dados", async (ClimateCompanyIdentity service, ClimateCompanyData input, CancellationToken ct) =>
        {
            await service.SaveDataAsync(input, ct);
            return Results.NoContent();
        });
        api.MapPut("/marca", async (ClimateCompanyIdentity service, ClimateCompanyBrand input, CancellationToken ct) =>
        {
            await service.SaveBrandAsync(input, null, false, ct);
            return Results.NoContent();
        });
        api.MapPut("/marca/logotipo", async (ClimateCompanyIdentity service, IFormFile arquivo, string? nome, string? cor, string? contato,
            int versaoAparencia, int versao, CancellationToken ct) =>
        {
            using var uploads = new UploadedFiles([arquivo]);
            await service.SaveBrandAsync(new(nome, cor, contato, versaoAparencia, versao), uploads.Items.Single(), false, ct);
            return Results.NoContent();
        }).DisableAntiforgery();
        api.MapDelete("/marca/logotipo", async (ClimateCompanyIdentity service, int versaoAparencia, int versao, CancellationToken ct) =>
        {
            var current = await service.ReadAsync(ct);
            await service.SaveBrandAsync(current.Brand with { AppearanceVersion = versaoAparencia, Version = versao }, null, true, ct);
            return Results.NoContent();
        });
        api.MapPut("/atendimento", async (ClimateCompanyIdentity service, ClimateCompanyServiceSettings input, CancellationToken ct) =>
        {
            await service.SaveServiceAsync(input, ct);
            return Results.NoContent();
        });
        api.MapPut("/responsavel-tecnico", async (ClimateCompanyIdentity service, ClimateCompanyTechnical input, CancellationToken ct) =>
        {
            await service.SaveTechnicalAsync(input, ct);
            return Results.NoContent();
        });
    }
}
