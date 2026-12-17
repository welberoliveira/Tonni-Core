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
    public async Task ClimateSubscriptionSeparatesCompanyConsultationManagementAndPix()
    {
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, Products.Find("climatizacao")!);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var adminId = (await SignIn(db, "admin")).User.Id;
        var technicianId = (await SignIn(db, "tecnico")).User.Id;
        var company = new Company { Name = "Assinatura de Climatização fictícia" };
        var other = new Company { Name = "Assinatura de outra empresa" };
        var matrix = new Branch { CompanyId = company.Id, Name = "Matriz fictícia", Headquarters = true };
        var branch = new Branch { CompanyId = company.Id, Name = "Filial fictícia" };
        var outside = new Branch { CompanyId = other.Id, Name = "Matriz independente", Headquarters = true };
        var editor = Membership(matrix, adminId);
        var reader = Membership(matrix, technicianId);
        reader.Role = Roles.Technician;
        reader.Permissions = [Permission.Finance, ClimatePermissions.SubscriptionReadOnly];
        db.AddRange(company, other, matrix, branch, outside, editor, reader, Membership(branch, adminId), Membership(outside, adminId));
        await db.SaveChangesAsync(ct);

        var clock = new ReconciliationTestClock(new(2040, 6, 3, 16, 0, 0, TimeSpan.Zero));
        var protection = new EphemeralDataProtectionProvider();
        const string key = "assinatura-clima@example.invalid";
        var pix = new SolarPlanPixConfig("EMAIL", key, "Recebedor fictício", "Belo Horizonte");
        var billing = new SolarPlanAdministration(db, clock);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var configured = new SolarPlanOfferChange("clima-" + tag, "Plano inicial fictício", "Assinatura fictícia.", ["Manutenção"], 100m, true, 0);
        await Assert.ThrowsAsync<InvalidData>(() => billing.ConfigureAsync(configured with { Modules = [SolarPlanModules.Radar] }, ct));
        var offer = await billing.ConfigureAsync(configured, ct);
        Assert.Empty(offer.Modules);
        var input = new SolarPlanRequest(Guid.NewGuid(), offer.Code, offer.Version);
        var portal = await SignInFor("admin", matrix);
        Assert.True(portal.MayManage);
        Assert.Equal(100m, (await portal.PreviewAsync(input, ct)).Offer.Amount);
        var id = await portal.RequestAsync(input, ct);
        Assert.Equal(id, await portal.RequestAsync(input, ct));
        var first = await portal.InvoiceAsync(id, ct);
        Assert.Equal("FC001", first.Invoice.Number);
        Assert.Contains(key, first.PixPayload);
        var saved = await db.SolarPlanInvoices.AsNoTracking().SingleAsync(row => row.Id == id, ct);
        Assert.StartsWith("FC", saved.PixTransactionId);
        Assert.DoesNotContain(key, saved.ProtectedPixKey);

        var consultation = await SignInFor("tecnico", matrix);
        Assert.False(consultation.MayManage);
        var readable = await consultation.InvoiceAsync(id, ct);
        Assert.Equal("Aguardando pagamento", readable.Invoice.Status);
        Assert.Null(readable.PixPayload);
        Assert.Null(readable.PixReceiver);
        Assert.False(Assert.Single((await consultation.ReadAsync(1, ct)).Invoices).MayCancelInvoice);
        await Assert.ThrowsAsync<AccessDenied>(() => consultation.PreviewAsync(input, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => consultation.RequestAsync(input, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => consultation.CancelInvoiceAsync(id, first.Invoice.Version, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => consultation.CancelSubscriptionAsync(id, first.Invoice.Version, ct));

        var otherPortal = await SignInFor("admin", outside);
        Assert.Empty((await otherPortal.ReadAsync(1, ct)).Invoices);
        await Assert.ThrowsAsync<MissingRecord>(() => otherPortal.InvoiceAsync(id, ct));
        var branchPortal = await SignInFor("admin", branch);
        await Assert.ThrowsAsync<AccessDenied>(() => branchPortal.ReadAsync(1, ct));
        editor.Permissions = [Permission.Finance, ClimatePermissions.SubscriptionDenied];
        await db.SaveChangesAsync(ct);
        var denied = await SignInFor("admin", matrix);
        await Assert.ThrowsAsync<AccessDenied>(() => denied.InvoiceAsync(id, ct));

        clock.Current = clock.Current.AddMinutes(5);
        var statement = new TestPixStatement();
        var reference = "E" + Guid.NewGuid().ToString("N")[..31];
        statement.Add(saved.PixTransactionId!, new SolarPixReceipt(saved.PixTransactionId!, reference, key, saved.Amount, clock.Current.AddMinutes(-1), false));
        var reconciliation = new SolarPlanPix(db, protection, clock);
        Assert.Equal(1, (await reconciliation.ReconcileAsync(statement, ct)).Confirmed);
        Assert.Equal(0, (await reconciliation.ReconcileAsync(statement, ct)).Confirmed);
        consultation = await SignInFor("tecnico", matrix);
        Assert.Equal(id, (await consultation.ReadAsync(1, ct)).Active?.Id);
        Assert.False((await consultation.InvoiceAsync(id, ct)).Invoice.MayCancelSubscription);
        Assert.True(await db.Audit.IgnoreQueryFilters().AnyAsync(row => row.CompanyId == company.Id && row.EntityId == id
            && row.Action == "clima.assinatura_pix_confirmar", ct));

        var restored = await db.Memberships.SingleAsync(row => row.Id == editor.Id, ct);
        restored.Permissions = Permission.Standard;
        await db.SaveChangesAsync(ct);
        portal = await SignInFor("admin", matrix);
        var next = await billing.ConfigureAsync(configured with { Code = "clima-maior-" + tag, Name = "Plano maior fictício", Amount = 140m }, ct);
        var change = new SolarPlanRequest(Guid.NewGuid(), next.Code, next.Version);
        var preview = await portal.PreviewAsync(change, ct);
        Assert.Equal("FC001", preview.Upgrade?.PreviousNumber);
        var detailed = preview.Upgrade!;
        var nextInvoice = await portal.RequestAsync(change with { UpgradeFrom = detailed.FromInvoice,
            UpgradeVersion = detailed.FromVersion, UpgradeOn = detailed.PayOn }, ct);
        var nextView = (await portal.InvoiceAsync(nextInvoice, ct)).Invoice;
        Assert.Equal("FC002", nextView.Number);
        Assert.True(await portal.CancelInvoiceAsync(nextInvoice, nextView.Version, ct));
        await transaction.RollbackAsync(ct);

        static Membership Membership(Branch unit, Guid actor) => new() { CompanyId = unit.CompanyId, BranchId = unit.Id,
            AccountId = actor, Role = Roles.Administrator, Permissions = Permission.Standard };

        async Task<SolarPlanPortal> SignInFor(string user, Branch unit)
        {
            var access = await SignIn(db, user, unit.CompanyId, unit.Id);
            return new(db, access, new(db, access), protection, clock, pix);
        }
    }
}

