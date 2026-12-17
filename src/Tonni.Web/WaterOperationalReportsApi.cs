using Tonni.Application;

namespace Tonni.Web;

internal static class WaterOperationalReportsApi
{
    public static void MapWaterOperationalReportsApi(this WebApplication app)
    {
        app.MapGet("/api/v1/painel", (WaterDashboard dashboard, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "private, no-store";
            return dashboard.ReadAsync(ct);
        }).RequireAuthorization();
        var api = app.MapGroup("/api/v1" + WaterOperationalReports.Path).RequireAuthorization();
        api.MapGet("", (Access access, HttpResponse response) =>
        {
            access.Require(Tonni.Modules.Permission.Reports);
            response.Headers.CacheControl = "private, no-store";
            return WaterOperationalReports.Available(access.Unit);
        });
        api.MapGet("/resumo", (WaterOperationalReports service, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "private, no-store";
            return service.SummaryAsync(ct);
        });
        api.MapGet("/{tipo}", async Task<IResult> (WaterOperationalReports service, HttpResponse response, string tipo,
            DateOnly? inicio, DateOnly? fim, string? q, int? p, string? formato, CancellationToken ct) =>
        {
            service.Require(tipo);
            if (formato is not (null or "pdf")) throw new InvalidData("Selecione um formato válido para o relatório.");
            response.Headers.CacheControl = "private, no-store";
            var report = await service.ReadAsync(tipo, new(inicio, fim, q, p ?? 1), formato == "pdf", ct);
            return formato == "pdf"
                ? Results.File(await service.PdfAsync(report, ct), "application/pdf", $"agua-e-gas-{tipo}.pdf")
                : Results.Ok(report);
        });
    }
}
