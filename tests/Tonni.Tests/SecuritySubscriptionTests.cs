using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [RentalPlanBillingFact]
    public async Task SecuritySubscriptionUsesTheConfirmedPriceAndKeepsSuccessiveTermsSeparate()
    {
        await using var db = OpenSecurityPlanAdministration();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var operatorName = "Operador fictício do plano";
        var today = SecuritySubscriptionRules.Today;
        var admin = await SubscriptionCompanyAsync(db);
        var service = new SecuritySubscriptionAdministration(db);
        var portal = new SecuritySubscriptionPortal(db, admin, new(db, admin));
        var withoutOffer = await portal.ListAsync(1, ct);
        Assert.Null(withoutOffer.Trial);
        Assert.Null(withoutOffer.Offer);
        Assert.Empty(withoutOffer.Rows);

        var offer = new SecuritySubscriptionCommercialTerms("Proteção fictícia", 3, 5, 75m, 10m, 750m, 100m);
        var configuration = new SecuritySubscriptionConfiguration(today.AddDays(-3), today.AddDays(10), offer, 0);
        await Assert.ThrowsAsync<InvalidData>(() => service.ConfigureAsync(admin.CompanyId, configuration with { TrialEndsOn = null }, operatorName, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.ConfigureAsync(admin.CompanyId,
            configuration with { Offer = offer with { MonthlyPrice = 1.001m } }, operatorName, ct));
        Assert.Equal(1, await service.ConfigureAsync(admin.CompanyId, configuration, operatorName, ct));
        Assert.Equal(1, await service.ConfigureAsync(admin.CompanyId, configuration, operatorName, ct));
        var listed = await portal.ListAsync(1, ct);
        Assert.Equal(11, listed.Trial!.DaysRemaining);
        Assert.Equal(offer, listed.Offer);
        var input = new SecuritySubscriptionInput(SecuritySubscriptionRules.Monthly, 2, 1, Guid.NewGuid());
        Assert.Equal(95m, (await portal.PreviewAsync(input, ct)).Amount);
        Assert.Equal(950m, (await portal.PreviewAsync(input with { Period = SecuritySubscriptionRules.Annual }, ct)).Amount);
        await Assert.ThrowsAsync<InvalidData>(() => portal.PreviewAsync(input with { ExtraTechnicians = 6 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => portal.PreviewAsync(input with { Period = "semanal" }, ct));

        await Assert.ThrowsAsync<InvalidData>(() => service.ConfigureAsync(admin.CompanyId,
            configuration with { Offer = offer with { MaximumExtraTechnicians = 100, AnnualExtraPrice = 1_000_000_000m } },
            operatorName, ct));
        var newTerms = configuration with { Version = 1, Offer = offer with { MonthlyPrice = 80m, MaximumExtraTechnicians = 350 } };
        Assert.Equal(2, await service.ConfigureAsync(admin.CompanyId, newTerms, operatorName, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.RequestAsync(input, ct));
        input = input with { TermsVersion = 2 };
        var pending = await portal.RequestAsync(input, ct);
        Assert.Equal("PL001", pending.Code);
        Assert.Equal(100m, pending.Quote.Amount);
        Assert.Equal(pending.Id, (await portal.RequestAsync(input, ct)).Id);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.RequestAsync(input with { ExtraTechnicians = 1 }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.RequestAsync(input with { OperationId = Guid.NewGuid() }, ct));

        var approval = new SecuritySubscriptionDecision("aprovar", 1, today, "Aceite fictício");
        var active = await service.ReviewAsync(admin.CompanyId, pending.Id, approval, operatorName, ct);
        Assert.Equal(today.AddMonths(1).AddDays(-1), active.EndsOn);
        Assert.Equal(active, await service.ReviewAsync(admin.CompanyId, pending.Id, approval, operatorName, ct));
        var renewal = await portal.RequestAsync(input with { OperationId = Guid.NewGuid(), Period = SecuritySubscriptionRules.Annual }, ct);
        await Assert.ThrowsAsync<InvalidData>(() => service.ReviewAsync(admin.CompanyId, renewal.Id, approval, operatorName, ct));
        var next = active.EndsOn!.Value.AddDays(1);
        var scheduled = await service.ReviewAsync(admin.CompanyId, renewal.Id, approval with { StartsOn = next }, operatorName, ct);
        var updated = await portal.ListAsync(1, ct);
        Assert.Equal(active.Id, updated.Active!.Id);
        Assert.Equal(scheduled.Id, updated.Scheduled!.Id);
        Assert.Equal("Convertido em plano", updated.Trial!.Status);
        Assert.Null(updated.Trial.DaysRemaining);
        Assert.Equal(next.AddMonths(12).AddDays(-1), scheduled.EndsOn);

        var decline = await portal.RequestAsync(input with { OperationId = Guid.NewGuid() }, ct);
        var declined = await service.ReviewAsync(admin.CompanyId, decline.Id, new("recusar", 1, null, "Teste da recusa"), operatorName, ct);
        Assert.Equal(SecuritySubscriptionRules.Declined, declined.Status);
        var cancel = await portal.RequestAsync(input with { OperationId = Guid.NewGuid() }, ct);
        await portal.CancelAsync(cancel.Id, cancel.Version, ct);
        await portal.CancelAsync(cancel.Id, cancel.Version, ct);
        Assert.NotNull((await portal.ListAsync(1, ct)).Rows[0].CancelledAt);
        Assert.Equal(4, (await service.RequestsAsync(admin.CompanyId, ct)).Length);
        var audit = await db.Audit.AsNoTracking().Where(row => row.CompanyId == admin.CompanyId && row.EntityId == cancel.Id)
            .Select(row => row.Action).ToArrayAsync(ct);
        Assert.Contains("seguranca.assinatura_solicitar", audit);
        Assert.Contains("seguranca.assinatura_cancelar", audit);
        Assert.True(await db.Audit.AnyAsync(row => row.EntityId == admin.CompanyId && row.Action == "seguranca.assinatura_previa", ct));
        await tx.RollbackAsync(ct);
    }

    [RentalPlanBillingFact]
    public async Task SecuritySubscriptionIsRestrictedToTheCompanyAndFinancialAdministratorsAtTheHeadquarters()
    {
        await using var db = OpenSecurityPlanAdministration();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SubscriptionCompanyAsync(db);
        var service = new SecuritySubscriptionAdministration(db);
        var terms = new SecuritySubscriptionConfiguration(null, null, new("Plano fictício", 1, 0, 75m, 0, 750m, 0), 0);
        await service.ConfigureAsync(admin.CompanyId, terms, "Operador fictício", ct);
        var portal = new SecuritySubscriptionPortal(db, admin, new(db, admin));
        var input = new SecuritySubscriptionInput(SecuritySubscriptionRules.Monthly, 0, 1, Guid.NewGuid());
        var request = await portal.RequestAsync(input, ct);

        var branch = new Branch { CompanyId = admin.CompanyId, Name = "Filial fictícia", City = "Sabará" };
        db.AddRange(branch, new Membership { CompanyId = admin.CompanyId, BranchId = branch.Id, AccountId = admin.User.Id,
            Role = Roles.Administrator, Permissions = [Permission.Finance] });
        await db.SaveChangesAsync(ct);
        var branchAdmin = await SignIn(db, "admin", admin.CompanyId, branch.Id);
        await Assert.ThrowsAsync<AccessDenied>(() => new SecuritySubscriptionPortal(db, branchAdmin, new(db, branchAdmin)).ListAsync(1, ct));
        var tech = await SignIn(db, "tecnico");
        await Assert.ThrowsAsync<AccessDenied>(() => new SecuritySubscriptionPortal(db, tech, new(db, tech)).RequestAsync(input, ct));
        var other = await SubscriptionCompanyAsync(db);
        var otherPortal = new SecuritySubscriptionPortal(db, other, new(db, other));
        Assert.Empty((await otherPortal.ListAsync(1, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => otherPortal.CancelAsync(request.Id, request.Version, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => service.ReviewAsync(other.CompanyId, request.Id, new("recusar", 1, null, "Fictício"), "Operador", ct));
        await tx.RollbackAsync(ct);
    }

    private static TonniDb OpenSecurityPlanAdministration() => new((DbContextOptions<TonniDb>)TonniDb.UseTonniMySql(
        new DbContextOptionsBuilder<TonniDb>(), Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options, Products.Find("seguranca")!);

    private static async Task<Access> SubscriptionCompanyAsync(TonniDb db)
    {
        var demo = await SignIn(db, "admin");
        var tag = Guid.NewGuid().ToString("N")[..8];
        var company = new Company { Name = "Empresa fictícia de assinatura " + tag };
        var matrix = new Branch { CompanyId = company.Id, Name = "Matriz fictícia", City = "Contagem", Headquarters = true };
        db.AddRange(company, matrix, new Membership { CompanyId = company.Id, BranchId = matrix.Id, AccountId = demo.User.Id,
            Role = Roles.Administrator, Permissions = [Permission.Finance] });
        await db.SaveChangesAsync();
        return await SignIn(db, "admin", company.Id, matrix.Id);
    }
}
