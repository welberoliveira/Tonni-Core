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
    public async Task SecurityServiceWithoutEquipmentFollowsTheOrderRevisionAndPreservesItsConfirmation()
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
        var quotes = new SecurityQuotes(db, admin, audit, operations, work);
        var policy = await work.ReadSecurityEquipmentConfigurationAsync(ct);
        await work.SaveSecurityEquipmentConfigurationAsync(policy with { ServicesWithoutEquipment = true }, ct);
        var permissive = await work.ReadSecurityEquipmentConfigurationAsync(ct);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit)
            .AddClientAsync(new("Cliente de serviço fictício " + stamp, null, "Rua de teste", "", ""), ct);
        var site = await operations.SaveSiteAsync(null, new(client, "Portaria fictícia", "Rua de teste", null, null, null), ct);
        var system = await operations.SaveSystemAsync(null, new(site, "CFTV de teste", "CFTV", 2, null, "IP", null, null), ct);
        var asset = await new SecurityAssets(db, admin, audit, operations)
            .SaveAsync(null, new(site, system, "Câmera fictícia", null, 1, null, null, null, null, null), ct);
        var serviceName = "Orientação de uso " + stamp;
        var service = await new SecurityServiceCatalog(db, admin, audit, operations).SaveAsync(null, new(serviceName, null), ct);
        var items = new SecurityOrderContentInput([service]);
        var due = SecurityQuotes.Today.AddDays(10);
        var input = new NewWork("Atendimento de orientação " + stamp, client, technician.User.Id, due, SecurityItems: items);
        var earlier = await work.CreateAsync(input, ct);

        async Task<Guid> CreateApprovedQuote(Guid[] equipment)
        {
            var quote = await quotes.SaveAsync(null, new(Guid.NewGuid(), client, site, equipment, "Orientações do orçamento", due, 150m), ct);
            var detail = await quotes.GetAsync(quote, ct);
            await quotes.DecideAsync(quote, new(detail.Quote.Version, SecurityQuotes.Approved, "Aceite fictício"), ct);
            return quote;
        }

        var quoteWithoutEquipment = await CreateApprovedQuote([]);
        var quoteWithEquipment = await CreateApprovedQuote([system]);
        var allowedQuote = await CreateApprovedQuote([]);
        var allowedQuoteDetail = await quotes.GetAsync(allowedQuote, ct);
        var quoteOrder = await quotes.ConvertAsync(allowedQuote, new(Guid.NewGuid(), allowedQuoteDetail.Quote.Version, technician.User.Id, due), ct);
        Assert.True((await work.GetAsync(quoteOrder, false, ct)).SecurityEquipment!.ServiceWithoutEquipment);

        await work.SaveSecurityEquipmentConfigurationAsync(permissive with { ServicesWithoutEquipment = false }, ct);
        var strict = await work.ReadSecurityEquipmentConfigurationAsync(ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => work.SaveSecurityEquipmentConfigurationAsync(permissive, ct));
        await work.SaveSecurityEquipmentConfigurationAsync(new(!strict.TechnicianChanges, strict.Version), ct);
        var compatible = await work.ReadSecurityEquipmentConfigurationAsync(ct);
        Assert.False(compatible.ServicesWithoutEquipment);
        await work.SaveSecurityEquipmentConfigurationAsync(compatible with { TechnicianChanges = true }, ct);

        var rejected = await Assert.ThrowsAsync<InvalidData>(() => work.CreateAsync(input, ct));
        Assert.Contains("Selecione um equipamento", rejected.Message);
        db.ChangeTracker.Clear();
        var noServices = await work.CreateAsync(input with { SecurityItems = null }, ct);
        Assert.False((await work.GetAsync(noServices, false, ct)).SecurityEquipment!.ServiceWithoutEquipment);
        var linked = await work.CreateAsync(input with { SecurityAdditionalAssets = [asset] }, ct);
        var current = await work.GetAsync(linked, false, ct);
        Assert.False(current.SecurityEquipment!.AllowsServicesWithoutEquipment);
        Assert.False(current.SecurityEquipment.ServiceWithoutEquipment);
        var removeLast = new EditWork(input.Title, client, technician.User.Id, due, current.Order.Version, SecurityAdditionalAssets: []);
        await Assert.ThrowsAsync<InvalidData>(() => work.EditAsync(linked, removeLast, ct));
        db.ChangeTracker.Clear();
        Assert.Equal(asset, Assert.Single((await work.GetAsync(linked, false, ct)).SecurityEquipment!.Additional).Id);
        await work.EditAsync(linked, removeLast with { SecurityItems = new(Services: []) }, ct);
        Assert.Empty((await work.GetAsync(linked, false, ct)).SecurityEquipment!.Additional);

        var deniedQuote = await quotes.GetAsync(quoteWithoutEquipment, ct);
        var quoteInput = new SecurityQuoteConversion(Guid.NewGuid(), deniedQuote.Quote.Version, technician.User.Id, due);
        await Assert.ThrowsAsync<InvalidData>(() => quotes.PreviewConversionAsync(quoteWithoutEquipment, quoteInput, ct));
        await Assert.ThrowsAsync<InvalidData>(() => quotes.ConvertAsync(quoteWithoutEquipment, quoteInput, ct));
        Assert.Null((await quotes.GetAsync(quoteWithoutEquipment, ct)).Quote.OrderId);
        var approvedQuote = await quotes.GetAsync(quoteWithEquipment, ct);
        var scoped = await quotes.ConvertAsync(quoteWithEquipment, quoteInput with { Version = approvedQuote.Quote.Version }, ct);
        var scopedOrder = await work.GetAsync(scoped, false, ct);
        await work.EditAsync(scoped, new(scopedOrder.Order.Title, client, technician.User.Id, due, scopedOrder.Order.Version,
            SecurityItems: items), ct);
        Assert.False((await work.GetAsync(scoped, false, ct)).SecurityEquipment!.ServiceWithoutEquipment);

        await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var fieldAudit = new AccessService(db, technician);
        var field = new WorkService(db, technician, fieldAudit, product);
        await Assert.ThrowsAsync<AccessDenied>(() => field.SaveSecurityEquipmentConfigurationAsync(strict, ct));
        var workView = await field.GetAsync(earlier, false, ct);
        Assert.Equal(permissive.Version, workView.Order.WorkflowVersion);
        Assert.True(workView.SecurityEquipment!.ServiceWithoutEquipment);
        var unit = Assert.IsType<Stage>(workView.Next);
        await field.AdvanceAsync(earlier, new(Guid.NewGuid(), workView.Order.Version, unit.Key, Values(product.Slug, unit)), false, ct);
        workView = await field.GetAsync(earlier, false, ct);
        var equipmentStage = Assert.IsType<Stage>(workView.Next);
        Assert.Equal("equipamentos", equipmentStage.Key);
        Assert.Equal("sem_equipamento", Assert.Single(equipmentStage.Fields).Key);
        var confirmation = new WorkAction(Guid.NewGuid(), workView.Order.Version, equipmentStage.Key, []);
        await Assert.ThrowsAsync<InvalidData>(() => field.AdvanceAsync(earlier, confirmation, false, ct));
        confirmation.Values["sem_equipamento"] = "true";
        await field.AdvanceAsync(earlier, confirmation, false, ct);
        Assert.True((await field.AdvanceAsync(earlier, confirmation, false, ct)).Repeated);

        for (var index = 0; index < 3; index++)
        {
            workView = await field.GetAsync(earlier, false, ct);
            var next = Assert.IsType<Stage>(workView.Next);
            if (next.Key == "checklists") break;
            await field.AdvanceAsync(earlier, new(Guid.NewGuid(), workView.Order.Version, next.Key, Values(product.Slug, next)), false, ct);
        }
        var queue = Assert.Single(await field.FieldQueueAsync(ct), row => row.Order.Id == earlier);
        Assert.True(queue.SecurityEquipment!.ServiceWithoutEquipment);
        Assert.Equal("true", WorkService.Parse(Assert.Single(queue.History, row => row.Stage == "equipamentos").Values)["sem_equipamento"]);
        var checklist = Assert.IsType<Stage>(queue.Next);
        Assert.Equal("checklists", checklist.Key);
        var result = await field.AdvanceAsync(earlier, new(Guid.NewGuid(), queue.Order.Version, checklist.Key, Values(product.Slug, checklist),
            FieldReport: new(FieldReportInput.Completed, null)), true, ct);
        await field.AdvanceAsync(earlier, new(Guid.NewGuid(), result.Version, "relatorio-visita", new() { ["conclusao"] = "Orientação concluída" }), false, ct);
        var documents = new StageDocuments(db, field, new(db, technician, fieldAudit, product), technician, fieldAudit, product);
        var release = Assert.Single((await documents.ReadAsync(earlier, SecurityReportDeliveries.Kind, ct)).Options);
        var pdf = Encoding.Latin1.GetString(await documents.PreviewAsync(earlier, new(SecurityReportDeliveries.Kind, release.Source!.Value), ct));
        Assert.Contains("Atendimento sem equipamento vinculado", pdf);
        Assert.Contains(serviceName, pdf);
        await transaction.RollbackAsync(ct);
    }
}
