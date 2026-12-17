using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityChecklistItemsUseTheVisitRevisionDuringSynchronizationAndDocuments()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var operations = new SecurityOperations(db, admin, audit, work, product);
        var checklists = new SecurityChecklists(db, admin, audit, operations);
        var scheduling = new SecurityScheduling(db, admin, audit, work, operations, checklists, new(db, admin, audit, operations));
        var marker = Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Checklist fictício " + marker, null, "Rua de teste", "", ""), ct);
        var site = await operations.SaveSiteAsync(null, new(client, "Entrada fictícia", "Rua de teste", null, null, null), ct);
        var system = await operations.SaveSystemAsync(null, new(site, "CFTV fictício", "CFTV", 4, null, "IP", null, null), ct);

        var original = new SecurityChecklistInput("Checklist " + marker, "CFTV", "As câmeras estão disponíveis?", false, false);
        var model = await checklists.SaveAsync(null, original, ct);
        var legacy = await checklists.GetAsync(model, 1, ct);
        Assert.Null(legacy.Revision.Definition);
        Assert.Equal(("answer", true), (Assert.Single(legacy.Spec.Fields).Kind, Assert.Single(legacy.Spec.Fields).Required));
        var date = SecurityScheduling.LocalDate(DateTimeOffset.UtcNow).AddDays(12);
        var visitInput = new VisitInput(site, system, model, technician.User.Id, "Preventiva", date, new TimeOnly(7, 4), 30, null);
        var previousVisit = await scheduling.SaveVisitAsync(null, visitInput, ct);

        SecurityChecklistItem[] items =
        [
            new("Alarme ativo?", "answer", true),
            new("Tensão medida", "decimal", true),
            new("Observações do técnico", "textarea", false),
            new("Condição da instalação", "select", true, ["Adequada", "Requer ajuste"])
        ];
        var settings = original with { Version = 1, Questions = null, Description = "Use o multímetro antes de concluir.", Items = items };
        await Assert.ThrowsAsync<InvalidData>(() => checklists.SaveAsync(model, settings with
        {
            Items = [items[3] with { Options = ["Adequada", "adequada"] }]
        }, ct));
        await checklists.SaveAsync(model, settings, ct);
        var current = await checklists.GetAsync(model, null, ct);
        Assert.Equal(2, current.Spec.Revision);
        Assert.Equal(settings.Description, current.Spec.Description);
        Assert.Equal(items.Select(item => item.Question), current.Spec.Questions);
        Assert.Equal(["Adequada", "Requer ajuste"], Assert.IsType<string[]>(current.Spec.Fields[3].Options));
        await checklists.SaveAsync(model, settings with { Version = 2 }, ct);
        Assert.Equal(2, (await checklists.GetAsync(model, null, ct)).Spec.Revision);
        var legacyUpdate = original with { Version = 2, Questions = string.Join('\n', current.Spec.Questions) };
        await checklists.SaveAsync(model, legacyUpdate, ct);
        await Assert.ThrowsAsync<InvalidData>(() => checklists.SaveAsync(model, legacyUpdate with { Questions = "Alteração incompatível" }, ct));
        var visit = await scheduling.SaveVisitAsync(null, visitInput with { StartTime = new TimeOnly(7, 37) }, ct);
        await checklists.SaveAsync(model, settings with
        {
            Version = 2, Items = [.. items[..3], items[3] with { Options = ["Aprovada", "Recusada"] }]
        }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => checklists.SaveAsync(model, settings with { Version = 2 }, ct));
        var oldOrder = await scheduling.OpenOrderAsync(previousVisit, 1, ct);
        var order = await scheduling.OpenOrderAsync(visit, 1, ct);

        await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var techAudit = new AccessService(db, technician);
        var field = new WorkService(db, technician, techAudit, product);
        var techModels = new SecurityChecklists(db, technician, techAudit, new(db, technician, techAudit, field, product));
        await Assert.ThrowsAsync<AccessDenied>(() => techModels.SaveAsync(model, settings, ct));
        Assert.Equal(legacy.Spec.Questions, (await field.GetAsync(oldOrder, false, ct)).Checklist!.Questions);
        var detail = await field.GetAsync(order, false, ct);
        while (detail.Next?.Key != "checklists")
        {
            var stage = Assert.IsType<Stage>(detail.Next);
            await field.AdvanceAsync(order, new(Guid.NewGuid(), detail.Order.Version, stage.Key, Values(product.Slug, stage)), false, ct);
            detail = await field.GetAsync(order, false, ct);
        }
        var queued = Assert.Single(await field.FieldQueueAsync(ct), candidate => candidate.Order.Id == order);
        Assert.Equal(2, queued.Checklist!.Revision);
        Assert.Equal(settings.Description, queued.Checklist.Description);
        Assert.False(Assert.Single(queued.Next!.Fields, item => item.Key == "item_3").Required);
        Assert.Equal(["Adequada", "Requer ajuste"], Assert.IsType<string[]>(queued.Next.Fields.Single(item => item.Key == "item_4").Options));
        var values = Values(product.Slug, queued.Next);
        values["item_1"] = "Não se aplica";
        values["item_4"] = "Adequada";
        values.Remove("item_2");
        var request = new WorkAction(Guid.NewGuid(), detail.Order.Version, "checklists", values,
            FieldReport: new(FieldReportInput.Completed, null));
        await Assert.ThrowsAsync<InvalidData>(() => field.AdvanceAsync(order, request, true, ct));
        values["item_2"] = "texto impróprio";
        await Assert.ThrowsAsync<InvalidData>(() => field.AdvanceAsync(order, request, true, ct));
        values["item_2"] = "12,50";
        values["item_4"] = "Aprovada";
        await Assert.ThrowsAsync<InvalidData>(() => field.AdvanceAsync(order, request, true, ct));
        values["item_4"] = "Adequada";
        var result = await field.AdvanceAsync(order, request, true, ct);
        Assert.True((await field.AdvanceAsync(order, request, true, ct)).Repeated);
        var history = Assert.Single((await field.GetAsync(order, false, ct)).History, item => item.Stage == "checklists");
        var answers = WorkService.Parse(history.Values);
        Assert.Equal("12.50", answers["item_2"]);
        Assert.False(answers.ContainsKey("item_3"));
        Assert.Equal("Adequada", answers["item_4"]);
        await field.AdvanceAsync(order, new(Guid.NewGuid(), result.Version, "relatorio-visita", new() { ["conclusao"] = "Concluído" }), false, ct);
        var documents = new StageDocuments(db, field, new(db, technician, techAudit, product), technician, techAudit, product);
        var option = Assert.Single((await documents.ReadAsync(order, SecurityReportDeliveries.Kind, ct)).Options);
        var pdf = Encoding.Latin1.GetString(await documents.PreviewAsync(order, new(SecurityReportDeliveries.Kind, option.Source!.Value), ct));
        Assert.Contains("Tensão medida: 12,50", pdf);
        Assert.Contains("Condição da instalação: Adequada", pdf);
        Assert.DoesNotContain("Observações do técnico:", pdf);
        await transaction.RollbackAsync(ct);
    }
}
