using Tonni.Application;

namespace Tonni.Web;

internal sealed record SecurityOrderReportPage(SecurityOrderFilter Filter, string Branch, int Total, int Page, int Size,
    IReadOnlyDictionary<string, int> StatusCounts, IReadOnlyList<SecurityOrderBreakdown> Breakdown, IEnumerable<SecurityOrderReportRow> Rows,
    SecurityVisitTimingTotals Timing);


internal static class SecurityApi
{
    private sealed record VersionInput(int Version);

    public static void MapSecurityApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization();
        var subscription = api.MapGroup(SecuritySubscriptionPortal.Path);
        subscription.MapGet("", (SecuritySubscriptionPortal service, int? p, CancellationToken ct) => service.ListAsync(p ?? 1, ct));
        subscription.MapPost("/previa", (SecuritySubscriptionPortal service, SecuritySubscriptionInput input, CancellationToken ct) =>
            service.PreviewAsync(input, ct));
        subscription.MapPost("/solicitacoes", async (SecuritySubscriptionPortal service, SecuritySubscriptionInput input, CancellationToken ct) =>
            Results.Ok(await service.RequestAsync(input, ct)));
        subscription.MapPost("/solicitacoes/{id:guid}/cancelar", async (SecuritySubscriptionPortal service, Guid id, VersionInput input, CancellationToken ct) =>
        {
            await service.CancelAsync(id, input.Version, ct);
            return Results.NoContent();
        });
        api.MapPost("/clientes/com-equipamentos", async (SecurityClientEquipmentRegistration service, SecurityClientRegistrationInput input,
            HttpRequest request, CancellationToken ct) =>
        {
            var result = await service.RegisterAsync(input, ct);
            return Results.Created($"{request.PathBase}/api/v1/clientes/{result.ClientId:D}", result);
        });
        api.MapGet(SecurityServiceCatalog.Path, (SecurityServiceCatalog service, string? q, bool? arquivados, int? page, int? size, CancellationToken ct) =>
            service.ListAsync(q, arquivados == true, Offset(page, size), Size(size), ct));
        api.MapGet(SecurityServiceCatalog.Path + "/{id:guid}", (SecurityServiceCatalog service, Guid id, CancellationToken ct) => service.GetAsync(id, ct));
        api.MapPost(SecurityServiceCatalog.Path, async (SecurityServiceCatalog service, SecurityServiceInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created(request.PathBase + "/api/v1" + SecurityServiceCatalog.Path + $"/{id:D}", new { id });
        });
        api.MapPut(SecurityServiceCatalog.Path + "/{id:guid}", async (SecurityServiceCatalog service, Guid id, SecurityServiceInput input, CancellationToken ct) =>
        { await service.SaveAsync(id, input, ct); return Results.NoContent(); });
        api.MapPost(SecurityServiceCatalog.Path + "/{id:guid}/situacao", async (SecurityServiceCatalog service, Guid id, RecordState input, CancellationToken ct) =>
        { await service.SetActiveAsync(id, input.Active, input.Version, ct); return Results.NoContent(); });

        api.MapGet("/unidades", (SecurityOperations service, string? q, bool? arquivados, int? page, int? size, CancellationToken ct) =>
            service.SitesAsync(q, arquivados == true, Offset(page, size), Size(size), ct));
        api.MapGet("/unidades/{id:guid}", (SecurityOperations service, Guid id, CancellationToken ct) => service.SiteAsync(id, ct));
        api.MapPost("/unidades", async (SecurityOperations service, SecuritySiteInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveSiteAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/unidades/{id}", new { id });
        });
        api.MapPut("/unidades/{id:guid}", async (SecurityOperations service, Guid id, SecuritySiteInput input, CancellationToken ct) =>
        { await service.SaveSiteAsync(id, input, ct); return Results.NoContent(); });
        api.MapPost("/unidades/{id:guid}/situacao", async (SecurityOperations service, Guid id, RecordState input, CancellationToken ct) =>
        { await service.SetSiteActiveAsync(id, input.Active, input.Version, ct); return Results.NoContent(); });

