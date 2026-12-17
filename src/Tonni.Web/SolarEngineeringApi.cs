using Tonni.Application;

namespace Tonni.Web;

internal static class SolarEngineeringApi
{
    private sealed record ActiveInput(int Version, bool Active);
    private sealed record SourceInput(SolarResourceInput? Input, string? Proof);
    private sealed record SizingAction(int Version, string Action);
    private sealed record ComparisonAction(int Version, string Action, Guid? Scenario);
    private sealed record ProposalAction(int Version, string Action);
    private sealed record MetaRevision(int Version);
    private sealed record ExportOperation(Guid Operacao);
    private sealed record CloseCompany(int Versao, string? Confirmacao);
    private sealed record RestoreCompany(Guid Empresa, int Versao);
    private sealed record MetaLeadConversion(int LeadVersion, SolarOpportunityInput? Opportunity);

    internal static void MapSolarEngineeringApi(this WebApplication app)
    {
        var meta = app.MapGroup("/api/v1" + SolarMetaConnections.Path).RequireAuthorization();
        meta.MapGet("", (SolarMetaConnections connections, CancellationToken ct) => connections.ReadAsync(ct));
        meta.MapPost("/verificar", (SolarMetaConnections connections, SolarMetaVerificationInput input, CancellationToken ct) =>
            connections.VerifyAsync(input, ct));
        meta.MapPut("", (SolarMetaConnections connections, SolarMetaConnectInput input, CancellationToken ct) =>
            connections.ConnectAsync(input, ct));
        meta.MapPost("/desconectar", (SolarMetaConnections connections, MetaRevision input, CancellationToken ct) =>
            connections.DisconnectAsync(input.Version, ct));
        app.MapGet("/api/v1" + SolarMetaConnections.ReportPath, (SolarMetaConnections connections, DateOnly? inicio, DateOnly? fim, CancellationToken ct) =>
            connections.ReportAsync(inicio, fim, ct)).RequireAuthorization();

        app.MapGet("/api/v1" + SolarMetaConnections.PostsPath, (SolarMetaConnections connections, string? depois, CancellationToken ct) =>
            connections.PublicationsAsync(depois, ct)).RequireAuthorization();
        var inbox = app.MapGroup("/api/v1" + SolarMetaConnections.InboxPath).RequireAuthorization();
        inbox.MapGet("", (SolarMetaConnections connections, string? q, string? situacao, int? p, CancellationToken ct) =>
            connections.ListInboxAsync(q, situacao, p ?? 1, ct));
        inbox.MapGet("/formularios", (SolarMetaConnections connections, string? depois, CancellationToken ct) => connections.FormsAsync(depois, ct));
        inbox.MapGet("/previa", (SolarMetaConnections connections, string formulario, string? depois, CancellationToken ct) =>
            connections.PreviewLeadsAsync(formulario, depois, ct));
        inbox.MapPost("/importar", (SolarMetaConnections connections, SolarMetaImport input, CancellationToken ct) => connections.ImportAsync(input, ct));
        inbox.MapGet("/{id:guid}", (SolarMetaConnections connections, Guid id, CancellationToken ct) => connections.ReadLeadAsync(id, ct));
        inbox.MapPost("/{id:guid}/situacao", async (SolarMetaConnections connections, Guid id, ActiveInput input, CancellationToken ct) =>
        {
            await connections.SetLeadArchivedAsync(id, input.Version, !input.Active, ct);
            return Results.NoContent();
        });
        inbox.MapPost("/{id:guid}/encaminhar", async (SolarMetaConnections connections, SolarSales sales, Guid id, MetaLeadConversion input, CancellationToken ct) =>
        {
            var data = input.Opportunity ?? throw new InvalidData("Informe os dados da oportunidade.");
            var opportunity = await connections.ConvertLeadAsync(id, input.LeadVersion, data, sales, ct);
            return Results.Ok(new { id = opportunity });
        });

        var exports = app.MapGroup("/api/v1" + SolarCompanyExports.Path).RequireAuthorization();
        exports.MapGet("", (SolarCompanyExports service, CancellationToken ct) => service.ReadAsync(ct));
        exports.MapPost("", async (SolarCompanyExports service, ExportOperation input, CancellationToken ct) =>
            Results.Accepted(value: new { id = await service.RequestAsync(input.Operacao, ct) }));
        exports.MapGet("/{id:guid}/arquivo", async (SolarCompanyExports service, Guid id, CancellationToken ct) =>
        {
            var package = await service.DownloadAsync(id, ct);
            return Results.File(package.Bytes, "application/zip", package.Name);
        });

        exports.MapGet("/encerrar", (SolarCompanyLifecycle service, CancellationToken ct) => service.ReadAsync(ct));
        exports.MapPost("/encerrar", async (SolarCompanyLifecycle service, CloseCompany input, CancellationToken ct) =>
        {
            await service.CloseAsync(input.Versao, input.Confirmacao, ct);
            return Results.NoContent();
        });
        var restore = app.MapGroup("/api/v1" + SolarCompanyLifecycle.RestorePath).RequireAuthorization();
        restore.MapGet("", (SolarCompanyLifecycle service, CancellationToken ct) => service.ListSuspendedAsync(ct));
        restore.MapPost("", async (SolarCompanyLifecycle service, RestoreCompany input, CancellationToken ct) =>
            Results.Ok(new { filial = await service.RestoreAsync(input.Empresa, input.Versao, ct) }));

        var plan = app.MapGroup("/api/v1" + SolarPlanPortal.Path).RequireAuthorization();
        plan.MapGet("", (SolarPlanPortal service, int? p, CancellationToken ct) => service.ReadAsync(p ?? 1, ct));
        plan.MapPost("/previa", (SolarPlanPortal service, SolarPlanRequest input, CancellationToken ct) => service.PreviewAsync(input, ct));
        plan.MapPost("/faturas", async (SolarPlanPortal service, SolarPlanRequest input, CancellationToken ct) =>
            Results.Ok(new { id = await service.RequestAsync(input, ct) }));
        plan.MapGet("/faturas/{id:guid}", (SolarPlanPortal service, Guid id, CancellationToken ct) => service.InvoiceAsync(id, ct));
        plan.MapPost("/faturas/{id:guid}/cancelar", async (SolarPlanPortal service, Guid id, MetaRevision input, CancellationToken ct) =>
            Results.Ok(new { alterada = await service.CancelInvoiceAsync(id, input.Version, ct) }));
        plan.MapPost("/faturas/{id:guid}/cancelar-assinatura", async (SolarPlanPortal service, Guid id, MetaRevision input, CancellationToken ct) =>
            Results.Ok(new { alterada = await service.CancelSubscriptionAsync(id, input.Version, ct) }));

        plan.MapGet("/modulos", (SolarPlanModules modules, CancellationToken ct) => modules.ReadAsync(ct));
        plan.MapPost("/cupons", (SolarPlanModules modules, SolarCouponRedeem input, CancellationToken ct) => modules.RedeemAsync(input, ct));

        var tracking = app.MapGroup("/api/v1" + SolarEngineering.TrackingSettingsPath).RequireAuthorization();
        tracking.MapGet("", (SolarEngineering engineering, CancellationToken ct) => engineering.TrackingOverviewAsync(ct));
        tracking.MapPut("", (SolarEngineering engineering, SolarProposalTrackingSettings input, CancellationToken ct) =>
            engineering.SaveTrackingSettingsAsync(input, ct));

        var catalog = app.MapGroup("/api/v1/catalogo").RequireAuthorization();
        catalog.MapGet("", (SolarEngineering engineering, string? q, string? categoria, bool? arquivados, int? p, CancellationToken ct) =>
            engineering.ListItemsAsync(q, categoria, arquivados ?? false, p ?? 1, ct));
        catalog.MapGet("/{id:guid}", (SolarEngineering engineering, Guid id, CancellationToken ct) => engineering.ReadItemAsync(id, ct));
        catalog.MapPost("", async (SolarEngineering engineering, SolarCatalogInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await engineering.SaveItemAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/catalogo/{id:D}", new { id });
        });
        catalog.MapPut("/{id:guid}", async (SolarEngineering engineering, Guid id, SolarCatalogInput input, CancellationToken ct) =>
        {
            await engineering.SaveItemAsync(id, input, ct);
            return Results.NoContent();
        });
        catalog.MapPost("/{id:guid}/situacao", async (SolarEngineering engineering, Guid id, ActiveInput input, CancellationToken ct) =>
        {
            await engineering.SetItemActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });

        var sources = app.MapGroup("/api/v1/irradiancia").RequireAuthorization();
        sources.MapGet("", (SolarEngineering engineering, string? q, string? origem, bool? arquivados, int? p, CancellationToken ct) =>
            engineering.ListSourcesAsync(q, origem, arquivados ?? false, p ?? 1, ct));
        sources.MapGet("/{id:guid}", (SolarEngineering engineering, Guid id, CancellationToken ct) => engineering.ReadSourceAsync(id, ct));
        sources.MapPost("/previa", (SolarEngineering engineering, SolarResourceInput input, CancellationToken ct) => engineering.PreviewSourceAsync(null, input, ct));
        sources.MapPost("/{id:guid}/previa", (SolarEngineering engineering, Guid id, SolarResourceInput input, CancellationToken ct) => engineering.PreviewSourceAsync(id, input, ct));
        sources.MapPost("", async (SolarEngineering engineering, SourceInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await engineering.SaveSourceAsync(null, input.Input ?? throw new InvalidData("Informe os dados da fonte."), input.Proof, ct);
            return Results.Created($"{request.PathBase}/api/v1/irradiancia/{id:D}", new { id });
        });
        sources.MapPut("/{id:guid}", async (SolarEngineering engineering, Guid id, SourceInput input, CancellationToken ct) =>
        {
            await engineering.SaveSourceAsync(id, input.Input ?? throw new InvalidData("Informe os dados da fonte."), input.Proof, ct);
            return Results.NoContent();
        });
        sources.MapPost("/{id:guid}/situacao", async (SolarEngineering engineering, Guid id, ActiveInput input, CancellationToken ct) =>
        {
            await engineering.SetSourceActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });

        var sizing = app.MapGroup("/api/v1/dimensionamento").RequireAuthorization();
        sizing.MapGet("", (SolarEngineering engineering, Guid? ordem, string? q, bool? arquivados, int? p, CancellationToken ct) =>
            engineering.ListSizingAsync(ordem, q, arquivados ?? false, p ?? 1, ct));
        sizing.MapGet("/{id:guid}", (SolarEngineering engineering, Guid id, CancellationToken ct) => engineering.ReadSizingAsync(id, ct));
        sizing.MapPost("/previa", (SolarEngineering engineering, SolarSizingInput input, CancellationToken ct) => engineering.PreviewSizingAsync(null, input, ct));
        sizing.MapPost("/{id:guid}/previa", (SolarEngineering engineering, Guid id, SolarSizingInput input, CancellationToken ct) => engineering.PreviewSizingAsync(id, input, ct));
        sizing.MapPost("", async (SolarEngineering engineering, SolarSizingInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await engineering.SaveSizingAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/dimensionamento/{id:D}", new { id });
        });
        sizing.MapPut("/{id:guid}", async (SolarEngineering engineering, Guid id, SolarSizingInput input, CancellationToken ct) =>
        {
            await engineering.SaveSizingAsync(id, input, ct);
            return Results.NoContent();
        });
        sizing.MapPost("/{id:guid}/situacao", async (SolarEngineering engineering, Guid id, SizingAction input, CancellationToken ct) =>
        {
            await engineering.UpdateSizingAsync(id, input.Version, input.Action, ct);
            return Results.NoContent();
        });

        var layouts = app.MapGroup("/api/v1/projeto-tecnico").RequireAuthorization();
        layouts.MapGet("", (SolarEngineering engineering, Guid? ordem, string? q, bool? arquivados, int? p, CancellationToken ct) =>
            engineering.ListLayoutsAsync(ordem, q, arquivados ?? false, p ?? 1, ct));
        layouts.MapGet("/{id:guid}", (SolarEngineering engineering, Guid id, CancellationToken ct) => engineering.ReadLayoutAsync(id, ct));
        layouts.MapPost("/previa", (SolarEngineering engineering, SolarLayoutInput input, CancellationToken ct) => engineering.PreviewLayoutAsync(null, input, ct));
        layouts.MapPost("/{id:guid}/previa", (SolarEngineering engineering, Guid id, SolarLayoutInput input, CancellationToken ct) => engineering.PreviewLayoutAsync(id, input, ct));
        layouts.MapPost("", async (SolarEngineering engineering, HttpRequest request, CancellationToken ct) =>
        {
            var (input, attachment) = await SolarSalesApi.ReadAsync<SolarLayoutInput>(request, ct);
            var id = await engineering.SaveLayoutAsync(null, input, attachment, ct);
            return Results.Created($"{request.PathBase}/api/v1/projeto-tecnico/{id:D}", new { id });
        }).Accepts<SolarLayoutInput>("application/json", "multipart/form-data");
        layouts.MapPut("/{id:guid}", async (SolarEngineering engineering, Guid id, HttpRequest request, CancellationToken ct) =>
        {
            var (input, attachment) = await SolarSalesApi.ReadAsync<SolarLayoutInput>(request, ct);
            await engineering.SaveLayoutAsync(id, input, attachment, ct);
            return Results.NoContent();
        }).Accepts<SolarLayoutInput>("application/json", "multipart/form-data");
        layouts.MapPost("/{id:guid}/situacao", async (SolarEngineering engineering, Guid id, SizingAction input, CancellationToken ct) =>
        {
            await engineering.UpdateLayoutAsync(id, input.Version, input.Action, ct);
            return Results.NoContent();
        });
        layouts.MapGet("/{id:guid}/planta", async (SolarEngineering engineering, Guid id, CancellationToken ct) =>
        {
            var file = await engineering.DownloadPlanAsync(id, ct);
            return Results.File(file.Content, file.Media, file.Name);
        });
        layouts.MapGet("/{id:guid}/pdf", async (SolarEngineering engineering, Guid id, CancellationToken ct) =>
        {
            var file = await engineering.LayoutPdfAsync(id, ct);
            return Results.File(file.Content, file.Media, file.Name);
        });

        var comparisons = app.MapGroup("/api/v1/cenarios").RequireAuthorization();
        comparisons.MapGet("", (SolarEngineering engineering, Guid? ordem, string? q, bool? arquivados, int? p, CancellationToken ct) =>
            engineering.ListComparisonsAsync(ordem, q, arquivados ?? false, p ?? 1, ct));
        comparisons.MapGet("/opcoes/{ordem:guid}", (SolarEngineering engineering, Guid ordem, CancellationToken ct) => engineering.ComparisonScenariosAsync(ordem, ct));
        comparisons.MapGet("/{id:guid}", (SolarEngineering engineering, Guid id, CancellationToken ct) => engineering.ReadComparisonAsync(id, ct));
        comparisons.MapPost("/previa", (SolarEngineering engineering, SolarComparisonInput input, CancellationToken ct) => engineering.PreviewComparisonAsync(null, input, ct));
        comparisons.MapPost("/{id:guid}/previa", (SolarEngineering engineering, Guid id, SolarComparisonInput input, CancellationToken ct) =>
            engineering.PreviewComparisonAsync(id, input, ct));
        comparisons.MapPost("", async (SolarEngineering engineering, SolarComparisonInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await engineering.SaveComparisonAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/cenarios/{id:D}", new { id });
        });
        comparisons.MapPut("/{id:guid}", async (SolarEngineering engineering, Guid id, SolarComparisonInput input, CancellationToken ct) =>
        {
            await engineering.SaveComparisonAsync(id, input, ct);
            return Results.NoContent();
        });
        comparisons.MapPost("/{id:guid}/situacao", async (SolarEngineering engineering, Guid id, ComparisonAction input, CancellationToken ct) =>
        {
            await engineering.UpdateComparisonAsync(id, input.Version, input.Action, input.Scenario, ct);
            return Results.NoContent();
        });
        comparisons.MapGet("/{id:guid}/pdf", async (SolarEngineering engineering, Guid id, CancellationToken ct) =>
        {
            var file = await engineering.ComparisonPdfAsync(id, ct);
            return Results.File(file.Content, file.Media, file.Name);
        });

        var defaults = app.MapGroup("/api/v1" + SolarEngineering.ProposalDefaultsPath).RequireAuthorization();
        defaults.MapGet("", (SolarEngineering engineering, CancellationToken ct) => engineering.ProposalDefaultsAsync(ct, manage: true));
        defaults.MapPut("", async (SolarEngineering engineering, SolarProposalDefaults input, CancellationToken ct) =>
        {
            await engineering.SaveProposalDefaultsAsync(input, ct);
            return Results.NoContent();
        });
        var proposals = app.MapGroup("/api/v1/propostas").RequireAuthorization();
        proposals.MapGet("", (SolarEngineering engineering, Guid? ordem, string? q, bool? arquivados, int? p, CancellationToken ct) =>
            engineering.ListProposalsAsync(ordem, q, arquivados ?? false, p ?? 1, ct));
        proposals.MapGet("/responsaveis", (SolarEngineering engineering, Guid ordem, CancellationToken ct) =>
            engineering.ProposalSellerOptionsAsync(ordem, ct));
        proposals.MapGet("/{id:guid}", (SolarEngineering engineering, Guid id, CancellationToken ct) => engineering.ReadProposalAsync(id, ct));
        proposals.MapGet("/{id:guid}/comparar/{other:guid}", (SolarEngineering engineering, Guid id, Guid other, CancellationToken ct) =>
            engineering.CompareProposalAsync(id, other, ct));
        proposals.MapPost("/previa", (SolarEngineering engineering, SolarProposalInput input, CancellationToken ct) =>
            engineering.PreviewProposalAsync(null, input, ct));
        proposals.MapPost("/{id:guid}/previa", (SolarEngineering engineering, Guid id, SolarProposalInput input, CancellationToken ct) =>
            engineering.PreviewProposalAsync(id, input, ct));
        proposals.MapPost("", async (SolarEngineering engineering, SolarProposalInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await engineering.SaveProposalAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/propostas/{id:D}", new { id });
        });
        proposals.MapPut("/{id:guid}", async (SolarEngineering engineering, Guid id, SolarProposalInput input, CancellationToken ct) =>
        {
            await engineering.SaveProposalAsync(id, input, ct);
            return Results.NoContent();
        });
        proposals.MapPost("/{id:guid}/situacao", async (SolarEngineering engineering, Guid id, ProposalAction input, CancellationToken ct) =>
        {
            await engineering.UpdateProposalAsync(id, input.Version, input.Action, ct);
            return Results.NoContent();
        });
        var sharing = proposals.MapGroup("/{id:guid}/compartilhamento");
        sharing.MapGet("", (SolarEngineering engineering, Guid id, CancellationToken ct) => engineering.ProposalShareAsync(id, ct));
        sharing.MapPost("", async (SolarEngineering engineering, Guid id, ProposalAction input, CancellationToken ct) =>
        {
            await engineering.ChangeProposalShareAsync(id, input.Version, input.Action, ct);
            return Results.NoContent();
        });
        sharing.MapGet("/endereco", async (SolarEngineering engineering, ProductSession session, HttpResponse response, Guid id, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            response.Headers["Referrer-Policy"] = "no-referrer";
            var code = await engineering.ProposalShareCodeAsync(id, ct);
            var origin = session.PublicOrigin ?? throw new InvalidOperationException("Configure o endereço público de Energia Solar.");
            return Results.Ok(new { address = SolarEngineering.ProposalPublicAddress(origin, session.Product.Prefix, code) });
        });
        proposals.MapGet("/{id:guid}/pdf", async (SolarEngineering engineering, Guid id, CancellationToken ct) =>
        {
            var file = await engineering.ProposalPreviewPdfAsync(id, ct);
            return Results.File(file.Content, file.Media, file.Name);
        });
    }
}
