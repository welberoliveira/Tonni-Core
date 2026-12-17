using Tonni.Application;

namespace Tonni.Web;

internal static class RentalManagementReportsApi
{
    private sealed record FavoriteChange(bool? Favorito);
    private sealed record AdjustmentStatus(int Version, bool Active);

    public static void MapRentalManagementReportsApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + RentalManagementReports.Path).RequireAuthorization();
        api.MapGet("/visoes", (RentalManagementReports reports) => reports.Tabs());
        var adjustments = api.MapGroup("/ajustes-dre");
        adjustments.MapGet("", (RentalManagementReports reports, string? q, bool? arquivados, int? p, CancellationToken ct) =>
            reports.DreAdjustmentsAsync(q, arquivados ?? false, p ?? 1, ct));
        adjustments.MapGet("/{id:guid}", (RentalManagementReports reports, Guid id, CancellationToken ct) => reports.ReadDreAdjustmentAsync(id, ct));
        adjustments.MapPost("", async (RentalManagementReports reports, RentalDreAdjustmentInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await reports.SaveDreAdjustmentAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{RentalManagementReports.DreAdjustmentsPath}/{id:D}", new { id });
        });
        adjustments.MapPut("/{id:guid}", async (RentalManagementReports reports, Guid id, RentalDreAdjustmentInput input, CancellationToken ct) =>
        {
            await reports.SaveDreAdjustmentAsync(id, input, ct);
            return Results.NoContent();
        });
        adjustments.MapPut("/{id:guid}/situacao", async (RentalManagementReports reports, Guid id, AdjustmentStatus input, CancellationToken ct) =>
        {
            await reports.SetDreAdjustmentActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
        api.MapGet("/favoritos", (RentalManagementReports reports, CancellationToken ct) => reports.FavoritesAsync(ct));
        api.MapPut("/favoritos/{view}", async (RentalManagementReports reports, string view, FavoriteChange input, CancellationToken ct) =>
        {
            if (!input.Favorito.HasValue) throw new InvalidData("Informe se o relatório deve ficar nos favoritos.");
            await reports.SetFavoriteAsync(view, input.Favorito.Value, ct);
            return Results.NoContent();
        });
        api.MapGet("", async Task<IResult> (RentalManagementReports reports, string? visao, DateOnly? inicio, DateOnly? fim,
            Guid? equipamento, string? situacao, int? pagina, string? formato, string? q, string? tipo, string? categoria, Guid? conta,
            Guid? cliente, int? horizonte, string? classe, CancellationToken ct) =>
        {
            if (formato is not (null or "" or "csv" or "pdf")) throw new InvalidData("Selecione um formato de relatório válido.");
            var data = await reports.ReadAsync(visao, inicio, fim, equipamento, situacao, pagina, formato is "csv" or "pdf", ct,
                selection: new(q, tipo, categoria, conta, cliente, situacao, horizonte, classe));
            return formato switch
            {
                "csv" => Results.File(RentalManagementReportOutput.Csv(data), "text/csv; charset=utf-8", $"locacao-{data.Filter.View}.csv"),
                "pdf" => Results.File(RentalManagementReportOutput.Pdf(data), "application/pdf", $"locacao-{data.Filter.View}.pdf"),
                _ => Results.Ok(data)
            };
        });
    }
}