        api.MapGet("/instalacoes", (SecurityOperations service, string? q, Guid? unidade, bool? arquivados, int? page, int? size, CancellationToken ct) =>
            service.SystemsAsync(q, unidade, arquivados == true, Offset(page, size), Size(size), ct));
        api.MapGet("/instalacoes/{id:guid}", (SecurityOperations service, Guid id, CancellationToken ct) => service.SystemAsync(id, ct));
        api.MapPost("/instalacoes", async (SecurityOperations service, SecuritySystemInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveSystemAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/instalacoes/{id}", new { id });
        });
        api.MapPut("/instalacoes/{id:guid}", async (SecurityOperations service, Guid id, SecuritySystemInput input, CancellationToken ct) =>
        { await service.SaveSystemAsync(id, input, ct); return Results.NoContent(); });
        api.MapPost("/instalacoes/{id:guid}/situacao", async (SecurityOperations service, Guid id, RecordState input, CancellationToken ct) =>
        { await service.SetSystemActiveAsync(id, input.Active, input.Version, ct); return Results.NoContent(); });

        api.MapGet("/equipamentos", (SecurityAssets service, string? q, Guid? cliente, Guid? unidade, Guid? sistema, string? situacao,
            bool? arquivados, int? page, int? size, CancellationToken ct) =>
            service.ListAsync(SecurityAssetFilter.FromQuery(q, cliente, unidade, sistema, situacao, arquivados == true), Offset(page, size), Size(size), ct));
        api.MapGet("/equipamentos/campos", (SecurityAssets service, CancellationToken ct) => service.FormConfigurationAsync(ct));
        api.MapGet("/equipamentos/{id:guid}", (SecurityAssets service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct));
        api.MapPost("/equipamentos", async (SecurityAssets service, SecurityAssetInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/equipamentos/{id}", new { id });
        });
        api.MapPut("/equipamentos/{id:guid}", async (SecurityAssets service, Guid id, SecurityAssetInput input, CancellationToken ct) =>
        { await service.SaveAsync(id, input, ct); return Results.NoContent(); });
        api.MapPost("/equipamentos/{id:guid}/situacao", async (SecurityAssets service, Guid id, RecordState input, CancellationToken ct) =>
        { await service.SetActiveAsync(id, input.Active, input.Version, ct); return Results.NoContent(); });

        api.MapGet("/ocorrencias", (SecurityOperations service, string? q, string? status, Guid? unidade, int? page, int? size, CancellationToken ct) =>
            service.OccurrencesAsync(q, status, unidade, false, Offset(page, size), Size(size), ct));
        api.MapGet("/ocorrencias/{id:guid}", (SecurityOperations service, Guid id, CancellationToken ct) => service.OccurrenceAsync(id, ct));
        api.MapGet("/ocorrencias/{id:guid}/historico", (SecurityOperations service, Guid id, CancellationToken ct) => service.HistoryAsync(id, ct));
        api.MapPost("/ocorrencias", async (SecurityOperations service, OccurrenceInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveOccurrenceAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/ocorrencias/{id}", new { id });
        });
        api.MapPut("/ocorrencias/{id:guid}", async (SecurityOperations service, Guid id, OccurrenceInput input, CancellationToken ct) =>
        { await service.SaveOccurrenceAsync(id, input, ct); return Results.NoContent(); });
        api.MapPost("/ocorrencias/{id:guid}/encaminhar", async (SecurityOperations service, Guid id, TriageInput input, CancellationToken ct) =>
            Results.Ok(new { orderId = await service.TriageAsync(id, input, ct) }));
        api.MapPost("/ocorrencias/{id:guid}/resolver", async (SecurityOperations service, Guid id, Resolution input, CancellationToken ct) =>
        { await service.ResolveAsync(id, input.Version, input.Note, ct); return Results.NoContent(); });
        api.MapPost("/ocorrencias/{id:guid}/reabrir", async (SecurityOperations service, Guid id, Reopening input, CancellationToken ct) =>
        { await service.ReopenAsync(id, input.Version, input.Reason, ct); return Results.NoContent(); });

