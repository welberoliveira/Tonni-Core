using Tonni.Application;

namespace Tonni.Web;

internal static class ClimatePeriodReportsApi
{
    internal static void MapClimatePeriodReportsApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + ClimatePeriodReports.Path).RequireAuthorization();
        api.MapGet("", (ClimatePeriodReports service, string? q, bool? arquivados, int? p, int? tamanho, CancellationToken ct) =>
            service.ListAsync(q, arquivados ?? false, p ?? 1, tamanho ?? ClimatePeriodReports.DefaultSize, ct));
        api.MapGet("/ordens", (ClimatePeriodReports service, Guid cliente, DateOnly inicio, DateOnly fim, CancellationToken ct) =>
            service.CandidatesAsync(cliente, inicio, fim, ct));
        api.MapGet("/exemplo", async (ClimatePeriodReports service, CancellationToken ct) =>
            Results.File(await service.ExampleAsync(ct), "application/pdf", "exemplo-relatorio-do-periodo.pdf"));
        api.MapGet("/{id:guid}", (ClimatePeriodReports service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        api.MapPost("", async (ClimatePeriodReports service, ClimatePeriodReportInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{ClimatePeriodReports.Path}/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ClimatePeriodReports service, Guid id, ClimatePeriodReportInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/arquivar", async (ClimatePeriodReports service, ClimatePeriodReportArchive input, CancellationToken ct) =>
        {
            await service.ArchiveAsync(input, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/previa", async (ClimatePeriodReports service, Guid id, HttpContext http, CancellationToken ct) =>
        {
            var result = await service.PreviewAsync(id, ct);
            http.Response.Headers["X-Tonni-Relatorio-Digest"] = result.Digest;
            http.Response.Headers["X-Tonni-Relatorio-Versao"] = result.Version.ToString();
            http.Response.Headers.CacheControl = "no-store";
            return Results.File(result.Content, "application/pdf");
        });
        api.MapPost("/{id:guid}/emitir", async (ClimatePeriodReports service, Guid id, ClimatePeriodReportCheck input, CancellationToken ct) =>
        {
            await service.IssueAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/pdf", async (ClimatePeriodReports service, Guid id, HttpContext http, CancellationToken ct) =>
        {
            var result = await service.DownloadAsync(id, ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.File(result.Content, "application/pdf", result.Name);
        });
    }
}
