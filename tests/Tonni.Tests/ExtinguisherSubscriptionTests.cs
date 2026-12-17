using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ExtinguisherSubscriptionKeepsPaidPeriodsAndRestoresOperationsAfterRenewal()
    {
        var product = Products.Find("extintores")!;
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, product);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var administrator = (await SignIn(db, "admin")).User.Id;
        var technician = (await SignIn(db, "tecnico")).User.Id;
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var company = new Company { Name = "Assinatura fictícia de Extintores " + stamp };
        var other = new Company { Name = "Outra assinatura fictícia " + stamp };
        var matrix = new Branch { CompanyId = company.Id, Name = "Matriz fictícia", Headquarters = true };
        var branch = new Branch { CompanyId = company.Id, Name = "Filial fictícia" };
        var outside = new Branch { CompanyId = other.Id, Name = "Matriz independente", Headquarters = true };
        db.AddRange(company, other, matrix, branch, outside, Member(matrix, administrator, Roles.Administrator),
            Member(matrix, technician, Roles.Technician), Member(branch, administrator, Roles.Administrator),
            Member(outside, administrator, Roles.Administrator));
        await db.SaveChangesAsync(ct);

        var clock = new ReconciliationTestClock(new(2040, 6, 3, 16, 0, 0, TimeSpan.Zero));
        var keys = new EphemeralDataProtectionProvider();
        const string key = "assinatura-extintores@example.invalid";
        var pix = new SolarPlanPixConfig("EMAIL", key, "Recebedor fictício", "Belo Horizonte");
        var billing = new SolarPlanAdministration(db, clock);
        var offerInput = new SolarPlanOfferChange("extintores-" + stamp, "Plano fictício de oficina", "Plano fictício mensal",
            ["Agenda", "Recargas programadas"], 100m, true, 0);
        await Assert.ThrowsAsync<InvalidData>(() => billing.ConfigureAsync(offerInput with { Modules = [SolarPlanModules.Radar] }, ct));
        var offer = await billing.ConfigureAsync(offerInput, ct);
        var portal = await Portal("admin", matrix);
        Assert.True(portal.MayManage);
        Assert.True(await portal.MayUseExtinguisherOperationsAsync(ct));
        Assert.Empty((await portal.ReadAsync(1, ct)).Invoices);
        var input = new SolarPlanRequest(Guid.NewGuid(), offer.Code, offer.Version);
        Assert.Equal(100m, (await portal.PreviewAsync(input, ct)).Offer.Amount);
        var first = await portal.RequestAsync(input, ct);
        Assert.Equal(first, await portal.RequestAsync(input, ct));
        var bill = await portal.InvoiceAsync(first, ct);
        Assert.Equal("FE001", bill.Invoice.Number);
        Assert.Contains(key, bill.PixPayload);
        var persisted = await db.SolarPlanInvoices.AsNoTracking().SingleAsync(row => row.Id == first, ct);
        Assert.StartsWith("FE", persisted.PixTransactionId);
        Assert.DoesNotContain(key, persisted.ProtectedPixKey);

        var today = new DateOnly(2040, 6, 3);
        var paid = await billing.ConfirmAsync(company.Id, first, new("manual-" + stamp, 100m, today, bill.Invoice.Version), "Equipe fictícia", ct);
        Assert.Equal(today, paid.StartsOn);
        Assert.Equal(today.AddMonths(1).AddDays(-1), paid.Through);
        Assert.Equal("Pagamento confirmado pelo faturamento", paid.PaymentMethod);

        var second = await portal.RequestAsync(input with { OperationId = Guid.NewGuid() }, ct);
        var pixInvoice = await db.SolarPlanInvoices.SingleAsync(row => row.Id == second, ct);
        clock.Current = clock.Current.AddMinutes(5);
        var statement = new TestPixStatement();
        var reference = "E" + Guid.NewGuid().ToString("N")[..31];
        statement.Add(pixInvoice.PixTransactionId!, new SolarPixReceipt(pixInvoice.PixTransactionId!, reference, key, 100m, clock.Current.AddMinutes(-1), false));
        var reconciliation = new SolarPlanPix(db, keys, clock);
        Assert.Equal(1, (await reconciliation.ReconcileAsync(statement, ct)).Confirmed);
        Assert.Equal(0, (await reconciliation.ReconcileAsync(statement, ct)).Confirmed);
        var directory = await portal.ReadAsync(1, ct);
        Assert.Equal(first, directory.Active?.Id);
        Assert.Equal(second, directory.Next?.Id);
        Assert.Equal("Pix confirmado", directory.Next?.PaymentMethod);
        Assert.Equal(today.AddMonths(2).AddDays(-1), directory.PaidThrough);

        var pendingId = await portal.RequestAsync(input with { OperationId = Guid.NewGuid() }, ct);
        var pending = await db.SolarPlanInvoices.SingleAsync(row => row.Id == pendingId, ct);
        pending.PixReview = "valor-diferente";
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.CancelSubscriptionAsync(first, paid.Version, ct));
        Assert.Null((await db.SolarPlanInvoices.AsNoTracking().SingleAsync(row => row.Id == first, ct)).RenewalCancelledAt);
        pending.PixReview = null;
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.CancelSubscriptionAsync(first, paid.Version - 1, ct));
        Assert.True(await portal.CancelSubscriptionAsync(first, paid.Version, ct));
        var ending = (await portal.InvoiceAsync(first, ct)).Invoice;
        Assert.Equal("Cancelamento ao fim da vigência", ending.Status);
        Assert.True(ending.MayWithdrawCancellation);
        Assert.Equal(SolarPlanPortal.Cancelled, (await portal.InvoiceAsync(pendingId, ct)).Invoice.Status);
        Assert.NotNull((await db.SolarPlanInvoices.AsNoTracking().SingleAsync(row => row.Id == second, ct)).RenewalCancelledAt);
        Assert.True(await portal.MayUseExtinguisherOperationsAsync(ct));

        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.WithdrawExtinguisherCancellationAsync(first, ending.Version - 1, ct));
        Assert.True(await portal.WithdrawExtinguisherCancellationAsync(first, ending.Version, ct));
        Assert.False(await portal.WithdrawExtinguisherCancellationAsync(first, ending.Version, ct));
        Assert.Null((await db.SolarPlanInvoices.AsNoTracking().SingleAsync(row => row.Id == second, ct)).RenewalCancelledAt);
        Assert.Equal("Em vigor", (await portal.InvoiceAsync(first, ct)).Invoice.Status);
        var updated = (await portal.InvoiceAsync(first, ct)).Invoice;
        Assert.True(await portal.CancelSubscriptionAsync(first, updated.Version, ct));

        clock.Current = new(2040, 7, 3, 15, 0, 0, TimeSpan.Zero);
        Assert.True(await portal.MayUseExtinguisherOperationsAsync(ct));
        Assert.Equal(second, (await portal.ReadAsync(1, ct)).Active?.Id);
        clock.Current = new(2040, 8, 3, 15, 0, 0, TimeSpan.Zero);
        Assert.False(await portal.MayUseExtinguisherOperationsAsync(ct));
        Assert.Null((await portal.ReadAsync(1, ct)).Active);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.WithdrawExtinguisherCancellationAsync(second, updated.Version + 1, ct));

        var field = await Portal("tecnico", matrix);
        Assert.False(await field.MayUseExtinguisherOperationsAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => field.ReadAsync(1, ct));
        var filial = await Portal("admin", branch);
        Assert.False(await filial.MayUseExtinguisherOperationsAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => filial.ReadAsync(1, ct));
        var otherPortal = await Portal("admin", outside);
        Assert.True(await otherPortal.MayUseExtinguisherOperationsAsync(ct));
        Assert.Empty((await otherPortal.ReadAsync(1, ct)).Invoices);
        await Assert.ThrowsAsync<MissingRecord>(() => otherPortal.InvoiceAsync(first, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => otherPortal.WithdrawExtinguisherCancellationAsync(first, updated.Version, ct));

        portal = await Portal("admin", matrix);
        var renewed = await portal.RequestAsync(input with { OperationId = Guid.NewGuid() }, ct);
        Assert.False(await portal.MayUseExtinguisherOperationsAsync(ct));
        var renewal = (await portal.InvoiceAsync(renewed, ct)).Invoice;
        await billing.ConfirmAsync(company.Id, renewed, new("renovacao-" + stamp, 100m, new(2040, 8, 3), renewal.Version),
            "Equipe fictícia", ct);
        Assert.True(await portal.MayUseExtinguisherOperationsAsync(ct));
        Assert.Equal(renewed, (await portal.ReadAsync(1, ct)).Active?.Id);
        Assert.True(await db.Audit.IgnoreQueryFilters().AnyAsync(row => row.CompanyId == company.Id && row.EntityId == second
            && row.Action == "oficina.assinatura_pix_confirmar", ct));
        Assert.True(await db.Audit.IgnoreQueryFilters().AnyAsync(row => row.CompanyId == company.Id && row.EntityId == first
            && row.Action == "oficina.assinatura_retirar_cancelamento", ct));
        await transaction.RollbackAsync(ct);

        static Membership Member(Branch unit, Guid actor, string role) => new()
        { CompanyId = unit.CompanyId, BranchId = unit.Id, AccountId = actor, Role = role, Permissions = Permission.Standard };

        async Task<SolarPlanPortal> Portal(string user, Branch unit)
        {
            var access = await SignIn(db, user, unit.CompanyId, unit.Id);
            return new(db, access, new(db, access), keys, clock, pix);
        }
    }
}