        api.MapGet("/integracao-central", (SecurityOperations service, string? q, int? page, int? size, CancellationToken ct) =>
            service.OccurrencesAsync(q, null, null, true, Offset(page, size), Size(size), ct));
        api.MapPost("/integracao-central", async (SecurityOperations service, MonitoringInput input, HttpRequest request, CancellationToken ct) =>
        {
            var receipt = await service.ReceiveAsync(input, ct);
            return receipt.Repeated ? Results.Ok(receipt) : Results.Created($"{request.PathBase}/api/v1/ocorrencias/{receipt.OccurrenceId}", receipt);
        });

        api.MapGet("/pecas", (SecurityInventory service, string? q, bool? arquivados, int? page, int? size, CancellationToken ct) =>
            service.ListAsync(q, arquivados == true, Offset(page, size), Size(size), ct));
        api.MapGet("/pecas/{id:guid}", (SecurityInventory service, Guid id, CancellationToken ct) => service.GetAsync(id, ct));
        api.MapPost("/pecas", async (SecurityInventory service, SecurityPartInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/pecas/{id}", new { id });
        });
        api.MapPut("/pecas/{id:guid}", async (SecurityInventory service, Guid id, SecurityPartInput input, CancellationToken ct) =>
        { await service.SaveAsync(id, input, ct); return Results.NoContent(); });
        api.MapPost("/pecas/{id:guid}/situacao", async (SecurityInventory service, Guid id, RecordState input, CancellationToken ct) =>
        { await service.SetActiveAsync(id, input.Active, input.Version, ct); return Results.NoContent(); });
        api.MapGet("/pecas/{id:guid}/movimentos", (SecurityInventory service, Guid id, int? page, int? size, CancellationToken ct) =>
            service.HistoryAsync(id, null, Offset(page, size), Size(size), ct));
        api.MapPost("/pecas/{id:guid}/movimentos", (SecurityInventory service, Guid id, SecurityMovementInput input, CancellationToken ct) =>
            service.MoveAsync(id, input, ct));
        api.MapGet("/ordens/carteira", (WorkService service, string? q, string? situacao, string? tipo, string? periodo,
            string? ordenar, int? page, int? size, CancellationToken ct) => service.SecurityOrderDirectoryAsync(
                new(q, situacao, tipo, periodo, ordenar), Offset(page, size), Size(size), ct));
        api.MapPost("/ordens/clientes/pesquisar", (CompanyService service, Access access, OrderClientSearch input, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            input.RequireFormContext(access);
            return service.SearchSecurityOrderClientsAsync(input.Q, input.Page ?? 1, ct);
        }).WithName("PesquisarClientesDaOrdemSeguranca");
        api.MapPost("/ordens/{id:guid}/iniciar-execucao", async (WorkService service, Guid id, RecordVersion input, CancellationToken ct) =>
        {
            await service.StartSecurityOrderAsync(id, input.Version, ct);
            return Results.NoContent();
        });
        api.MapGet("/ordens/{id:guid}/pecas", (SecurityInventory service, Guid id, int? page, int? size, CancellationToken ct) =>
            service.HistoryAsync(null, id, Offset(page, size), Size(size), ct));

