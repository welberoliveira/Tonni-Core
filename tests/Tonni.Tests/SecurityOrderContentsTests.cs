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
    public async Task SecurityOrderKeepsServiceSnapshotsAndValidatesItsOwnCheckItems()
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
        var services = new SecurityServiceCatalog(db, admin, audit, operations);
        var checklists = new SecurityChecklists(db, admin, audit, operations);
        var marker = Guid.NewGuid().ToString("N")[..8];
        var name = "Revisar câmeras " + marker;
        var service = await services.SaveAsync(null, new(name, "Diagnóstico fictício"), ct);
        var saved = await services.GetAsync(service, ct);
        Assert.Matches("^SV[0-9]{3}$", saved.Code);
        await Assert.ThrowsAsync<InvalidData>(() => services.SaveAsync(null, new(name.ToUpperInvariant(), null), ct));
        var company = new CompanyService(db, admin, audit);
        var client = await company.AddClientAsync(new("Cliente fictício " + marker, null, "Rua de teste", "", ""), ct);
        var site = await operations.SaveSiteAsync(null, new(client, "Entrada fictícia", "Rua de teste", null, null, null), ct);
        var system = await operations.SaveSystemAsync(null, new(site, "CFTV fictício", "CFTV", 4, null, "IP", null, null), ct);
        var template = await checklists.SaveAsync(null, new("Checklist geral " + marker, "CFTV", "Imagem normal?", false, false), ct);
        var day = SecurityScheduling.LocalDate(DateTimeOffset.UtcNow).AddDays(10);
        var contents = new SecurityOrderContentInput([service], [new("Testar acesso específico", true), new("Conferir tela auxiliar", false)]);
        var input = new NewWork("Visita com itens " + marker, client, technician.User.Id, day,
            SecurityPlanning: new(EstimatedMinutes: 30, Appointment: new(day.ToDateTime(new(12, 05)), site, system, template)),
            SecurityItems: contents);
        var id = await work.CreateAsync(input, ct);
        Assert.Equal(name, Assert.Single((await work.GetAsync(id, false, ct)).SecurityItems!.Services).Name);
        await services.SaveAsync(service, new("Nome atualizado " + marker, null, saved.Version), ct);
        await services.SetActiveAsync(service, false, saved.Version + 1, ct);
        Assert.Equal(service, Assert.Single(await services.ChoicesAsync([service], ct), row => row.Id == service).Id);
        Assert.DoesNotContain(await services.ChoicesAsync([], ct), row => row.Id == service);
        await Assert.ThrowsAsync<InvalidData>(() => work.CreateAsync(input with { SecurityPlanning = null }, ct));
        var detail = await work.GetAsync(id, false, ct);
        await work.EditAsync(id, new(input.Title, client, technician.User.Id, day, detail.Order.Version, SecurityItems: contents), ct);
        var retained = await work.GetAsync(id, false, ct);
        Assert.Equal(name, Assert.Single(retained.SecurityItems!.Services).Name);
        Assert.Equal(0m, retained.Order.Amount);

        await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var techAudit = new AccessService(db, technician);
        var field = new WorkService(db, technician, techAudit, product);
        var techServices = new SecurityServiceCatalog(db, technician, techAudit, new(db, technician, techAudit, field, product));
        await Assert.ThrowsAsync<AccessDenied>(() => techServices.SaveAsync(null, new("Cadastro indevido", null), ct));
        detail = await field.GetAsync(id, false, ct);
        while (detail.Next?.Key != "checklists")
        {
            var step = Assert.IsType<Stage>(detail.Next);
            await field.AdvanceAsync(id, new(Guid.NewGuid(), detail.Order.Version, step.Key, Values(product.Slug, step)), false, ct);
            detail = await field.GetAsync(id, false, ct);
        }
        var queued = Assert.Single(await field.FieldQueueAsync(ct), item => item.Order.Id == id);
        var stage = Assert.IsType<Stage>(queued.Next);
        Assert.True(stage.Fields.Single(item => item.Key == "avulso_1").Required);
        Assert.False(stage.Fields.Single(item => item.Key == "avulso_2").Required);
        Assert.Contains(stage.Fields, item => item.Key == "item_1" && item.Required);
        var values = Values(product.Slug, stage);
        values["item_1"] = "Sim";
        values.Remove("avulso_1");
        var action = new WorkAction(Guid.NewGuid(), queued.Order.Version, stage.Key, values,
            FieldReport: new(FieldReportInput.Completed, null));
        await Assert.ThrowsAsync<InvalidData>(() => field.AdvanceAsync(id, action, true, ct));
        values["avulso_1"] = "Dispensado";
        await Assert.ThrowsAsync<InvalidData>(() => field.AdvanceAsync(id, action, true, ct));
        values["avulso_1"] = "Não se aplica";
        var done = await field.AdvanceAsync(id, action, true, ct);
        Assert.True((await field.AdvanceAsync(id, action, true, ct)).Repeated);
        var history = Assert.Single((await field.GetAsync(id, false, ct)).History, row => row.Stage == "checklists" && !row.Held);
        Assert.Equal("Não se aplica", WorkService.Parse(history.Values)["avulso_1"]);
        Assert.False(WorkService.Parse(history.Values).ContainsKey("avulso_2"));
        await Assert.ThrowsAsync<InvalidData>(() => field.EditAsync(id, new(input.Title, client, technician.User.Id, day, done.Version,
            SecurityItems: new(CheckItems: [])), ct));
        await field.AdvanceAsync(id, new(Guid.NewGuid(), done.Version, "relatorio-visita", new() { ["conclusao"] = "Atendimento fictício concluído" }), false, ct);
        var documents = new StageDocuments(db, field, new(db, technician, techAudit, product), technician, techAudit, product);
        var option = Assert.Single((await documents.ReadAsync(id, SecurityReportDeliveries.Kind, ct)).Options);
        var pdf = Encoding.Latin1.GetString(await documents.PreviewAsync(id, new(SecurityReportDeliveries.Kind, option.Source!.Value), ct));
        Assert.Contains(name, pdf);
        Assert.Contains("Testar acesso específico: Não se aplica", pdf);
        Assert.DoesNotContain("Conferir tela auxiliar:", pdf);
        await transaction.RollbackAsync(ct);
    }
}
