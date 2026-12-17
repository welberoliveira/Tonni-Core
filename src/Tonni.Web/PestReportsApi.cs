using Tonni.Application;

namespace Tonni.Web;

internal static class PestReportsApi
{
    public static void MapPestReportsApi(this WebApplication app)
    {
        app.MapGet("/api/v1" + PestReports.FinanceDashboardPath,
            (PestReports reports, string? mes, string? regime, CancellationToken ct) => reports.ReadFinanceDashboardAsync(mes, regime, ct))
            .RequireAuthorization();
        app.MapGet("/api/v1" + PestReports.FinanceAnalysisPath, async Task<IResult> (PestReports reports, string? mes, string? servico,
            string? regiao, string? frequencia, string? tipoLocal, string? pagamento, string? formato, CancellationToken ct) =>
        {
            if (formato is not (null or "" or "csv")) throw new InvalidData("Selecione um formato de relatório válido.");
            var analysis = await reports.ReadFinanceAnalysisAsync(new(mes, servico, regiao, frequencia, tipoLocal, pagamento), formato == "csv", ct);
            return formato == "csv"
                ? Results.File(PestFinanceAnalysisOutput.Csv(analysis), PestFinanceAnalysisOutput.CsvType, PestFinanceAnalysisOutput.CsvName)
                : Results.Ok(analysis);
        }).RequireAuthorization();
        var api = app.MapGroup("/api/v1/relatorios/atendimento").RequireAuthorization();
        api.MapGet("/visoes", (PestReports reports) => reports.Tabs());
        api.MapGet("", async Task<IResult> (PestReports reports, string? visao, DateOnly? inicio, DateOnly? fim,
            string? cliente, string? origem, string? servico, string? responsavel, Guid? vendedor, Guid? ordem, string? cidade, string? uf,
            string? tipoLocal, string? local, string? situacao, string? data, int? page, string? formato, CancellationToken ct) =>
        {
            if (formato is not (null or "" or "csv" or "pdf")) throw new InvalidData("Selecione um formato de relatório válido.");
            var report = await reports.ReadAsync(new(visao, inicio, fim, cliente, origem, servico, responsavel, ordem, vendedor,
                cidade, uf, tipoLocal, local, situacao, data), page,
                formato is "csv" or "pdf", ct);
            return formato switch
            {
                "csv" => Results.File(PestReportOutput.Csv(report, reports.CanReadFinance), "text/csv; charset=utf-8", $"dedetizacao-{report.Filter.View}.csv"),
                "pdf" => Results.File(PestReportOutput.Pdf(report, reports.CanReadFinance), "application/pdf", $"dedetizacao-{report.Filter.View}.pdf"),
                _ => Results.Ok(report)
            };
        });
        app.MapGet("/api/v1" + PestReports.ClientPath, async Task<IResult> (PestReports reports, DateOnly? inicio, DateOnly? fim, bool? todos,
            string? nome, string? tipo, string? cidade, string? uf, int? page, string? formato, CancellationToken ct) =>
        {
            if (formato is not (null or "" or "csv" or "pdf")) throw new InvalidData("Selecione um formato de relatório válido.");
            var report = await reports.ReadClientsAsync(new(inicio, fim, todos == true, nome, tipo, cidade, uf), page, formato is "csv" or "pdf", ct);
            return formato switch
            {
                "csv" => Results.File(PestClientReportOutput.Csv(report), "text/csv; charset=utf-8", PestClientReportOutput.FileName + ".csv"),
                "pdf" => Results.File(PestClientReportOutput.Pdf(report), "application/pdf", PestClientReportOutput.FileName + ".pdf"),
                _ => Results.Ok(report)
            };
        }).RequireAuthorization();
        app.MapGet("/api/v1" + PestReports.OriginPath, async Task<IResult> (PestReports reports, DateOnly? inicio, DateOnly? fim,
            bool? todos, string? origem, string? q, int? page, string? formato, CancellationToken ct) =>
        {
            if (formato is not (null or "" or "csv" or "pdf")) throw new InvalidData("Selecione um formato de relatório válido.");
            var report = await reports.ReadOriginsAsync(new(inicio, fim, todos == true, origem, q), page, formato is "csv" or "pdf", ct);
            return formato switch
            {
                "csv" => Results.File(PestOriginReportOutput.Csv(report), "text/csv; charset=utf-8", PestOriginReportOutput.FileName + ".csv"),
                "pdf" => Results.File(PestOriginReportOutput.Pdf(report), "application/pdf", PestOriginReportOutput.FileName + ".pdf"),
                _ => Results.Ok(report)
            };
        }).RequireAuthorization();
        var costs = app.MapGroup("/api/v1" + PestReports.ProductCostPath).RequireAuthorization();
        costs.MapGet("", async Task<IResult> (PestReports reports, DateOnly? inicio, DateOnly? fim, int? page, string? formato, CancellationToken ct) =>
        {
            if (formato is not (null or "" or "csv" or "pdf")) throw new InvalidData("Selecione um formato de relatório válido.");
            var report = await reports.ReadProductCostsAsync(inicio, fim, page, formato is "csv" or "pdf", ct);
            return formato switch
            {
                "csv" => Results.File(PestProductCostOutput.Csv(report), "text/csv; charset=utf-8", PestProductCostOutput.FileName + ".csv"),
                "pdf" => Results.File(PestProductCostOutput.Pdf(report), "application/pdf", PestProductCostOutput.FileName + ".pdf"),
                _ => Results.Ok(report)
            };
        });
        var services = costs.MapGroup("/servicos");
        services.MapGet("", (PestReports reports, bool? arquivados, CancellationToken ct) => reports.ServiceCostsAsync(arquivados == true, ct));
        services.MapGet("/{id:guid}", (PestReports reports, Guid id, CancellationToken ct) => reports.ServiceCostAsync(id, ct));
        services.MapPost("", async (PestReports reports, PestServiceCostInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await reports.SaveServiceCostAsync(null, input, ct);
            return Results.Created(request.PathBase + "/api/v1" + PestReports.ProductCostPath + $"/servicos/{id:D}", new { id });
        });
        services.MapPut("/{id:guid}", async (PestReports reports, Guid id, PestServiceCostInput input, CancellationToken ct) =>
        {
            await reports.SaveServiceCostAsync(id, input, ct);
            return Results.NoContent();
        });
        services.MapPost("/{id:guid}/situacao", async (PestReports reports, Guid id, int version, bool active, CancellationToken ct) =>
        {
            await reports.SetServiceCostActiveAsync(id, version, active, ct);
            return Results.NoContent();
        });
    }
}