        api.MapGet("/historico", (SecurityAnalytics service, Guid? unidade, Guid? sistema, DateOnly inicio, DateOnly fim, int? page, int? size,
            string? tipo, Guid? equipamento, CancellationToken ct) => service.HistoryAsync(unidade, sistema, inicio, fim, Offset(page, size), Size(size), ct, tipo, equipamento));
        api.MapGet("/desempenho", (SecurityAnalytics service, Access access, Guid? filial, Guid? unidade, Guid? tecnico, string? categoria,
            DateOnly inicio, DateOnly fim, CancellationToken ct) => service.PerformanceAsync(filial ?? access.BranchId, unidade, tecnico, categoria, inicio, fim, false, ct));
        api.MapGet(SecurityAssetFields.Path, (WorkService work, CancellationToken ct) => work.ReadSecurityAssetFieldsAsync(ct));
        api.MapPut(SecurityAssetFields.Path, async (WorkService work, SecurityAssetFieldConfiguration input, CancellationToken ct) =>
        {
            await work.SaveSecurityAssetFieldsAsync(input, ct);
            return Results.NoContent();
        });
        api.MapGet(WorkService.SecurityEquipmentSettingsPath, (WorkService work, CancellationToken ct) => work.ReadSecurityEquipmentConfigurationAsync(ct));
        api.MapPut(WorkService.SecurityEquipmentSettingsPath, async (WorkService work, SecurityEquipmentConfiguration input, CancellationToken ct) =>
        {
            await work.SaveSecurityEquipmentConfigurationAsync(input, ct);
            return Results.NoContent();
        });
        api.MapGet(WorkService.SecurityPhotoLocationPath, (WorkService work, CancellationToken ct) => work.ReadSecurityPhotoLocationAsync(ct));
        api.MapPut(WorkService.SecurityPhotoLocationPath, async (WorkService work, SecurityPhotoLocationConfiguration input, CancellationToken ct) =>
        {
            await work.SaveSecurityPhotoLocationAsync(input, ct);
            return Results.NoContent();
        });
        api.MapGet(SecurityVisitTiming.Path, (WorkService work, CancellationToken ct) => work.ReadSecurityVisitTimingAsync(ct));
        api.MapPut(SecurityVisitTiming.Path, async (WorkService work, SecurityVisitTimingConfiguration input, CancellationToken ct) =>
        {
            await work.SaveSecurityVisitTimingAsync(input, ct);
            return Results.NoContent();
        });
        api.MapGet("/relatorios/ordens", async (SecurityOrderReports service, Guid? filial, DateOnly? inicio, DateOnly? fim, string? data,
            string? situacao, string? tipo, Guid? tecnico, string? formato, int? page, int? size, CancellationToken ct) =>
        {
            var filter = service.Filters(filial, inicio, fim, data, situacao, tipo, tecnico);
            var format = SecurityOrderReportOutput.Format(formato);
            var report = await service.ReadAsync(filter, format is not null, ct);
            if (format is not null)
            {
                var file = SecurityOrderReportOutput.File(report, filter, format);
                return Results.File(file.Content, file.Type, file.Name);
            }
            var length = Size(size);
            var offset = Offset(page, size);
            return Results.Ok(new SecurityOrderReportPage(filter, report.Branch, report.Rows.Count, offset / length + 1, length,
                report.StatusCounts, report.Breakdown, report.Rows.Skip(offset).Take(length), report.Timing));
        }).WithName("ConsultarRelatorioOrdensSeguranca").Produces<SecurityOrderReportPage>()
            .WithDescription("Consulta as ordens e indicadores da filial autorizada. Informe formato=xlsx ou formato=pdf para exportar todo o recorte.");

        api.MapGet("/checklists", (SecurityChecklists service, string? q, bool? arquivados, int? page, int? size, CancellationToken ct) =>
            service.ListAsync(q, arquivados == true, Offset(page, size), Size(size), ct));
        api.MapGet("/checklists/{id:guid}", (SecurityChecklists service, Guid id, int? revisao, CancellationToken ct) => service.GetAsync(id, revisao, ct));
        api.MapPost("/checklists", async (SecurityChecklists service, SecurityChecklistInput input, HttpRequest request, CancellationToken ct) =>
        { var id = await service.SaveAsync(null, input, ct); return Results.Created($"{request.PathBase}/api/v1/checklists/{id}", new { id }); });
        api.MapPut("/checklists/{id:guid}", async (SecurityChecklists service, Guid id, SecurityChecklistInput input, CancellationToken ct) =>
        { await service.SaveAsync(id, input, ct); return Results.NoContent(); });
        api.MapPost("/checklists/{id:guid}/situacao", async (SecurityChecklists service, Guid id, RecordState input, CancellationToken ct) =>
        { await service.SetActiveAsync(id, input.Active, input.Version, ct); return Results.NoContent(); });

