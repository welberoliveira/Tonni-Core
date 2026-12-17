using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateRecordedRepairClosesOnServiceDateAndConsumesStockOnlyWhenAllowed()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var assets = new ClimateAssets(db, admin, audit, product);
        var inventory = new ClimateInventory(db, admin, audit, product);
        var verification = new FileVerification(null, 0, requireScanner: false);
        var visits = new ClimateVisitRegistration(db, admin, audit, product, work, verification);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente do conserto " + stamp, null, "Rua fictícia", "", ""), ct);
        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Local " + stamp, Address = "Rua fictícia, 1" }, ct);
        var room = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Sala", Kind = "Escritório" }, ct);
        var model = await assets.SaveAsync("modelos-equipamentos", null, new() { Name = "Modelo " + stamp, Manufacturer = "Fictício",
            Kind = "Split", Capacity = 12000 }, ct);
        var equipment = await assets.SaveAsync("equipamentos", null, new() { ParentId = room, ModelId = model, Code = "QA" + stamp,
            Serial = "Série " + stamp }, ct);
        var stock = await inventory.SaveAsync(null, new(Guid.NewGuid(), "Filtro QA " + stamp, "Almoxarifado", "un",
            null, client, model, null, Opening: 5), ct);
        var part = await inventory.GetAsync(stock, ct);
        var day = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(-7);
        var performed = ClimateAgenda.At(day, new(11, 30));
        var repair = new ClimateRepairInput(place, "Desgaste do filtro",
            [new(null, 2, null, part.Code), new("Fita vedante externa", 1.5m, "m", null)]);
        var request = new RecordedVisitInput(Guid.NewGuid(), client, equipment, day, new(11, 30), "Corretiva", technician.User.Id,
            null, "Troca de filtro e vedação", null, null, "Teste de funcionamento", null, Repair: repair);

        await Assert.ThrowsAsync<InvalidData>(() => visits.SaveAsync(null, request with { Repair = repair with { Cause = null } }, [], ct));
        await Assert.ThrowsAsync<InvalidData>(() => visits.SaveAsync(null, request with { Repair = repair with { Place = Guid.NewGuid() } }, [], ct));
        await Assert.ThrowsAsync<InvalidData>(() => visits.SaveAsync(null,
            request with { Repair = repair with { Parts = [new(null, 10, null, part.Code)] } }, [], ct));
        await Assert.ThrowsAsync<InvalidData>(() => visits.SaveAsync(null,
            request with { Repair = repair with { Parts = [new(null, 1, null, part.Code), new(null, 1, null, part.Code)] } }, [], ct));
        Assert.False(await db.ClimateRecordedVisits.AnyAsync(item => item.Id == request.Operation, ct));
        Assert.Equal(5, (await inventory.GetAsync(stock, ct)).Balance);

        var orderId = await visits.SaveAsync(null, request, [], ct);
        Assert.Equal(orderId, await visits.SaveAsync(null, request, [], ct));
        var result = await work.GetAsync(orderId, false, ct);
        Assert.Equal(performed, result.Order.Closed);
        Assert.Equal(performed, result.Order.Created);
        Assert.Null(result.Next);
        Assert.Equal(new[] { "ordens", "historico" }, result.History.Select(item => item.Stage));
        Assert.False(await db.ClimateBills.AnyAsync(item => item.OrderId == orderId, ct));
        var record = await visits.DetailAsync(orderId, ct);
        Assert.False(record.MayEdit);
        Assert.Equal(repair.Cause, record.Visit.Repair!.Cause);
        Assert.Equal(new[] { part.Name, "Fita vedante externa" }, record.Visit.Repair.Parts.Select(item => item.Name));
        Assert.Equal(3, (await inventory.GetAsync(stock, ct)).Balance);
        var consumed = Assert.Single(await inventory.HistoryAsync(stock, orderId, 1, ct));
        Assert.Equal(-2, consumed.Quantity);

        var aftercare = new ClimateAftercare(db, admin, audit, product);
        Assert.Equal(orderId, Assert.Single((await aftercare.MaintenanceAsync(new(Equipment: equipment, Status: ClimateAftercare.Repairs), ct)).Rows).OrderId);
        var documents = new StageDocuments(db, work, new(db, admin, audit, product), admin, audit, product);
        var document = Assert.Single((await documents.ReadAsync(orderId, "historico", ct)).Options);
        Assert.True(document.CanIssue);
        var command = new StageDocumentInput("relatorio-manutencao", Assert.IsType<Guid>(document.Source));
        var preview = await documents.PreviewAsync(orderId, command, ct);
        var pdf = Encoding.Latin1.GetString(preview);
        Assert.Contains("Desgaste do filtro", pdf);
        Assert.Contains("Fita vedante externa", pdf);
        var issued = await documents.IssueAsync(orderId, command, ct);
        Assert.True((await documents.IssueAsync(orderId, command, ct)).Repeated);
        Assert.Contains("Desgaste do filtro", Encoding.Latin1.GetString((await documents.DownloadAsync(orderId, issued.Id, ct)).Content));

        var policies = new ApprovalPolicies(work, admin, product);
        await policies.SaveAsync(null, new("Revisão de estoque fictícia " + stamp, "ordens", ApprovalPolicies.BranchAdministrator,
            ApprovalPolicies.Always, null, null, null, (await policies.ReadAsync(ct)).Version), ct);
        var awaiting = request with { Operation = Guid.NewGuid(), Temperature = "21",
            Repair = repair with { Parts = [new(null, 1, null, part.Code)] } };
        var pendingId = await visits.SaveAsync(null, awaiting, [], ct);
        Assert.Null((await work.GetAsync(pendingId, false, ct)).Order.Closed);
        var pendingVisit = await visits.DetailAsync(pendingId, ct);
        Assert.True(pendingVisit.MayEdit);
        var corrected = awaiting with { Version = pendingVisit.Visit.Version,
            Repair = awaiting.Repair! with { Cause = "Causa revisada no mesmo conserto" } };
        Assert.Equal(pendingId, await visits.SaveAsync(pendingId, corrected, [], ct));
        Assert.Equal(corrected.Repair.Cause, (await visits.DetailAsync(pendingId, ct)).Visit.Repair!.Cause);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => visits.SaveAsync(pendingId, corrected, [], ct));
        Assert.Equal(3, (await inventory.GetAsync(stock, ct)).Balance);
        await SignIn(db, "tecnico", technician.CompanyId, technician.BranchId);
        var techWork = new WorkService(db, technician, new(db, technician), product);
        foreach (var stage in product.Stages.TakeWhile(stage => stage.Key != "ordens"))
        {
            var state = await techWork.GetAsync(pendingId, false, ct);
            var values = stage.Key switch
            {
                "contratos" => new Dictionary<string, string?> { ["contrato"] = "Atendimento avulso", ["frequencia"] = "0" },
                "pmoc" => new Dictionary<string, string?> { ["responsavel"] = "Equipe", ["atividade"] = "Verificação",
                    ["revisao"] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) },
                _ => []
            };
            await techWork.AdvanceAsync(pendingId, new(Guid.NewGuid(), state.Order.Version, stage.Key, values), false, ct);
        }
        var pending = await techWork.GetAsync(pendingId, false, ct);
        await Assert.ThrowsAsync<InvalidData>(() => techWork.AdvanceAsync(pendingId,
            new(Guid.NewGuid(), pending.Order.Version, "ordens", new() { [ClimateInventory.UsageField] = $"{part.Code}: 2" }), false, ct));
        Assert.True((await techWork.AdvanceAsync(pendingId, new(Guid.NewGuid(), pending.Order.Version, "ordens", []), false, ct)).AwaitingApproval);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        Assert.Equal(3, (await inventory.GetAsync(stock, ct)).Balance);
        var approval = await work.GetAsync(pendingId, false, ct);
        await work.DecideApprovalAsync(pendingId, Assert.Single(approval.Approvals!, item => item.Pending).Id,
            new(approval.Order.Version, true, "Conferido"), ct);
        Assert.Equal(2, (await inventory.GetAsync(stock, ct)).Balance);
        Assert.Single(await inventory.HistoryAsync(stock, pendingId, 1, ct));

        var anotherUnit = admin.Units.First(item => item.BranchId != admin.BranchId && item.Can(Permission.Operations));
        var outside = await SignIn(db, "admin", anotherUnit.CompanyId, anotherUnit.BranchId);
        var outsider = new ClimateVisitRegistration(db, outside, new(db, outside), product,
            new(db, outside, new(db, outside), product), verification);
        await Assert.ThrowsAsync<MissingRecord>(() => outsider.DetailAsync(orderId, ct));
        await transaction.RollbackAsync(ct);
    }
}
