using Microsoft.AspNetCore.Antiforgery;
using Tonni.Application;
using Tonni.Modules;
using Tonni.Web.Pages;

namespace Tonni.Web;

public sealed record ClientChange(ClientInput Client, int Version, int CompanyVersion);
public sealed record BranchChange(string Name, string City, int Version = 0);
public sealed record CompanyChange(string Name, string? Document, int Version, SecurityCompanyProfile? SecurityProfile = null);

public static class Api
{
    public static void MapTonniApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization();
        var product = app.Services.GetRequiredService<Product>();
        api.MapGet("/contexto", (Access access, IAntiforgery antiforgery, HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return new { user = access.User.Name, userId = access.User.Id, access.Units, current = access.Current,
                csrf = antiforgery.GetAndStoreTokens(http).RequestToken };
        });
        if (product.Slug == "seguranca")
            api.MapGet("/clientes", (CompanyService service, string? q, string? nome, string? cpf, string? cnpj,
                int? page, int? size, bool? arquivados, CancellationToken ct) =>
                service.SecurityClientsAsync(new(q, nome, cpf, cnpj, arquivados ?? false), Offset(page, size), Size(size), ct));
        else
            api.MapGet("/clientes", (CompanyService service, string? q, int? page, int? size, bool? arquivados, CancellationToken ct) =>
                service.ClientsAsync(q, Offset(page, size), Size(size), ct, arquivados ?? false));
        api.MapPost("/clientes", async (CompanyService service, ClientInput input, HttpContext http, CancellationToken ct) =>
            Results.Created(http.Request.PathBase + "/clientes", new { id = await service.AddClientAsync(input, ct) }));
        api.MapGet("/clientes/{id:guid}", (CompanyService service, Guid id, CancellationToken ct) => product.Slug == "seguranca"
            ? service.SecurityClientAsync(id, ct) : service.ClientAsync(id, ct));
        api.MapPut("/clientes/{id:guid}", async (CompanyService service, Guid id, ClientChange change, CancellationToken ct) =>
        {
            await service.EditClientAsync(id, change.Client, change.Version, change.CompanyVersion, ct);
            return Results.NoContent();
        });
        api.MapDelete("/clientes/{id:guid}", async (CompanyService service, Guid id, int version, CancellationToken ct) =>
        {
            await service.SetClientActiveAsync(id, false, version, ct);
            return Results.NoContent();
        });
        api.MapPost("/clientes/{id:guid}/restaurar", async (CompanyService service, Guid id, int version, CancellationToken ct) =>
        {
            await service.SetClientActiveAsync(id, true, version, ct);
            return Results.NoContent();
        });
        if (product.Slug == "seguranca") api.MapGet("/empresa", (CompanyService service, CancellationToken ct) => service.SecurityCompanyAsync(ct));
        else api.MapGet("/empresa", (CompanyService service, CancellationToken ct) => service.ProfileAsync(ct));
        api.MapPut("/empresa", async (CompanyService service, CompanyChange change, CancellationToken ct) =>
        {
            await service.UpdateCompanyAsync(change.Name, change.Document, change.Version, ct, change.SecurityProfile);
            return Results.NoContent();
        });
        api.MapGet("/filiais", (CompanyService service, CancellationToken ct) => service.BranchesAsync(ct));
        api.MapPost("/filiais", async (CompanyService service, BranchChange change, CancellationToken ct) =>
        {
            await service.AddBranchAsync(change.Name, change.City, ct);
            return Results.NoContent();
        });
        api.MapPut("/filiais/{id:guid}", async (CompanyService service, Guid id, BranchChange change, CancellationToken ct) =>
        {
            await service.UpdateBranchAsync(id, change.Name, change.City, change.Version, ct);
            return Results.NoContent();
        });
        api.MapDelete("/filiais/{id:guid}", async (CompanyService service, Guid id, int version, CancellationToken ct) =>
        {
            await service.SetBranchActiveAsync(id, false, version, ct);
            return Results.NoContent();
        });
        api.MapPost("/filiais/{id:guid}/restaurar", async (CompanyService service, Guid id, int version, CancellationToken ct) =>
        {
            await service.SetBranchActiveAsync(id, true, version, ct);
            return Results.NoContent();
        });
        api.MapGet("/cadastros", (CatalogService service, string? q, int? page, int? size, bool? arquivados, string? categoria,
            bool? abaixoDoMinimo, CancellationToken ct) =>
            service.ListAsync(q, arquivados ?? false, Offset(page, size), Size(size), ct, categoria, abaixoDoMinimo ?? false));
        api.MapPost("/cadastros", async (CatalogService service, CatalogInput input, HttpContext http, CancellationToken ct) =>
        {
            var id = await service.CreateAsync(input, ct);
            return Results.Created(http.Request.PathBase + "/api/v1/cadastros/" + id, new { id });
        });
        api.MapGet("/cadastros/{id:guid}", (CatalogService service, Guid id, CancellationToken ct) => service.GetAsync(id, ct));
        api.MapPut("/cadastros/{id:guid}", async (CatalogService service, Guid id, EditCatalog input, CancellationToken ct) =>
        {
            await service.EditAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapDelete("/cadastros/{id:guid}", async (CatalogService service, Guid id, int version, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, false, version, ct);
            return Results.NoContent();
        });
        api.MapPost("/cadastros/{id:guid}/restaurar", async (CatalogService service, Guid id, int version, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, true, version, ct);
            return Results.NoContent();
        });
        api.MapGet("/ordens", (WorkService service, string? q, int? page, int? size, bool? arquivados, CancellationToken ct) =>
            service.ListAsync(q, Offset(page, size), Size(size), ct, arquivados ?? false));
        api.MapPost("/ordens", async (WorkService service, NewWork input, HttpContext http, CancellationToken ct) =>
        {
            var id = await service.CreateAsync(input, ct);
            return Results.Created(http.Request.PathBase + "/api/v1/ordens/" + id, new { id });
        });
        api.MapGet("/ordens/{id:guid}", (WorkService service, Guid id, CancellationToken ct) => service.GetAsync(id, true, ct));
        if (product.Slug == "extintores")
        {
            api.MapGet("/ordens/consulta", (ExtinguisherOrderDirectory service, [AsParameters] ExtinguisherOrderQuery query, CancellationToken ct)
                => service.ReadAsync(query.Filter(), ct));
            api.MapGet("/ordens/{id:guid}/oficina", (WorkService service, Guid id, CancellationToken ct) => service.WorkshopAsync(id, ct));
            api.MapGet("/selos", (WorkService service, string? q, string? situacao, int? page, int? size, CancellationToken ct) =>
                service.SealsAsync(q, situacao, page ?? 1, size ?? 25, ct));
            api.MapGet("/validade", (ExtinguisherValidity service, Guid? filial, string? q, DateOnly? data, int? dias, string? situacao,
                int? page, int? size, DateOnly? inicio, DateOnly? fim, CancellationToken ct) =>
                service.ReadAsync(new(filial, q, data, dias, situacao, From: inicio, To: fim), page ?? 1, size ?? 25, false, ct));
            api.MapGet("/validade/resumo", (ExtinguisherValidity service, Guid? filial, string? q, DateOnly? data, int? dias,
                string? situacao, DateOnly? inicio, DateOnly? fim, CancellationToken ct) =>
                service.SummaryAsync(new(filial, q, data, dias, situacao, From: inicio, To: fim), ct));
            api.MapGet("/validade/resumo.pdf", async (ExtinguisherValidity service, HttpResponse response, Guid? filial, string? q,
                DateOnly? data, int? dias, string? situacao, DateOnly? inicio, DateOnly? fim, CancellationToken ct) =>
            {
                response.Headers.CacheControl = "no-store";
                var pdf = await service.SummaryPdfAsync(new(filial, q, data, dias, situacao, From: inicio, To: fim), ct);
                return Results.File(pdf, "application/pdf", ExtinguisherValidity.SummaryFileName);
            });
            api.MapPost("/consulta", (WorkshopQueries service, WorkshopQueryInput input, CancellationToken ct) => service.RunAsync(input, ct));
        }
        api.MapPut("/ordens/{id:guid}", async (WorkService service, Guid id, EditWork change, CancellationToken ct) =>
        {
            await service.EditAsync(id, change, ct);
            return Results.NoContent();
        });
        api.MapDelete("/ordens/{id:guid}", async (WorkService service, Guid id, int version, CancellationToken ct) =>
        {
            await service.SetArchivedAsync(id, true, version, ct);
            return Results.NoContent();
        });
        api.MapPost("/ordens/{id:guid}/restaurar", async (WorkService service, Guid id, int version, CancellationToken ct) =>
        {
            await service.SetArchivedAsync(id, false, version, ct);
            return Results.NoContent();
        });
        api.MapPost("/ordens/{id:guid}/eventos", (WorkService service, Guid id, WorkAction action, CancellationToken ct) =>
            service.AdvanceAsync(id, action, false, ct));
        api.MapGet("/ordens/{id:guid}/arquivos/{entry:guid}/{field}", async (WorkService service, Guid id, Guid entry, string field, HttpContext http, CancellationToken ct) =>
        {
            var result = await service.DownloadStageFileAsync(id, entry, field, ct);
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(result.Content, "application/octet-stream", result.Name);
        });
        api.MapGet("/aprovacoes", (WorkService service, int? page, int? size, CancellationToken ct) =>
            service.ApprovalQueueAsync(Offset(page, size), Size(size), ct));
        api.MapPost("/ordens/{id:guid}/aprovacoes/{approval:guid}/decisao", (WorkService service, Guid id, Guid approval, ApprovalDecision input, CancellationToken ct) =>
            service.DecideApprovalAsync(id, approval, input, ct));
        api.MapGet("/configuracao/aprovacoes", (ApprovalPolicies policies, CancellationToken ct) => policies.ReadAsync(ct));
        api.MapGet("/configuracao/etapas", (StageTransitions transitions, CancellationToken ct) => transitions.ReadAsync(ct));
        api.MapPost("/configuracao/etapas", async (StageTransitions transitions, StageTransitionInput input, HttpRequest request, CancellationToken ct) =>
        {
            var key = await transitions.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/configuracao/etapas/{key}/editar", new { key });
        });
        api.MapPost("/configuracao/etapas/previa", async (StageTransitions transitions, StageTransitionPreview input, CancellationToken ct) =>
            new { destino = await transitions.PreviewAsync(null, input.Rule, input.Sample, ct) });
        api.MapPost("/configuracao/etapas/{etapa}/situacao", async (StageTransitions transitions, string etapa, ApprovalRuleState input, CancellationToken ct) =>
        {
            await transitions.SetActiveAsync(etapa, input.Active, input.Version, ct);
            return Results.NoContent();
        });
        api.MapGet("/configuracao/campos", (WorkflowFields fields, int? versao, int? comparar, CancellationToken ct) => fields.ReadAsync(versao, comparar, ct));
        api.MapPost("/configuracao/campos", async (WorkflowFields fields, WorkflowFieldInput input, HttpContext http, CancellationToken ct) =>
        {
            var id = await fields.SaveAsync(null, input, ct);
            return Results.Created(http.Request.PathBase + $"/configuracao/campos/{id:D}/editar", new { id });
        });
        api.MapPut("/configuracao/campos/{id:guid}", async (WorkflowFields fields, Guid id, WorkflowFieldInput input, CancellationToken ct) =>
        {
            await fields.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/configuracao/campos/{id:guid}/situacao", async (WorkflowFields fields, Guid id, ApprovalRuleState input, CancellationToken ct) =>
        {
            await fields.SetActiveAsync(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
        api.MapPost("/configuracao/campos/previa", (WorkflowFields fields, WorkflowFieldInput input, CancellationToken ct) => fields.PreviewAsync(input, ct));
        api.MapPut("/configuracao/etapas/{etapa}", async (StageTransitions transitions, string etapa, StageTransitionInput input, CancellationToken ct) =>
        {
            await transitions.SaveAsync(etapa, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/configuracao/etapas/{etapa}/previa", async (StageTransitions transitions, string etapa, StageTransitionPreview input, CancellationToken ct) =>
            Results.Ok(new { destino = await transitions.PreviewAsync(etapa, input.Rule, input.Sample, ct) }));
        api.MapPost("/configuracao/aprovacoes", async (ApprovalPolicies policies, ApprovalInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await policies.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/configuracao/aprovacoes/{id:D}/editar", new { id });
        });
        api.MapPut("/configuracao/aprovacoes/{id:guid}", async (ApprovalPolicies policies, Guid id, ApprovalInput input, CancellationToken ct) =>
        {
            await policies.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/configuracao/aprovacoes/{id:guid}/situacao", async (ApprovalPolicies policies, Guid id, ApprovalRuleState input, CancellationToken ct) =>
        {
            await policies.SetActiveAsync(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
        api.MapGet("/operacao/{etapa}", async (WorkService service, string etapa, bool? registradas, string? q,
            int? page, int? size, CancellationToken ct) => await service.StageOrdersAsync(await service.FindStageAsync(etapa, ct),
                registradas ?? false, q, Offset(page, size), Size(size), ct));
        api.MapGet("/aparencia", (AppearanceService service, CancellationToken ct) =>
        {
            if (product.Slug == "climatizacao") service.RequireViewer();
            return service.ReadAsync(ct);
        });
        api.MapPut("/aparencia", async (AppearanceService service, AppearanceInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(input, null, false, ct);
            return Results.NoContent();
        });
        api.MapPut("/aparencia/logotipo", async (AppearanceService service, int version, HttpRequest request, CancellationToken ct) =>
        {
            service.RequireEditor();
            if (!request.HasFormContentType) throw new InvalidData("Envie o logotipo em multipart/form-data.");
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1) throw new InvalidData("Envie um arquivo de logotipo.");
            using var uploads = new UploadedFiles(form.Files);
            var current = await service.ReadAsync(ct);
            await service.SaveAsync(new(current.DisplayName, current.FieldName, current.Color, current.Description, version), uploads.Items[0], false, ct);
            return Results.NoContent();
        });
        api.MapDelete("/aparencia/logotipo", async (AppearanceService service, int version, CancellationToken ct) =>
        {
            service.RequireEditor();
            var current = await service.ReadAsync(ct);
            await service.SaveAsync(new(current.DisplayName, current.FieldName, current.Color, current.Description, version), null, true, ct);
            return Results.NoContent();
        });
        api.MapGet("/aparencia/logotipo/{empresa:guid}/{version:int}", async (AppearanceService service, Guid empresa, int version, HttpContext http,
            CancellationToken ct) =>
        {
            var image = await service.LogoAsync(empresa, version, ct);
            http.Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
            return Results.File(image, "image/png");
        });
        api.MapGet("/conta/perfil", (AccountSettings service, CancellationToken ct) => service.ReadAsync(ct));
        api.MapPut("/conta/perfil", async (AccountSettings service, AccountProfileInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(input, ct);
            return Results.NoContent();
        });
        api.MapGet("/conta/sessoes", (LocalAuthentication authentication, HttpContext context, CancellationToken ct) =>
            authentication.GetSessionsAsync(LocalSession.From(context) ?? throw new AccessDenied(), ct));
        api.MapPost("/conta/sessoes/{id:guid}/encerrar", async (LocalAuthentication authentication, HttpContext context, Guid id, CancellationToken ct) =>
        {
            if (!await authentication.RevokeOtherSessionAsync(LocalSession.From(context) ?? throw new AccessDenied(), id, ct)) throw new MissingRecord();
            return Results.NoContent();
        });
        api.MapGet("/notificacoes", (AccountNotices service, string? situacao, CancellationToken ct) => service.ListAsync(situacao, ct));
        api.MapPost("/notificacoes/{tipo}/{id:guid}/ler", async (AccountNotices service, string tipo, Guid id, CancellationToken ct) =>
        {
            await service.MarkAsync(tipo, id, ct);
            return Results.NoContent();
        });
        api.MapPost("/notificacoes/ler", async (AccountNotices service, CancellationToken ct) =>
        {
            await service.MarkAsync(null, null, ct);
            return Results.NoContent();
        });
        api.MapGet("/campo/fila", async (WorkService service, Access access, Product product, AppearanceService appearance, int? depois, CancellationToken ct) =>
        {
            var page = await service.FieldQueuePageAsync(depois ?? 0, ct);
            var theme = await appearance.ReadAsync(ct);
            return new
            {
                key = $"{product.Slug}/{access.User.Id}/{access.CompanyId}/{access.BranchId}",
                access.CompanyId, access.BranchId, access.Unit.Branch, theme.FieldName, theme.DisplayName, theme.Ink, theme.Color, product.Accent,
                proximo = page.Next,
                orders = page.Orders.Select(item => new { item.Order.Id, item.Order.Title, item.Order.Number, item.Order.Version, item.Order.Due, item.Next,
                    procedure = item.ClimateProcedure?.Summary,
                    services = item.SecurityItems?.Services.Select(service => new { service.Code, service.Name }),
                    equipment = item.SecurityEquipment is { } equipment
                        ? new { equipment.Primary, equipment.Additional, equipment.ServiceWithoutEquipment } : null,
                    approvedScope = item.SecurityQuote?.Services,
                    checklist = item.Next?.Key == "checklists" && item.Checklist is { } checklist
                        ? new { checklist.Name, checklist.Revision, checklist.Description } : null,
                    handoff = item.RentalHandoff,
                    rentalLocations = item.RentalLocations,
                    custody = item.RentalCustody is { } custody ? new
                    {
                        custody.Remaining, ReturnCodes = custody.ReturnOptions.Select(unit => unit.Code),
                        InspectionCodes = custody.InspectionOptions.Select(unit => unit.Code),
                        Unidentified = custody.Returns.Where(lot => lot.Unidentified > 0).Select(lot => new { lot.Id, lot.Day, lot.Unidentified })
                    } : null,
                    installation = item.Next?.Key == SolarEngineering.Installation ? item.SolarInstallation : null,
                    fieldStatus = item.History.Where(entry => entry.Stage == item.Next?.Key && entry.Held)
                        .Select(entry => FieldReportInput.Read(entry.Evidence)).LastOrDefault(report => report?.IsProgress == true)?.Status })
            };
        });
        api.MapPost("/campo/{id:guid}/sincronizar", (WorkService service, Guid id, WorkAction action, CancellationToken ct) =>
            service.AdvanceAsync(id, action, true, ct));
        api.MapGet("/chamados", (SupportService service, string? q, string? status, bool? fila, int? page, int? size, CancellationToken ct) =>
            service.ListAsync(fila ?? false, q, status, Offset(page, size), Size(size), ct));
        if (product.Slug == "extintores")
        {
            api.MapGet("/painel", (ExtinguisherDashboard dashboard, DateOnly? inicio, DateOnly? fim, CancellationToken ct)
                => dashboard.ReadAsync(inicio, fim, ct));
            api.MapGet("/chamados/resumo", (SupportService service, string? q, string? status, int? page, int? size, CancellationToken ct) =>
                service.WorkshopListAsync(q, status, page ?? 1, Size(size), ct));
        }
        api.MapGet("/chamados/{id:guid}", (SupportService service, Guid id, bool? fila, CancellationToken ct) => service.GetAsync(id, fila ?? false, ct));
        api.MapPut("/chamados/{id:guid}", async (SupportService service, Guid id, EditTicket change, bool? fila, CancellationToken ct) =>
        {
            await service.EditAsync(id, fila ?? false, change, ct);
            return Results.NoContent();
        });
        api.MapDelete("/chamados/{id:guid}", async (SupportService service, Guid id, int version, bool? fila, CancellationToken ct) =>
        {
            await service.SetCancelledAsync(id, fila ?? false, true, version, ct);
            return Results.NoContent();
        });
        api.MapPost("/chamados/{id:guid}/reabrir", async (SupportService service, Guid id, int version, bool? fila, CancellationToken ct) =>
        {
            await service.SetCancelledAsync(id, fila ?? false, false, version, ct);
            return Results.NoContent();
        });
        api.MapPost("/chamados", async (SupportService service, HttpContext http, CancellationToken ct) =>
        {
            if (!http.Request.HasFormContentType) throw new InvalidData("Envie o formulário do chamado em multipart/form-data.");
            var fields = await http.Request.ReadFormAsync(ct);
            Guid? operation = fields.ContainsKey("operation")
                ? Guid.TryParse(fields["operation"], out var key) ? key : throw new InvalidData("Informe uma chave de abertura válida.")
                : null;
            using var uploads = new UploadedFiles(fields.Files);
            var id = await service.OpenAsync(new NewTicket(fields["subject"].ToString(), fields["category"].ToString(),
                fields["priority"].ToString(), fields["text"].ToString(), operation), uploads.Items, ct);
            return Results.Created(http.Request.PathBase + "/api/v1/chamados/" + id, new { id });
        });
        api.MapPost("/chamados/{id:guid}/mensagens", async (SupportService service, Guid id, bool? fila, HttpContext http, CancellationToken ct) =>
        {
            if (!http.Request.HasFormContentType) throw new InvalidData("Envie a mensagem em multipart/form-data.");
            var fields = await http.Request.ReadFormAsync(ct);
            if (!int.TryParse(fields["version"], out var version)) throw new InvalidData("Informe a versão do chamado.");
            using var uploads = new UploadedFiles(fields.Files);
            await service.ReplyAsync(id, fila ?? false, fields["text"].ToString(), uploads.Items, version, ct);
            return Results.NoContent();
        });
        api.MapGet("/chamados/{id:guid}/anexos/{file:guid}", async (SupportService service, Guid id, Guid file, bool? fila, CancellationToken ct) =>
        {
            var result = await service.GetFileAsync(id, file, fila ?? false, ct);
            return Results.File(result.Data, result.File.MediaType, result.File.Name);
        });
        api.MapPost("/estimativas/solar", (ExternalEstimates service, SolarInput input, CancellationToken ct) => service.SolarAsync(input, ct));
        api.MapPost("/estimativas/rota", (ExternalEstimates service, RouteInput input, CancellationToken ct) => service.RouteAsync(input, ct));
        api.MapGet("/relatorios", (CompanyService company, DateOnly from, DateOnly to, Guid? filial, bool? consolidado, CancellationToken ct) =>
            company.ReportAsync(from, to, filial, consolidado ?? false, false, ct));
    }

    private static int Size(int? size) => Math.Clamp(size ?? 30, 1, 100);
    private static int Offset(int? page, int? size) => (Math.Clamp(page ?? 1, 1, 10000) - 1) * Size(size);
}

internal sealed record ApprovalRuleState(bool Active, int Version);
internal sealed record StageTransitionPreview(StageTransitionInput Rule, string? Sample);

internal sealed class UploadedFiles : IDisposable
{
    public Upload[] Items { get; }
    public UploadedFiles(IEnumerable<IFormFile> files) => Items = files
        .Select(file => new Upload(file.FileName, file.OpenReadStream(), file.Length)).ToArray();
    public void Dispose()
    {
        foreach (var item in Items) item.Content.Dispose();
    }
}