        api.MapGet("/preventivas", (SecurityScheduling service, string? q, bool? arquivados, int? page, int? size, CancellationToken ct) =>
            service.PlansAsync(q, arquivados == true, Offset(page, size), Size(size), ct));
        api.MapGet("/preventivas/{id:guid}", (SecurityScheduling service, Guid id, CancellationToken ct) => service.PlanAsync(id, ct));
        api.MapPost("/preventivas", async (SecurityScheduling service, MaintenanceInput input, HttpRequest request, CancellationToken ct) =>
        { var id = await service.SavePlanAsync(null, input, ct); return Results.Created($"{request.PathBase}/api/v1/preventivas/{id}", new { id }); });
        api.MapPut("/preventivas/{id:guid}", async (SecurityScheduling service, Guid id, MaintenanceInput input, CancellationToken ct) =>
        { await service.SavePlanAsync(id, input, ct); return Results.NoContent(); });
        api.MapPost("/preventivas/{id:guid}/situacao", async (SecurityScheduling service, Guid id, RecordState input, CancellationToken ct) =>
        { await service.SetPlanActiveAsync(id, input.Active, input.Version, ct); return Results.NoContent(); });
        api.MapPost("/preventivas/{id:guid}/visitas", async (SecurityScheduling service, Guid id, RecordVersion input, HttpRequest request, CancellationToken ct) =>
        { var visit = await service.GenerateAsync(id, input.Version, ct); return Results.Created($"{request.PathBase}/api/v1/agenda/{visit}", new { id = visit }); });

        api.MapGet("/agenda", (SecurityScheduling service, DateOnly inicio, DateOnly fim, Guid? unidade, Guid? tecnico, Guid? plano, string? status,
            bool? semTecnico, int? page, int? size, CancellationToken ct) =>
            service.VisitsAsync(inicio, fim, unidade, tecnico, plano, status, Offset(page, size), Size(size), ct, semTecnico == true));
        api.MapGet("/agenda/{id:guid}", (SecurityScheduling service, Guid id, CancellationToken ct) => service.VisitAsync(id, ct));
        api.MapPost("/agenda", async (SecurityScheduling service, VisitInput input, HttpRequest request, CancellationToken ct) =>
        { var id = await service.SaveVisitAsync(null, input, ct); return Results.Created($"{request.PathBase}/api/v1/agenda/{id}", new { id }); });
        api.MapPut("/agenda/{id:guid}", async (SecurityScheduling service, Guid id, VisitInput input, CancellationToken ct) =>
        { await service.SaveVisitAsync(id, input, ct); return Results.NoContent(); });
        api.MapPost("/agenda/{id:guid}/cancelar", async (SecurityScheduling service, Guid id, RecordVersion input, CancellationToken ct) =>
        { await service.CancelAsync(id, input.Version, ct); return Results.NoContent(); });
        api.MapPost("/agenda/{id:guid}/ordem", async (SecurityScheduling service, Guid id, RecordVersion input, CancellationToken ct) =>
            Results.Ok(new { orderId = await service.OpenOrderAsync(id, input.Version, ct) }));
    }

    private static int Offset(int? page, int? size) => (Math.Clamp(page ?? 1, 1, 10000) - 1) * Size(size);
    private static int Size(int? size) => Math.Clamp(size ?? 25, 1, 100);
    internal sealed record RecordState(bool Active, int Version);
    internal sealed record RecordVersion(int Version);
    internal sealed record Resolution(int Version, string? Note);
    internal sealed record Reopening(int Version, string? Reason);
}
