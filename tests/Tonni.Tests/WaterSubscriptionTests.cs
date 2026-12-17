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
    public async Task WaterSubscriptionKeepsOffersInvoicesAndPaidPeriodsWithinTheCompany()
    {
        var product = Products.Find("agua-e-gas")!;
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, product);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var adminId = (await SignIn(db, "admin")).User.Id;
        var technicianId = (await SignIn(db, "tecnico")).User.Id;
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var company = new Company { Name = "Assinatura fictícia Água e Gás " + stamp };
        var independent = new Company { Name = "Assinatura independente " + stamp };
        var matrix = new Branch { CompanyId = company.Id, Name = "Matriz fictícia", Headquarters = true };
        var branch = new Branch { CompanyId = company.Id, Name = "Filial fictícia" };
        var outside = new Branch { CompanyId = independent.Id, Name = "Matriz independente", Headquarters = true };
        var manager = Link(matrix, adminId, Roles.Administrator);
        db.AddRange(company, independent, matrix, branch, outside, manager, Link(branch, adminId, Roles.Administrator),
            Link(outside, adminId, Roles.Administrator), Link(matrix, technicianId, Roles.Technician));
        await db.SaveChangesAsync(ct);

        var clock = new ReconciliationTestClock(new(2040, 8, 10, 16, 0, 0, TimeSpan.Zero));
        var day = new DateOnly(2040, 8, 10);
        var protection = new EphemeralDataProtectionProvider();
        const string key = "assinatura-agua@example.invalid";
        var pix = new SolarPlanPixConfig("EMAIL", key, "Recebedor fictício", "Belo Horizonte");
        var billing = new SolarPlanAdministration(db, clock);
        var specification = new SolarPlanOfferChange("distribuicao-" + stamp, "Oferta fictícia de distribuição", "Mensalidade fictícia",
            ["Rotas", "Estoque"], 120m, false, 0);
        var offer = await billing.ConfigureAsync(specification, ct);
        var portal = await Portal("admin", matrix);
        Assert.DoesNotContain((await portal.ReadAsync(1, ct)).Offers, row => row.Code == offer.Code);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.PreviewAsync(new(Guid.NewGuid(), offer.Code, offer.Version), ct));
        offer = await billing.ConfigureAsync(specification with { Published = true, Version = offer.Version }, ct);
        Assert.Contains((await portal.ReadAsync(1, ct)).Offers, row => row.Code == offer.Code);
        var issue = new SolarPlanRequest(Guid.NewGuid(), offer.Code, offer.Version);

        var quote = await portal.PreviewAsync(issue, ct);
        Assert.Equal((day, day.AddDays(7), 120m), (quote.EstimatedStart, quote.DueOn, quote.Offer.Amount));
        var first = await portal.RequestAsync(issue, ct);
        Assert.Equal(first, await portal.RequestAsync(issue, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.RequestAsync(issue with { OperationId = Guid.NewGuid() }, ct));
        var detail = await portal.InvoiceAsync(first, ct);
        Assert.Equal("FA001", detail.Invoice.Number);
        Assert.Equal("Aguardando pagamento", detail.Invoice.Status);
        Assert.Contains(key, detail.PixPayload);
        var stored = await db.SolarPlanInvoices.AsNoTracking().SingleAsync(row => row.Id == first, ct);
        Assert.StartsWith("FA", stored.PixTransactionId);
        Assert.DoesNotContain(key, stored.ProtectedPixKey);
        await Assert.ThrowsAsync<MissingRecord>(() => billing.ConfirmAsync(independent.Id, first,
            new("fora-" + stamp, 120m, day, detail.Invoice.Version), "Operador fictício", ct));
        await Assert.ThrowsAsync<InvalidData>(() => billing.ConfirmAsync(company.Id, first,
            new("parcial-" + stamp, 12m, day, detail.Invoice.Version), "Operador fictício", ct));
        var payment = new SolarPlanPayment("transferencia-ficticia-" + stamp, 120m, day, detail.Invoice.Version);
        var paid = await billing.ConfirmAsync(company.Id, first, payment, "Operador fictício", ct);
        Assert.Equal(paid, await billing.ConfirmAsync(company.Id, first, payment, "Operador fictício", ct));
        Assert.Equal((day, day.AddMonths(1).AddDays(-1)), (paid.StartsOn, paid.Through));
        Assert.Null((await portal.InvoiceAsync(first, ct)).PixPayload);

        var second = await portal.RequestAsync(issue with { OperationId = Guid.NewGuid() }, ct);
        var secondRow = await db.SolarPlanInvoices.AsNoTracking().SingleAsync(row => row.Id == second, ct);
        clock.Current = clock.Current.AddMinutes(3);
        var statement = new TestPixStatement();
        statement.Add(secondRow.PixTransactionId!, new SolarPixReceipt(secondRow.PixTransactionId!, "E" + Guid.NewGuid().ToString("N")[..31],
            key, 120m, clock.Current.AddMinutes(-1), false));
        var reconciliation = new SolarPlanPix(db, protection, clock);
        Assert.Equal(1, (await reconciliation.ReconcileAsync(statement, ct)).Confirmed);
        Assert.Equal(0, (await reconciliation.ReconcileAsync(statement, ct)).Confirmed);
        var directory = await portal.ReadAsync(1, ct);
        Assert.Equal(first, directory.Active?.Id);
        Assert.Equal((second, day.AddMonths(1), "Pix confirmado"), (directory.Next?.Id, directory.Next?.StartsOn, directory.Next?.PaymentMethod));
        Assert.Equal(day.AddMonths(2).AddDays(-1), directory.PaidThrough);

        var unpaid = await portal.RequestAsync(issue with { OperationId = Guid.NewGuid() }, ct);
        Assert.True(await portal.CancelSubscriptionAsync(first, paid.Version, ct));
        var ending = (await portal.InvoiceAsync(first, ct)).Invoice;
        Assert.Equal("Cancelamento ao fim da vigência", ending.Status);
        Assert.True(ending.MayWithdrawCancellation);
        Assert.Equal(SolarPlanPortal.Cancelled, (await portal.InvoiceAsync(unpaid, ct)).Invoice.Status);
        Assert.True(await portal.WithdrawCancellationAsync(first, ending.Version, ct));
        Assert.Equal("Em vigor", (await portal.InvoiceAsync(first, ct)).Invoice.Status);
        Assert.Equal(second, (await portal.ReadAsync(1, ct)).Next?.Id);

        var filial = await Portal("admin", branch);
        await Assert.ThrowsAsync<AccessDenied>(() => filial.ReadAsync(1, ct));
        var tech = await Portal("tecnico", matrix);
        await Assert.ThrowsAsync<AccessDenied>(() => tech.PreviewAsync(issue, ct));
        var other = await Portal("admin", outside);
        Assert.Empty((await other.ReadAsync(1, ct)).Invoices);
        await Assert.ThrowsAsync<MissingRecord>(() => other.InvoiceAsync(first, ct));
        var otherInvoice = await other.RequestAsync(issue with { OperationId = Guid.NewGuid() }, ct);
        Assert.Equal("FA001", (await other.InvoiceAsync(otherInvoice, ct)).Invoice.Number);
        Assert.True(await other.CancelInvoiceAsync(otherInvoice, 1, ct));
        Assert.Equal(SolarPlanPortal.Cancelled, (await other.InvoiceAsync(otherInvoice, ct)).Invoice.Status);
        portal = await Portal("admin", matrix);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.InvoiceAsync(otherInvoice, ct));
        var membership = await db.Memberships.SingleAsync(row => row.Id == manager.Id, ct);
        membership.Permissions = membership.Permissions.Where(permission => permission != Permission.Finance).ToArray();
        membership.Version++;
        await db.SaveChangesAsync(ct);
        var persistedPermissions = await db.Memberships.AsNoTracking().Where(row => row.Id == manager.Id)
            .Select(row => row.Permissions).SingleAsync(ct);
        Assert.DoesNotContain(Permission.Finance, persistedPermissions);
        await Assert.ThrowsAsync<AccessDenied>(() => portal.RequestAsync(issue with { OperationId = Guid.NewGuid() }, ct));
        Assert.Contains(await db.Audit.IgnoreQueryFilters().Where(row => row.CompanyId == company.Id && row.BranchId == matrix.Id).ToListAsync(ct),
            row => row.EntityId == second && row.Action == "agua.assinatura_pix_confirmar");
        await transaction.RollbackAsync(ct);

        static Membership Link(Branch unit, Guid actor, string role) => new()
        { CompanyId = unit.CompanyId, BranchId = unit.Id, AccountId = actor, Role = role, Permissions = Permission.Standard };

        async Task<SolarPlanPortal> Portal(string user, Branch unit)
        {
            var access = await SignIn(db, user, unit.CompanyId, unit.Id);
            return new(db, access, new(db, access), protection, clock, pix);
        }
    }
}
