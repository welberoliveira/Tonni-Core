using System.Text.Json;
using Tonni.Application;
using Tonni.Web.Pages;

namespace Tonni.Web;

internal static class SolarSalesApi
{
    private sealed record StateInput(int Version, string Action, string? Note);
    private sealed record ActiveInput(int Version, bool Active);
    private sealed record OperationInput(int Version, Guid? Premise, DateOnly? Due);
    private sealed record PremiseLink(int Version, Guid Premise);

    internal static void MapSolarSalesApi(this WebApplication app)
    {
        app.MapGet("/api/v1/painel/comercial", (HttpResponse response, SolarSales sales, string? mes, string? visao, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "private, no-store";
            return sales.CommercialDashboardAsync(mes, visao, ct);
        }).RequireAuthorization();
        app.MapGet("/api/v1/relatorios/comercial", async (HttpResponse response, SolarSales sales, string? etapa, string? origem, Guid? responsavel,
            DateOnly? inicio, DateOnly? fim, int? p, string? formato, CancellationToken ct) =>
        {
            if (formato is not (null or "" or "csv" or "pdf")) throw new InvalidData("Selecione CSV ou PDF para exportar.");
            response.Headers.CacheControl = "private, no-store";
            var report = await sales.ReadRadarAsync(new(etapa, origem, responsavel, inicio, fim), p ?? 1, formato is "csv" or "pdf", ct);
            return formato switch
            {
                "csv" => Results.File(SolarRadarOutput.Csv(report), "text/csv; charset=utf-8", "energia-solar-radar.csv"),
                "pdf" => Results.File(SolarRadarOutput.Pdf(report), "application/pdf", "energia-solar-radar.pdf"),
                _ => Results.Ok(report)
            };
        }).RequireAuthorization();
        var units = app.MapGroup("/api/v1/unidades").RequireAuthorization();
        units.MapGet("", (SolarSales sales, string? q, Guid? cliente, bool? arquivados, int? p, CancellationToken ct) =>
            sales.ListUnitsAsync(q, cliente, arquivados ?? false, p ?? 1, ct));
        units.MapGet("/{id:guid}", (SolarSales sales, Guid id, CancellationToken ct) => sales.ReadUnitAsync(id, ct));
        units.MapPost("", async (SolarSales sales, HttpRequest request, CancellationToken ct) =>
        {
            var (input, file) = await ReadAsync<SolarUnitInput>(request, ct);
            var id = await sales.SaveUnitAsync(null, input, file, ct);
            return Results.Created($"{request.PathBase}/api/v1/unidades/{id:D}", new { id });
        }).Accepts<SolarUnitInput>("application/json", "multipart/form-data");
        units.MapPut("/{id:guid}", async (SolarSales sales, HttpRequest request, Guid id, CancellationToken ct) =>
        {
            var (input, file) = await ReadAsync<SolarUnitInput>(request, ct);
            await sales.SaveUnitAsync(id, input, file, ct);
            return Results.NoContent();
        }).Accepts<SolarUnitInput>("application/json", "multipart/form-data");
        units.MapPost("/{id:guid}/situacao", async (SolarSales sales, Guid id, ActiveInput input, CancellationToken ct) =>
        {
            await sales.SetUnitActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
        units.MapGet("/{id:guid}/conta", async (SolarSales sales, Guid id, CancellationToken ct) =>
        {
            var file = await sales.DownloadBillAsync(id, null, ct);
            return Results.File(file.Content, file.Media, file.Name);
        });

        var premises = app.MapGroup("/api/v1/consumo").RequireAuthorization();
        premises.MapGet("", (SolarSales sales, Guid? unidade, string? q, string? situacao, int? p, CancellationToken ct) =>
            sales.ListPremisesAsync(unidade, q, situacao, p ?? 1, ct));
        premises.MapGet("/{id:guid}", (SolarSales sales, Guid id, CancellationToken ct) => sales.ReadPremiseAsync(id, ct));
        premises.MapPost("/previa", (SolarSales sales, SolarPremiseInput input, CancellationToken ct) => sales.PreviewPremiseAsync(input, ct));
        premises.MapPost("", async (SolarSales sales, HttpRequest request, CancellationToken ct) =>
        {
            var (input, file) = await ReadAsync<SolarPremiseInput>(request, ct);
            var id = await sales.SavePremiseAsync(null, input, file, ct);
            return Results.Created($"{request.PathBase}/api/v1/consumo/{id:D}", new { id });
        }).Accepts<SolarPremiseInput>("application/json", "multipart/form-data");
        premises.MapPut("/{id:guid}", async (SolarSales sales, HttpRequest request, Guid id, CancellationToken ct) =>
        {
            var (input, file) = await ReadAsync<SolarPremiseInput>(request, ct);
            await sales.SavePremiseAsync(id, input, file, ct);
            return Results.NoContent();
        }).Accepts<SolarPremiseInput>("application/json", "multipart/form-data");
        premises.MapPost("/{id:guid}/situacao", async (SolarSales sales, Guid id, StateInput input, CancellationToken ct) =>
        {
            await sales.SetPremiseStateAsync(id, input.Version, input.Action, ct);
            return Results.NoContent();
        });
        premises.MapGet("/{id:guid}/conta", async (SolarSales sales, Guid id, CancellationToken ct) =>
        {
            var view = await sales.ReadPremiseAsync(id, ct);
            var file = await sales.DownloadBillAsync(view.Record.UnitId, id, ct);
            return Results.File(file.Content, file.Media, file.Name);
        });

        var opportunities = app.MapGroup("/api/v1/oportunidades").RequireAuthorization();
        opportunities.MapGet("", async (SolarSales sales, string? q, string? situacao, string? origem, Guid? responsavel, Guid? unidade,
            int? p, DateOnly? inicio, DateOnly? fim, Guid? campanha, CancellationToken ct) =>
        {
            var filter = new SolarOpportunityFilter(q, situacao, origem, responsavel, unidade, p ?? 1, inicio, fim, campanha);
            return new { Result = await sales.ListOpportunitiesAsync(filter, ct), Totals = await sales.TotalsAsync(filter, ct) };
        });
        opportunities.MapGet("/{id:guid}", (SolarSales sales, Guid id, CancellationToken ct) => sales.ReadOpportunityAsync(id, ct));
        opportunities.MapGet("/{id:guid}/historico", (SolarSales sales, Guid id, CancellationToken ct) => sales.HistoryAsync(id, ct));
        opportunities.MapPost("", async (SolarSales sales, SolarOpportunityInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await sales.SaveOpportunityAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/oportunidades/{id:D}", new { id });
        });
        opportunities.MapPut("/{id:guid}", async (SolarSales sales, Guid id, SolarOpportunityInput input, CancellationToken ct) =>
        {
            await sales.SaveOpportunityAsync(id, input, ct);
            return Results.NoContent();
        });
        opportunities.MapPost("/{id:guid}/situacao", async (SolarSales sales, Guid id, StateInput input, CancellationToken ct) =>
        {
            await sales.MoveAsync(id, input.Version, input.Action, input.Note, ct);
            return Results.NoContent();
        });
        opportunities.MapPost("/{id:guid}/operacao", async (SolarSales sales, Guid id, OperationInput input, HttpRequest request, CancellationToken ct) =>
        {
            var order = await sales.OpenWorkAsync(id, input.Version, input.Premise, input.Due, ct);
            return Results.Created($"{request.PathBase}/api/v1/ordens/{order:D}", new { id = order });
        });
        opportunities.MapPost("/{id:guid}/premissas", async (SolarSales sales, Guid id, PremiseLink input, CancellationToken ct) =>
        {
            await sales.AttachPremiseAsync(id, input.Version, input.Premise, ct);
            return Results.NoContent();
        });
    }

    internal static async Task<(T Data, SolarFileInput? Attachment)> ReadAsync<T>(HttpRequest request, CancellationToken ct) where T : class
    {
        try
        {
            if (request.HasJsonContentType())
                return (await request.ReadFromJsonAsync<T>(ct) ?? throw new InvalidData("Informe os dados do cadastro."), null);
            if (!request.HasFormContentType) throw new InvalidData("Envie os dados em JSON ou formulário com anexo.");
            var form = await request.ReadFormAsync(ct);
            var values = form["dados"].ToString();
            if (values.Length is 0 or > 8192 || form.Files.Count > 1) throw new InvalidData("Envie os dados do cadastro e até um anexo.");
            var data = JsonSerializer.Deserialize<T>(values, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                ?? throw new InvalidData("Informe os dados do cadastro.");
            return (data, await SolarUnitFormModel.ReadAttachmentAsync(form.Files.FirstOrDefault(), ct));
        }
        catch (JsonException) { throw new InvalidData("Confira o formato JSON dos dados do cadastro."); }
    }
}
