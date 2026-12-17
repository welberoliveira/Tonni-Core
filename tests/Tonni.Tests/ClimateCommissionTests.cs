using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateCommissionsConnectClosureRetroactiveGenerationAndSettlement()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var costs = new ClimateCosts(db, admin, audit, product);
        var billing = new ClimateBilling(db, admin, audit, product);
        var assets = new ClimateAssets(db, admin, audit, product);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente fictício " + stamp, null, "Rua fictícia, 1", "", ""), ct);
        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Local fictício", Address = "Rua fictícia, 1" }, ct);
        var room = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Sala", Kind = "Escritório" }, ct);
        var model = await assets.SaveAsync("modelos-equipamentos", null, new() { Name = "Modelo " + stamp, Manufacturer = "Fabricante fictício",
            Kind = "Split", Capacity = 12000 }, ct);
        var equipment = await assets.SaveAsync("equipamentos", null, new() { ParentId = room, ModelId = model, Code = "QA" + stamp,
            Serial = stamp, Capacity = 12000 }, ct);
        var today = ClimateCosts.Today;
        var date = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var retroOrder = await ConfirmOrder("Retroativa fictícia", "200.00");
        var proposal = new ClimateCommissionRuleInput(Guid.NewGuid(), technician.User.Id, ClimateCosts.CommissionPercent, 10, true);
        await Assert.ThrowsAsync<InvalidData>(() => costs.SaveCommissionRuleAsync(null, proposal with { Rate = 101 }, ct));
        Assert.Contains(await costs.CommissionTechniciansAsync(ct, withoutRule: true), entry => entry.Id == technician.User.Id);
        var rule = await costs.SaveCommissionRuleAsync(null, proposal, ct);
        Assert.DoesNotContain(await costs.CommissionTechniciansAsync(ct, withoutRule: true), entry => entry.Id == technician.User.Id);
        Assert.Equal(rule, await costs.SaveCommissionRuleAsync(null, proposal, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => costs.SaveCommissionRuleAsync(null, proposal with { Operation = Guid.NewGuid() }, ct));
        var draft = await costs.PreviewCommissionsAsync(today, today, ct);
        Assert.Equal(20m, Assert.Single(draft.Orders, row => row.Order == retroOrder).Amount);
        await costs.SaveCommissionRuleAsync(rule, proposal with { Mode = ClimateCosts.CommissionFixed, Rate = 25, Version = 1 }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => costs.GenerateCommissionsAsync(today, today, draft.Confirmation, ct));
        var current = await costs.PreviewCommissionsAsync(today, today, ct);
        Assert.Equal(25m, Assert.Single(current.Orders, row => row.Order == retroOrder).Amount);
        Assert.Equal(current.Orders.Count, await costs.GenerateCommissionsAsync(today, today, current.Confirmation, ct));
        Assert.Equal(0, await costs.GenerateCommissionsAsync(today, today, current.Confirmation, ct));
        await costs.SaveCommissionRuleAsync(rule, proposal with { Rate = 12.5m, Version = 2 }, ct);

        var order = await ConfirmOrder("Comissão fictícia", "301.00");
        var ledger = await costs.CommissionsAsync(today, today, technician.User.Id, client, 1, ct);
        var generated = Assert.Single(ledger, row => row.Order == order);
        Assert.Equal(37.63m, generated.Amount);
        Assert.Equal(301, generated.Basis);
        Assert.Equal(25m, Assert.Single(ledger, row => row.Order == retroOrder).Amount);
        Assert.All(ledger, row => Assert.Equal("Aguardando recebimento", row.Status));
        var detail = await costs.DetailAsync(generated.Id, ct);
        var charge = Assert.IsType<Guid>(detail.Payment?.SourceBill);
        var centers = new ClimateCostCenters(db, admin, audit, product);
        var center = await centers.SaveAsync(null, new(Guid.NewGuid(), 0, "Centro de comissões " + stamp), ct);
        await billing.SetCostCenterAsync(charge, (await billing.GetAsync(charge, ct)).Bill.Version, center, ct);
        var filter = ClimateCosts.Filter(today, today, ClimateCosts.Commission, order, null, null, false);
        Assert.Equal(37.63m, (await costs.ReportAsync(filter, null, true, ct)).Total);
        await Assert.ThrowsAsync<InvalidData>(() => costs.ReleaseCommissionAsync(generated.Id, detail.Version, today, ct));

        _ = await RecordPayment(charge, 100);
        await Assert.ThrowsAsync<InvalidData>(() => costs.ReleaseCommissionAsync(generated.Id, detail.Version, today, ct));
        var lastCharge = await RecordPayment(charge, 201);
        var expense = await costs.ReleaseCommissionAsync(generated.Id, detail.Version, today, ct);
        Assert.Equal(expense, await costs.ReleaseCommissionAsync(generated.Id, detail.Version, today, ct));
        var expenseView = (await billing.GetAsync(expense, ct)).Bill;
        Assert.Equal(generated.Id, expenseView.CommissionCostId);
        Assert.Equal(center, expenseView.CostCenterId);
        Assert.False(expenseView.Editable);
        _ = await RecordPayment(expense, 10);
        var version = (await billing.GetAsync(charge, ct)).Bill.Version;
        await billing.ReverseAsync(charge, lastCharge, Guid.NewGuid(), version, "Estorno fictício", ct);
        var remaining = (await billing.GetAsync(expense, ct)).Bill;
        await Assert.ThrowsAsync<InvalidData>(() => RecordPayment(expense, remaining.Balance));
        Assert.Equal("Aguardando recebimento", (await costs.DetailAsync(generated.Id, ct)).Payment?.Status);
        _ = await RecordPayment(charge, 201);
        _ = await RecordPayment(expense, remaining.Balance);
        var final = await costs.DetailAsync(generated.Id, ct);
        Assert.Equal("Repassada", final.Payment?.Status);
        await Assert.ThrowsAsync<InvalidData>(() => costs.ArchiveAsync(generated.Id, final.Version, true, "Arquivo fictício", ct));
        Assert.Equal(37.63m, (await costs.ReportAsync(filter, null, true, ct)).Total);
        var commercial = new ClimateCommercial(db, admin, audit, product, work, new(db, admin, audit, work, product), new(db, admin, audit));
        var quote = await commercial.SaveQuoteAsync(null, new(Guid.NewGuid(), client, null, equipment, "Orçamento de teste " + stamp,
            "Reparo e peças", [new("Serviço", "Reparo", 1, 200), new("Peça", "Filtro", 1, 100)], 30, 0, today.AddDays(10), "Pix",
            null, null, null, ClimateCommercial.WorkOrderDestination, today, technician.User.Id, true), ct);
        await commercial.DecideAsync(quote, new(1, ClimateCommercial.Presented, null), ct);
        var fromQuote = await commercial.DecideAsync(quote, new(2, ClimateCommercial.Approved, "Aceite fictício"), ct);
        var quotedOrder = await ConfirmOrder("Orçamento fictício", null, Assert.IsType<Guid>(fromQuote.OrderId));
        var serviceOnly = Assert.Single(await costs.CommissionsAsync(today, today, technician.User.Id, client, 1, ct), row => row.Order == quotedOrder);
        Assert.Equal((180m, 22.50m), (serviceOnly.Basis, serviceOnly.Amount));
        var applied = await costs.CommissionRuleAsync(rule, ct);
        await costs.SaveCommissionRuleAsync(rule, proposal with { Rate = applied.Rate, Active = false, Version = applied.Version }, ct);
        var inactive = await costs.CommissionRuleAsync(rule, ct);
        Assert.False(inactive.Active);
        Assert.DoesNotContain(await costs.CommissionTechniciansAsync(ct, withoutRule: true), entry => entry.Id == technician.User.Id);
        var withoutCommission = await ConfirmOrder("Regra inativa fictícia", "100.00");
        Assert.DoesNotContain(await costs.CommissionsAsync(today, today, technician.User.Id, client, 1, ct), row => row.Order == withoutCommission);
        Assert.DoesNotContain((await costs.PreviewCommissionsAsync(today, today, ct)).Orders, row => row.Order == withoutCommission);
        await costs.SaveCommissionRuleAsync(rule, proposal with { Mode = ClimateCosts.CommissionFixed, Rate = 45, Version = inactive.Version }, ct);
        Assert.Equal(45m, Assert.Single((await costs.PreviewCommissionsAsync(today, today, ct)).Orders, row => row.Order == withoutCommission).Amount);
        var recorded = Assert.Single(await costs.CommissionsAsync(today, today, technician.User.Id, client, 1, ct), row => row.Order == order);
        Assert.Equal((12.5m, 37.63m), (recorded.Rate, recorded.Amount));
        var outside = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var restricted = new ClimateCosts(db, outside, new(db, outside), product);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.DetailAsync(generated.Id, ct));
        await transaction.RollbackAsync(ct);

        async Task<Guid> RecordPayment(Guid billId, decimal amount)
        {
            var record = (await billing.GetAsync(billId, ct)).Bill;
            return await billing.PayAsync(billId, new(Guid.NewGuid(), record.Version, today, amount, "Pix", null), ct);
        }

        async Task<Guid> ConfirmOrder(string name, string? total, Guid? existing = null)
        {
            var id = existing ?? await work.CreateAsync(new(name + " " + stamp, client, technician.User.Id, today, equipment), ct);
            foreach (var (stage, values) in new (string Stage, Dictionary<string, string?> Values)[]
            {
                ("locais", []), ("equipamentos", []), ("contratos", new() { ["contrato"] = "Avulso", ["frequencia"] = "30" }),
                ("pmoc", new() { ["responsavel"] = "Técnico fictício", ["atividade"] = "Reparo", ["revisao"] = date }),
                ("agenda", new() { ["visita"] = date, ["janela"] = "Manhã" }), ("ordens", new() { ["servico"] = "Reparo", ["temperatura"] = "21" }),
                ("historico", new() { ["conclusao"] = "Concluída" }), ("recebimentos", new() { ["valor"] = total, ["vencimento"] = date })
            })
            {
                var orderView = await work.GetAsync(id, false, ct);
                Assert.Equal(stage, orderView.Next!.Key);
                var action = new WorkAction(Guid.NewGuid(), orderView.Order.Version, stage, values);
                var result = await work.AdvanceAsync(id, action, false, ct);
                if (stage == "recebimentos")
                {
                    Assert.True(result.Completed);
                    Assert.True((await work.AdvanceAsync(id, action, false, ct)).Repeated);
                }
            }
            return id;
        }
    }
}
