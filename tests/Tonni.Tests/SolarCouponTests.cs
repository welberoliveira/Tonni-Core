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
    public async Task SolarCouponsEnableCompanyModulesAndLeavePaidPlanSnapshotsIntact()
    {
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, Products.Find("energia-solar")!);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var account = (await SignIn(db, "admin")).User.Id;
        var technician = (await SignIn(db, "tecnico")).User.Id;
        var company = new Company { Name = "Energia Solar de teste" };
        var other = new Company { Name = "Energia Solar independente" };
        var legacy = new Company { Name = "Energia Solar anterior à migração", SolarLegacyModules = true };
        var matrix = new Branch { CompanyId = company.Id, Name = "Matriz", Headquarters = true };
        var branch = new Branch { CompanyId = company.Id, Name = "Filial" };
        var outside = new Branch { CompanyId = other.Id, Name = "Outra matriz", Headquarters = true };
        var oldMatrix = new Branch { CompanyId = legacy.Id, Name = "Matriz anterior", Headquarters = true };
        db.AddRange(company, other, legacy, matrix, branch, outside, oldMatrix);
        db.Memberships.AddRange(new[] { matrix, branch, outside, oldMatrix }.Select(unit => new Membership
        {
            CompanyId = unit.CompanyId, BranchId = unit.Id, AccountId = account, Role = Roles.Administrator, Permissions = Permission.Standard
        }));
        db.Memberships.Add(new Membership { CompanyId = company.Id, BranchId = branch.Id, AccountId = technician,
            Role = Roles.Technician, Permissions = [Permission.Operations] });
        await db.SaveChangesAsync(ct);

        var clock = new SolarCouponClock(new DateTimeOffset(2026, 12, 4, 2, 0, 0, TimeSpan.Zero));
        var day = new DateOnly(2026, 12, 3);
        var billing = new SolarPlanAdministration(db, clock);
        var proof = Guid.NewGuid().ToString("N")[..8];
        const string radar = SolarPlanModules.Radar, comparison = SolarPlanModules.Comparison;
        var offer = new SolarPlanOfferChange("cupons-" + proof, "Plano fictício com módulos", "Oferta local de teste.",
            [], 120, true, 0, [comparison]);
        var published = await billing.ConfigureAsync(offer, ct);
        await Assert.ThrowsAsync<InvalidData>(() => billing.ConfigureAsync(offer with { Code = "invalido-" + proof, Modules = ["outro-produto"] }, ct));
        var campaign = new SolarCouponIssue("Teste de campanha", [radar], day, 2, 1);
        var issued = await billing.IssueCouponAsync(campaign, "Faturamento de teste", ct);
        var unused = await billing.IssueCouponAsync(campaign, "Faturamento de teste", ct);
        Assert.True(await billing.DisableCouponAsync(unused.Coupon.Id, "Outro operador fictício", ct));
        Assert.False(await billing.DisableCouponAsync(unused.Coupon.Id, "Outro operador fictício", ct));
        var stored = await db.SolarPlanCoupons.AsNoTracking().SingleAsync(item => item.Id == issued.Coupon.Id, ct);
        Assert.DoesNotContain(issued.Code.Replace("-", ""), stored.CodeHash);

        var previous = await SignIn(db, "admin", legacy.Id, oldMatrix.Id);
        Assert.All((await Modules(previous).ReadAsync(ct)).Modules, module => Assert.True(module.IncludedBeforeMigration));

        var user = await SignIn(db, "admin", company.Id, matrix.Id);
        var modules = Modules(user);
        var portal = new SolarPlanPortal(db, user, new(db, user), new EphemeralDataProtectionProvider(), clock);
        Assert.All((await modules.ReadAsync(ct)).Modules, module => Assert.False(module.Enabled));
        await Assert.ThrowsAsync<SolarModuleUnavailable>(() => modules.LoadForRequestAsync("/api/v1/RELATORIOS/comercial", ct));
        await Assert.ThrowsAsync<InvalidData>(() => modules.RedeemAsync(new(unused.Code), ct));
        var benefit = await modules.RedeemAsync(new(" " + issued.Code.ToLowerInvariant() + " "), ct);
        Assert.Equal(day.AddDays(1), benefit.Through);
        Assert.Equal(benefit.Id, (await modules.RedeemAsync(new(issued.Code.Replace("-", "")), ct)).Id);
        await modules.LoadForRequestAsync("/relatorios/comercial", ct);
        Assert.True(user.SolarModuleEnabled(radar));
        Assert.False(user.SolarModuleEnabled(comparison));
        Assert.Null((await portal.ReadAsync(1, ct)).Active);
        Assert.Single((await modules.ReadAsync(ct)).Coupons);

        var otherUser = await SignIn(db, "admin", other.Id, outside.Id);
        var otherModules = Modules(otherUser);
        Assert.Empty((await otherModules.ReadAsync(ct)).Coupons);
        await Assert.ThrowsAsync<InvalidData>(() => otherModules.RedeemAsync(new(issued.Code), ct));
        await Assert.ThrowsAsync<SolarModuleUnavailable>(() => otherModules.LoadForRequestAsync("/cenarios/novo", ct));

        var tech = await SignIn(db, "tecnico", company.Id, branch.Id);
        await Modules(tech).LoadForRequestAsync(null, ct);
        Assert.True(tech.SolarModuleEnabled(radar));
        Assert.False(tech.Unit.Can(Permission.Reports));
        await Assert.ThrowsAsync<AccessDenied>(() => Modules(tech).RedeemAsync(new(issued.Code), ct));

        user = await SignIn(db, "admin", company.Id, matrix.Id);
        modules = Modules(user);
        portal = new SolarPlanPortal(db, user, new(db, user), new EphemeralDataProtectionProvider(), clock);
        var order = await portal.RequestAsync(new(Guid.NewGuid(), published.Code, published.Version), ct);
        Assert.False((await modules.ReadAsync(ct)).Modules.Single(module => module.Code == comparison).Enabled);
        await billing.ConfigureAsync(offer with { Version = published.Version, Modules = [radar] }, ct);
        await billing.ConfirmAsync(company.Id, order, new("cupom-teste-" + proof, 120, day, 1), "Faturamento de teste", ct);
        Assert.True((await modules.ReadAsync(ct)).Modules.Single(module => module.Code == comparison).IncludedByPlan);
        Assert.False((await modules.ReadAsync(ct)).Modules.Single(module => module.Code == radar).IncludedByPlan);

        clock.Current = clock.Current.AddDays(2);
        Assert.Null((await modules.ReadAsync(ct)).Modules.Single(module => module.Code == radar).CouponThrough);
        await Assert.ThrowsAsync<InvalidData>(() => modules.RedeemAsync(new(issued.Code), ct));
        var closingCoupon = await billing.IssueCouponAsync(campaign with { RedeemThrough = day.AddDays(3) }, "Faturamento de teste", ct);
        await modules.RedeemAsync(new(closingCoupon.Code), ct);
        var lifecycle = new SolarCompanyLifecycle(db, user, new(db, user), clock);
        var status = await lifecycle.ReadAsync(ct);
        await lifecycle.CloseAsync(status.Version, SolarCompanyLifecycle.ConfirmationText, ct);
        var closed = await SignIn(db, "admin", company.Id, matrix.Id);
        var restore = new SolarCompanyLifecycle(db, closed, new(db, closed), clock);
        var closedCompany = Assert.Single(await restore.ListSuspendedAsync(ct), row => row.Company == company.Id);
        await restore.RestoreAsync(company.Id, closedCompany.Version, ct);
        var reopened = await SignIn(db, "admin", company.Id, matrix.Id);
        var history = await Modules(reopened).ReadAsync(ct);
        Assert.Contains(history.Coupons, row => row.Status == "Encerrado com a empresa");
        Assert.All(history.Modules, module => Assert.False(module.Enabled));
        Assert.Equal(1, await db.SolarPlanCoupons.Where(row => row.Id == issued.Coupon.Id).Select(row => row.UsedCount).SingleAsync(ct));
        Assert.True(await db.Audit.AnyAsync(row => row.Action == "solar.assinatura_cupom_aplicar" && row.EntityId == benefit.Id, ct));
        await transaction.RollbackAsync(ct);

        SolarPlanModules Modules(Access context) => new(db, context, new(db, context), clock);
    }

    private sealed class SolarCouponClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Current;
    }
}
