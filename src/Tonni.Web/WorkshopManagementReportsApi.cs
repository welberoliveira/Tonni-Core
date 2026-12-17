using Tonni.Application;

namespace Tonni.Web;

internal static class WorkshopManagementReportsApi
{
    public static void MapWorkshopManagementReportsApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization();
        api.MapGet(ExtinguisherAssistanceReport.Path, async Task<IResult> (ExtinguisherAssistanceReport reports, Access access,
            Guid? filial, DateOnly? inicio, DateOnly? fim, string? q, string? situacao, int? p, string? formato, CancellationToken ct) =>
        {
            var export = WorkshopManagementReportFiles.Export(formato);
            var report = await reports.ReadAsync(new(filial, q, inicio, fim, situacao), p ?? 1, export, ct);
            return export ? Results.File(WorkshopManagementReportFiles.Assistances(report, formato!, access.Unit.Company),
                WorkshopManagementReportFiles.ContentType(formato!), "assistencias-extintores." + formato) : Results.Ok(report);
        });
        api.MapGet(ExtinguisherCustomerAssets.Path, async Task<IResult> (ExtinguisherCustomerAssets reports, Access access,
            Guid? filial, Guid? cliente, DateOnly? inicio, DateOnly? fim, string? q, string? situacao, int? p, string? formato, CancellationToken ct) =>
        {
            var export = WorkshopManagementReportFiles.Export(formato);
            var report = await reports.ReadAsync(new(filial, cliente, q, inicio, fim, situacao), p ?? 1, export, ct);
            return export ? Results.File(WorkshopManagementReportFiles.CustomerAssets(report, formato!, access.Unit.Company),
                WorkshopManagementReportFiles.ContentType(formato!), "ativos-de-clientes." + formato) : Results.Ok(report);
        });
        api.MapGet(WorkshopManagementReports.AbcPath, async Task<IResult> (WorkshopManagementReports reports, Access access,
            DateOnly? inicio, DateOnly? fim, string? q, string? classe, int? p, string? formato, CancellationToken ct) =>
        {
            var export = WorkshopManagementReportFiles.Export(formato);
            var report = await reports.AbcAsync(inicio, fim, q, classe, p ?? 1, export, ct);
            return export ? Results.File(WorkshopManagementReportFiles.Abc(report, formato!, access.Unit),
                WorkshopManagementReportFiles.ContentType(formato!), "curva-abc." + formato) : Results.Ok(report);
        });
        api.MapGet(WorkshopManagementReports.DrePath, async Task<IResult> (WorkshopManagementReports reports, Access access,
            string? modo, int? ano, DateOnly? inicio, DateOnly? fim, string? formato, CancellationToken ct) =>
        {
            var export = WorkshopManagementReportFiles.Export(formato);
            var report = await reports.DreAsync(modo, ano, inicio, fim, export, ct);
            return export ? Results.File(WorkshopManagementReportFiles.Dre(report, formato!, access.Unit),
                WorkshopManagementReportFiles.ContentType(formato!), "dre-extintores." + formato) : Results.Ok(report);
        });
    }
}
