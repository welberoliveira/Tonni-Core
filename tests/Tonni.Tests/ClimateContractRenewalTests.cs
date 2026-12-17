using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateContractRenewalPreservesPriorPricesAndRestartsEligibleRoutines()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var plans = new ClimatePlans(db, admin, audit, work, product);
        var assets = new ClimateAssets(db, admin, audit, product);
        var billing = new ClimateBilling(db, admin, audit, product);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente fictício " + stamp, null, "Rua fictícia, 1", "", ""), ct);
        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Local fictício", Address = "Rua fictícia, 1" }, ct);
        var room = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Sala", Kind = "Escritório" }, ct);
        var model = await assets.SaveAsync("modelos-equipamentos", null, new() { Name = "Modelo " + stamp, Manufacturer = "Fabricante fictício",
            Kind = "Split", Capacity = 12000 }, ct);
        var equipment = await assets.SaveAsync("equipamentos", null, new() { ParentId = room, ModelId = model, Code = "QR" + stamp,
            Serial = "Série " + stamp, Capacity = 12000 }, ct);
        var initial = new DateOnly(ClimateCosts.Today.Year - 1, 1, 1);
        var firstEnd = initial.AddMonths(1).AddDays(-1);
        var contractInput = new ClimateContractInput(Guid.NewGuid(), client, "Contrato original " + stamp, "Manutenção fictícia",
            initial, firstEnd, 1, 100, [equipment], BillingDay: 5, AutomaticBilling: true);
        var contract = await plans.SaveContractAsync(null, contractInput, ct);
        var routine = await plans.SaveRoutineAsync(null, new(Guid.NewGuid(), equipment, contract, admin.User.Id, "Rotina fictícia " + stamp,
            "Limpeza", initial.AddDays(4), 1, Automatic: true), ct);
        var firstOrder = await plans.GenerateAsync(routine, Guid.NewGuid(), 1, ct);
        var currentRoutine = await db.ClimateRoutines.AsNoTracking().SingleAsync(row => row.Id == routine, ct);
        Assert.Null(currentRoutine.AutomationJobId);
        Assert.False((await plans.RoutineAsync(routine, ct)).WithinTerm);
        var oldJob = (await db.ClimateContracts.AsNoTracking().SingleAsync(row => row.Id == contract, ct)).BillingJobId;
        Assert.NotNull(oldJob);

        var proposal = new ClimateRenewalInput(Guid.NewGuid(), (await plans.ContractAsync(contract, ct)).Version,
            initial.AddMonths(3).AddDays(-1), 125, "Acordo fictício");
        await Assert.ThrowsAsync<InvalidData>(() => plans.PreviewRenewalAsync(contract, proposal with { EndsOn = firstEnd }, ct));
        var preview = await plans.PreviewRenewalAsync(contract, proposal, ct);
        Assert.Equal((firstEnd.AddDays(1), 100m, 125m, 1), (preview.StartsOn, preview.PreviousAmount!.Value, preview.MonthlyValue!.Value, preview.AffectedRoutines));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => plans.RenewContractAsync(contract, proposal, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => plans.RenewContractAsync(contract, proposal with { MonthlyValue = 126, Confirmation = preview.Confirmation }, ct));
        proposal = proposal with { Confirmation = preview.Confirmation };
        var renewal = await plans.RenewContractAsync(contract, proposal, ct);
        Assert.Equal(renewal, await plans.RenewContractAsync(contract, proposal, ct));
        Assert.Single(await plans.RenewalsAsync(contract, ct));
        Assert.Equal(proposal.EndsOn, (await plans.ContractAsync(contract, ct)).EndsOn);
        var routineAfter = await db.ClimateRoutines.AsNoTracking().SingleAsync(row => row.Id == routine, ct);
        Assert.NotNull(routineAfter.AutomationJobId);
        Assert.Equal(initial.AddMonths(1).AddDays(4), routineAfter.NextDay);
        var billingSchedule = await db.ClimateContracts.AsNoTracking().SingleAsync(row => row.Id == contract, ct);
        Assert.NotEqual(oldJob, billingSchedule.BillingJobId);
        Assert.Equal(firstOrder, Assert.Single(await plans.HistoryAsync(routine, 1, ct)).OrderId);
        var pdf = await plans.RenewalPdfAsync(contract, renewal, ct);
        Assert.StartsWith("%PDF", Encoding.Latin1.GetString(pdf.Content));
        Assert.Contains("125,00", Encoding.Latin1.GetString(pdf.Content));

        var originalDue = initial.AddDays(4);
        Assert.Equal(originalDue, (await billing.StatusAsync(contract, ct)).Next);
        var oldBill = await billing.GenerateMonthlyAsync(contract, originalDue, ct);
        Assert.Equal(100m, (await billing.GetAsync(oldBill, ct)).Bill.Amount);
        Assert.Null((await billing.GetAsync(oldBill, ct)).Bill.ContractRenewalId);
        var renewedDue = originalDue.AddMonths(1);
        var jobId = (await db.ClimateContracts.AsNoTracking().SingleAsync(row => row.Id == contract, ct)).BillingJobId;
        var job = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == jobId, ct);
        var outbox = new ClimateMonthlyBills(db, audit, billing, product);
        var member = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id && row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId, ct);
        var originalPermissions = member.Permissions;
        await SetPermissions([.. originalPermissions, ClimatePermissions.FinanceReadOnly]);
        var consult = await plans.ContractAsync(contract, ct);
        Assert.Equal(100m, consult.MonthlyValue);
        Assert.Equal(5, consult.BillingDay);
        Assert.True(consult.AutomaticBilling);
        Assert.False(consult.MayChangeTerm);
        var save = contractInput with { Scope = "Escopo revisto", EndsOn = consult.EndsOn, Version = consult.Version,
            MonthlyValue = null, AutomaticBilling = null, BillingDay = null };
        await Assert.ThrowsAsync<AccessDenied>(() => plans.SaveContractAsync(contract, save with { MonthlyValue = 5 }, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => plans.SaveContractAsync(contract, save with { BillingDay = 12 }, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => plans.SaveContractAsync(contract, save with { AutomaticBilling = false }, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => plans.SaveContractAsync(contract, save with { EndsOn = consult.EndsOn.AddDays(1) }, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => plans.SetContractActiveAsync(contract, false, consult.Version, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => plans.PreviewRenewalAsync(contract, new(Guid.NewGuid(), consult.Version,
            consult.EndsOn.AddMonths(1), null, "Renovação paga"), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => billing.GenerateMonthlyAsync(contract, renewedDue, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => outbox.ProcessAsync(job, ct));
        await plans.SaveContractAsync(contract, save, ct);
        var retained = await db.ClimateContracts.AsNoTracking().SingleAsync(row => row.Id == contract, ct);
        Assert.Equal((100m, consult.EndsOn, jobId, "Escopo revisto"), (retained.MonthlyValue!.Value, retained.EndsOn, retained.BillingJobId, retained.Scope));
        Assert.Equal(pdf.Content, (await plans.RenewalPdfAsync(contract, renewal, ct)).Content);

        var noCharge = await plans.SaveContractAsync(null, save with { Operation = Guid.NewGuid(), Name = "Contrato sem cobrança " + stamp,
            EndsOn = firstEnd }, ct);
        var noChargeView = await plans.ContractAsync(noCharge, ct);
        Assert.True(noChargeView.MayChangeTerm);
        var nextTerm = new ClimateRenewalInput(Guid.NewGuid(), noChargeView.Version, noChargeView.EndsOn.AddMonths(1), null, "Vigência operacional");
        var noChargePreview = await plans.PreviewRenewalAsync(noCharge, nextTerm, ct);
        await plans.RenewContractAsync(noCharge, nextTerm with { Confirmation = noChargePreview.Confirmation }, ct);
        Assert.Null((await billing.StatusAsync(noCharge, ct)).Next);

        await SetPermissions(originalPermissions);
        var newBill = Assert.IsType<Guid>(await outbox.ProcessAsync(job, ct));
        Assert.Equal(newBill, await billing.GenerateMonthlyAsync(contract, renewedDue, ct));
        var newValue = (await billing.GetAsync(newBill, ct)).Bill;
        Assert.True(newValue.Automatic);
        Assert.Equal((125m, renewal), (newValue.Amount, newValue.ContractRenewalId!.Value));
        var current = await plans.ContractAsync(contract, ct);
        await Assert.ThrowsAsync<InvalidData>(() => plans.SaveContractAsync(contract, contractInput with { EndsOn = current.EndsOn.AddDays(1), Version = current.Version }, ct));
        await plans.SaveContractAsync(contract, contractInput with { Name = "Novo nome " + stamp, EndsOn = current.EndsOn, Version = current.Version }, ct);

        current = await plans.ContractAsync(contract, ct);
        var free = new ClimateRenewalInput(Guid.NewGuid(), current.Version, current.EndsOn.AddMonths(1), 0, "Mês sem mensalidade");
        var zero = await Confirm(free);
        var nextPaidTerm = new ClimateRenewalInput(Guid.NewGuid(), current.Version + 1, free.EndsOn.AddMonths(1), 99, "Retorno da mensalidade");
        var paid = await Confirm(nextPaidTerm);
        var march = await billing.GenerateMonthlyAsync(contract, originalDue.AddMonths(2), ct);
        Assert.Equal(125m, (await billing.GetAsync(march, ct)).Bill.Amount);
        var next = await billing.StatusAsync(contract, ct);
        Assert.Equal((originalDue.AddMonths(4), 99m), (next.Next!.Value, next.NextAmount!.Value));
        var may = await billing.GenerateMonthlyAsync(contract, next.Next!.Value, ct);
        Assert.Equal(paid, (await billing.GetAsync(may, ct)).Bill.ContractRenewalId);
        Assert.DoesNotContain(await db.ClimateBills.AsNoTracking().Where(row => row.ContractId == contract).ToArrayAsync(ct),
            row => row.ContractRenewalId == zero);
        Assert.Equal(pdf.Content, (await plans.RenewalPdfAsync(contract, renewal, ct)).Content);

        await SetPermissions([Permission.Operations]);
        Assert.All(await plans.RenewalsAsync(contract, ct), row => Assert.Null(row.MonthlyValue));
        await Assert.ThrowsAsync<AccessDenied>(() => plans.RenewalPdfAsync(contract, renewal, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => plans.PreviewRenewalAsync(contract, nextPaidTerm with { Operation = Guid.NewGuid(), Version = current.Version + 2 }, ct));
        await transaction.RollbackAsync(ct);

        async Task SetPermissions(string[] permissions)
        {
            member.Permissions = permissions;
            await db.SaveChangesAsync(ct);
            await audit.ResolveLocalAsync(admin.User.Id, true, admin.CompanyId, admin.BranchId, ct);
        }

        async Task<Guid> Confirm(ClimateRenewalInput input)
        {
            var read = await plans.PreviewRenewalAsync(contract, input, ct);
            return await plans.RenewContractAsync(contract, input with { Confirmation = read.Confirmation }, ct);
        }
    }
}
