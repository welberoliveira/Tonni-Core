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
    [RentalPlanBillingFact]
    public async Task RentalPlanBillingShowsTheOutstandingAmountAndKeepsTheReversalHistory()
    {
        await using var db = OpenPlanBilling();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var demo = await SignIn(db, "admin");
        var company = new Company { Name = "Empresa fictícia do plano" };
        var matrix = new Branch { CompanyId = company.Id, Name = "Matriz fictícia", City = "Contagem", Headquarters = true };
        db.AddRange(company, matrix, new Membership { CompanyId = company.Id, BranchId = matrix.Id, AccountId = demo.User.Id,
            Role = Roles.Administrator, Permissions = [Permission.Finance] });
        await db.SaveChangesAsync(ct);
        var admin = await SignIn(db, "admin", company.Id, matrix.Id);
        var protection = new EphemeralDataProtectionProvider();
        var billing = new RentalPlanBilling(db, protection);
        var portal = new RentalPlanPortal(db, admin, new(db, admin), protection);
        Assert.Null((await portal.ListAsync(null, null, 1, ct)).Plan);

        var today = WorkshopPayables.Today;
        var period = new DateOnly(today.Year, today.Month, 1);
        var terms = new RentalPlanTerms("Plano fictício Locação", period, null, 0);
        var issuer = "Operador fictício";
        Assert.Equal(1, await billing.ConfigureAsync(company.Id, terms, issuer, ct));
        Assert.Equal(1, await billing.ConfigureAsync(company.Id, terms, issuer, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => billing.ConfigureAsync(company.Id, terms with { Name = "Outra revisão" }, issuer, ct));
        var invoice = new RentalPlanIssue("LOCA-QA-001", period, today.AddDays(-1), 150m);
        var pix = new RentalPlanPixRecipient("EMAIL", "plano-locacao@example.invalid", "Tonni de teste", "Belo Horizonte");
        var id = await billing.IssueAsync(company.Id, invoice, pix, issuer, ct);
        Assert.Equal(id, await billing.IssueAsync(company.Id, invoice, pix, issuer, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => billing.IssueAsync(company.Id, invoice with { Amount = 160m }, pix, issuer, ct));
        await Assert.ThrowsAsync<InvalidData>(() => billing.IssueAsync(company.Id, invoice with { Reference = "LOCA-QA-duplicada" }, pix, issuer, ct));
        var listing = await portal.ListAsync("MP001", RentalPlanPortal.Late, 1, ct);
        Assert.Equal(id, listing.Next!.Id);
        Assert.Equal("MP001", Assert.Single(listing.Rows).Number);
        var issued = await portal.ReadAsync(id, ct);
        Assert.Contains("5406150.00", issued.Pix!.Payload);
        var stored = await db.RentalPlanInvoices.AsNoTracking().SingleAsync(row => row.Id == id, ct);
        Assert.DoesNotContain(pix.Key, stored.ProtectedPixKey);
        Assert.DoesNotContain(issued.Pix.Payload, stored.ProtectedPixKey);
        Assert.Empty(issued.Payments);

        var receipt = new RentalPlanReceipt("PG-QA/001", today, 50m, "Pix", 1);
        var payment = await billing.ReceiveAsync(company.Id, id, receipt, issuer, ct);
        Assert.Equal(payment, await billing.ReceiveAsync(company.Id, id, receipt, issuer, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => billing.ReceiveAsync(company.Id, id, receipt with { Amount = 51m }, issuer, ct));
        await Assert.ThrowsAsync<InvalidData>(() => billing.CancelAsync(company.Id, id, 2, "Motivo fictício", issuer, ct));
        var part = await portal.ReadAsync(id, ct);
        Assert.Equal(100m, part.Invoice.Balance);
        Assert.Contains("5406100.00", part.Pix!.Payload);
        var final = await billing.ReceiveAsync(company.Id, id, new("PG-QA/002", today, 100m, "Transferência", 2), issuer, ct);
        Assert.Null((await portal.ReadAsync(id, ct)).Pix);
        Assert.Null((await portal.ListAsync(null, RentalPlanPortal.Paid, 1, ct)).Next);
        Assert.Equal(4, await billing.ReverseAsync(company.Id, id, final, 3, "Estorno fictício", issuer, ct));
        Assert.Equal(4, await billing.ReverseAsync(company.Id, id, final, 3, "Estorno fictício", issuer, ct));
        Assert.Equal(5, await billing.ReverseAsync(company.Id, id, payment, 4, "Estorno do primeiro teste", issuer, ct));
        Assert.Equal(6, await billing.CancelAsync(company.Id, id, 5, "Substituição fictícia", issuer, ct));
        var cancelled = await portal.ReadAsync(id, ct);
        Assert.Equal(RentalPlanPortal.Cancelled, cancelled.Invoice.Status);
        Assert.Null(cancelled.Pix);
        Assert.All(cancelled.Payments, row => Assert.NotNull(row.ReversedAt));

        var replacement = await billing.IssueAsync(company.Id, invoice with { Reference = "LOCA-QA-002" }, null, issuer, ct);
        Assert.Equal("MP002", (await portal.ReadAsync(replacement, ct)).Invoice.Number);
        Assert.Contains(await db.Audit.AsNoTracking().Where(row => row.EntityId == id).Select(row => row.Action).ToArrayAsync(ct),
            action => action == "locacao.meu_plano_pix_consultar");
        Assert.Equal(6, (await billing.InvoiceAsync(company.Id, id, ct)).Version);
        await tx.RollbackAsync(ct);
    }

    [RentalPlanBillingFact]
    public async Task RentalPlanIsPrivateToTheFinanceAdministratorOfTheCompanyHeadquarters()
    {
        await using var db = OpenPlanBilling();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var signedIn = await SignIn(db, "admin");
        var headquarters = signedIn.Units.First(unit => unit.CompanyId == signedIn.CompanyId && RentalPlanPortal.CanRead(unit));
        var matrix = await SignIn(db, "admin", headquarters.CompanyId, headquarters.BranchId);
        var protection = new EphemeralDataProtectionProvider();
        var billing = new RentalPlanBilling(db, protection);
        var day = WorkshopPayables.Today;
        var month = new DateOnly(day.Year, day.Month, 1);
        await billing.ConfigureAsync(matrix.CompanyId, new("Plano fictício", month, null, 0), "Operador fictício", ct);
        var id = await billing.IssueAsync(matrix.CompanyId, new("FAT-QA-01", month, day.AddDays(20), 99m), null, "Operador fictício", ct);
        var other = matrix.Units.First(unit => unit.CompanyId != matrix.CompanyId && unit.IsHeadquarters && unit.Administrator && unit.Can(Permission.Finance));
        var outside = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var portal = new RentalPlanPortal(db, outside, new(db, outside), protection);
        Assert.Null((await portal.ListAsync(null, null, 1, ct)).Plan);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.ReadAsync(id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => billing.InvoiceAsync(other.CompanyId, id, ct));

        var branch = matrix.Units.First(unit => unit.CompanyId == matrix.CompanyId && !unit.IsHeadquarters && unit.Administrator);
        var branchAdmin = await SignIn(db, "admin", branch.CompanyId, branch.BranchId);
        var branchPortal = new RentalPlanPortal(db, branchAdmin, new(db, branchAdmin), protection);
        await Assert.ThrowsAsync<AccessDenied>(() => branchPortal.ReadAsync(id, ct));
        var tech = await SignIn(db, "tecnico");
        var technician = new RentalPlanPortal(db, tech, new(db, tech), protection);
        await Assert.ThrowsAsync<AccessDenied>(() => technician.ListAsync(null, null, 1, ct));
        await tx.RollbackAsync(ct);
    }

    private static TonniDb OpenPlanBilling() => new(
        (DbContextOptions<TonniDb>)TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options,
        Products.Find("locacao")!);
}

public sealed class RentalPlanBillingFactAttribute : FactAttribute
{
    public RentalPlanBillingFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")))
            Skip = "Configure a conexão de faturamento do MySQL de testes para verificar as operações administrativas do plano.";
    }
}
