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
    [SolarCompanyExportFact]
    public async Task SolarPlanConfirmsOnlyItsInvoiceAndCancelsBillingWhenTheCompanyCloses()
    {
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, Products.Find("energia-solar")!);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var account = (await SignIn(db, "admin")).User.Id;
        var technician = (await SignIn(db, "tecnico")).User.Id;
        var company = new Company { Name = "Assinatura fictícia " + stamp };
        var other = new Company { Name = "Assinatura independente " + stamp };
        var matrix = new Branch { CompanyId = company.Id, Name = "Matriz de teste", Headquarters = true };
        var branch = new Branch { CompanyId = company.Id, Name = "Filial de teste" };
        var outside = new Branch { CompanyId = other.Id, Name = "Matriz de outra empresa", Headquarters = true };
        db.AddRange(company, other, matrix, branch, outside);
        db.Memberships.AddRange(new[] { matrix, branch, outside }.Select(unit => new Membership
        {
            CompanyId = unit.CompanyId, BranchId = unit.Id, AccountId = account, Role = Roles.Administrator, Permissions = Permission.Standard
        }));
        db.Memberships.Add(new Membership { CompanyId = company.Id, BranchId = matrix.Id, AccountId = technician,
            Role = Roles.Technician, Permissions = [Permission.Finance] });
        await db.SaveChangesAsync(ct);

        var clock = new SolarPlanTestClock(new DateTimeOffset(2026, 12, 4, 1, 0, 0, TimeSpan.Zero));
        var day = new DateOnly(2026, 12, 3);
        var protection = new EphemeralDataProtectionProvider();
        var pix = new SolarPlanPixConfig("EMAIL", "financeiro@example.invalid", "Recebedor fictício", "Belo Horizonte");
        var billing = new SolarPlanAdministration(db, clock);
        var offer = new SolarPlanOfferChange("teste-" + stamp, "Oferta solar fictícia", "Demonstração de fatura.",
            ["Propostas", "propostas", "Projetos"], 80.25m, true, 0);
        var configured = await billing.ConfigureAsync(offer, ct);
        Assert.Equal(["Propostas", "Projetos"], configured.Features);
        var hidden = await billing.ConfigureAsync(offer with { Code = "rascunho-" + stamp, Published = false }, ct);

        var matrixAccess = await SignIn(db, "admin", company.Id, matrix.Id);
        var portal = Portal(matrixAccess);
        var directory = await portal.ReadAsync(1, ct);
        Assert.Null(directory.Active);
        Assert.DoesNotContain(directory.Offers, row => row.Code == hidden.Code);
        var request = new SolarPlanRequest(Guid.NewGuid(), configured.Code, configured.Version);
        var quote = await portal.PreviewAsync(request, ct);
        Assert.Equal(day.AddDays(7), quote.DueOn);
        Assert.Equal(80.25m, quote.Offer.Amount);
        var invoice = await portal.RequestAsync(request, ct);
        Assert.Equal(invoice, await portal.RequestAsync(request, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.RequestAsync(request with { OperationId = Guid.NewGuid() }, ct));

        var awaiting = await portal.InvoiceAsync(invoice, ct);
        Assert.Equal("Aguardando pagamento", awaiting.Invoice.Status);
        Assert.Contains("financeiro@example.invalid", awaiting.PixPayload);
        var protectedKey = await db.SolarPlanInvoices.AsNoTracking().Where(row => row.Id == invoice)
            .Select(row => row.ProtectedPixKey).SingleAsync(ct);
        Assert.DoesNotContain("financeiro@example.invalid", protectedKey);
        var payment = new SolarPlanPayment("registro-" + stamp, 80.25m, day, awaiting.Invoice.Version);
        await Assert.ThrowsAsync<InvalidData>(() => billing.ConfirmAsync(company.Id, invoice, payment with { Amount = 1 }, "Operador fictício", ct));
        configured = await billing.ConfigureAsync(offer with { Version = configured.Version, Amount = 85 }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.PreviewAsync(request, ct));
        var paid = await billing.ConfirmAsync(company.Id, invoice, payment, "Operador fictício", ct);
        Assert.Equal("Em vigor", paid.Status);
        Assert.Equal(day.AddMonths(1).AddDays(-1), paid.Through);
        Assert.Equal(paid, await billing.ConfirmAsync(company.Id, invoice, payment, "Operador fictício", ct));
        Assert.Null((await portal.InvoiceAsync(invoice, ct)).PixPayload);
        Assert.Equal(80.25m, (await portal.InvoiceAsync(invoice, ct)).Invoice.Amount);

        var branchAccess = await SignIn(db, "admin", company.Id, branch.Id);
        await Assert.ThrowsAsync<AccessDenied>(() => Portal(branchAccess).ReadAsync(1, ct));
        var techAccess = await SignIn(db, "tecnico", company.Id, matrix.Id);
        await Assert.ThrowsAsync<AccessDenied>(() => Portal(techAccess).InvoiceAsync(invoice, ct));
        var otherAccess = await SignIn(db, "admin", other.Id, outside.Id);
        await Assert.ThrowsAsync<MissingRecord>(() => Portal(otherAccess).InvoiceAsync(invoice, ct));

        matrixAccess = await SignIn(db, "admin", company.Id, matrix.Id);
        portal = Portal(matrixAccess);
        request = new SolarPlanRequest(Guid.NewGuid(), configured.Code, configured.Version);
        var renewal = await portal.RequestAsync(request, ct);
        var renewalState = (await portal.InvoiceAsync(renewal, ct)).Invoice;
        Assert.True(await portal.CancelSubscriptionAsync(invoice, paid.Version, ct));
        Assert.False(await portal.CancelSubscriptionAsync(invoice, paid.Version, ct));
        Assert.Equal("Cancelamento ao fim da vigência", (await portal.ReadAsync(1, ct)).Active?.Status);
        Assert.Equal(SolarPlanPortal.Cancelled, (await portal.InvoiceAsync(renewal, ct)).Invoice.Status);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => billing.ConfirmAsync(company.Id, renewal,
            new("renovacao-" + stamp, 85, day, renewalState.Version), "Operador fictício", ct));

        var replacement = await portal.RequestAsync(request with { OperationId = Guid.NewGuid() }, ct);
        var scheduled = await billing.ConfirmAsync(company.Id, replacement,
            new("novo-" + stamp, 85, day, 1), "Operador fictício", ct);
        Assert.Equal("Programada", scheduled.Status);
        Assert.Equal(day.AddMonths(1), scheduled.StartsOn);
        var pending = await portal.RequestAsync(request with { OperationId = Guid.NewGuid() }, ct);

        var life = new SolarCompanyLifecycle(db, matrixAccess, new(db, matrixAccess), clock);
        var before = await life.ReadAsync(ct);
        await life.CloseAsync(before.Version, SolarCompanyLifecycle.ConfirmationText, ct);
        var historical = await db.SolarPlanInvoices.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == company.Id).ToArrayAsync(ct);
        Assert.All(historical.Where(row => row.PaidOn.HasValue), row => Assert.NotNull(row.AccessEndedAt));
        Assert.NotNull(Assert.Single(historical, row => row.Id == pending).CancelledAt);
        await Assert.ThrowsAsync<MissingRecord>(() => billing.ConfirmAsync(company.Id, pending,
            new("fechada-" + stamp, 85, day, 1), "Operador fictício", ct));
        var closed = await SignIn(db, "admin", company.Id, matrix.Id);
        var recovery = new SolarCompanyLifecycle(db, closed, new(db, closed), clock);
        var closedCompany = Assert.Single(await recovery.ListSuspendedAsync(ct), row => row.Company == company.Id);
        await recovery.RestoreAsync(company.Id, closedCompany.Version, ct);
        var restored = await SignIn(db, "admin", company.Id, matrix.Id);
        var final = await Portal(restored).ReadAsync(1, ct);
        Assert.Null(final.Active);
        Assert.Null(final.Next);
        Assert.Equal(4, final.Invoices.Count);
        Assert.Contains(final.Invoices, row => row.Status == "Encerrada com a empresa" && row.Id == invoice && row.PaidOn == day);
        await transaction.RollbackAsync(ct);

        SolarPlanPortal Portal(Access access) => new(db, access, new(db, access), protection, clock, pix);
    }

    private sealed class SolarPlanTestClock(DateTimeOffset current) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => current;
    }
}
