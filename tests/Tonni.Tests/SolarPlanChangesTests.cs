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
    public async Task SolarPlanUpgradeChargesOnlyTheRemainingDaysAndPreservesTheRenewal()
    {
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, Products.Find("energia-solar")!);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var account = (await SignIn(db, "admin")).User.Id;
        var company = new Company { Name = "Empresa fictícia da troca de plano" };
        var headquarters = new Branch { CompanyId = company.Id, Name = "Matriz de teste", Headquarters = true };
        db.AddRange(company, headquarters, new Membership { CompanyId = company.Id, BranchId = headquarters.Id,
            AccountId = account, Role = Roles.Administrator, Permissions = Permission.Standard });
        await db.SaveChangesAsync(ct);

        var stamp = Guid.NewGuid().ToString("N")[..8];
        var clock = new SolarUpgradeClock(new DateTimeOffset(2026, 1, 31, 12, 0, 0, TimeSpan.Zero));
        var user = await SignIn(db, "admin", company.Id, headquarters.Id);
        var billing = new SolarPlanAdministration(db, clock);
        var portal = new SolarPlanPortal(db, user, new(db, user), new EphemeralDataProtectionProvider(), clock,
            new("EMAIL", "financeiro@example.invalid", "Financeiro fictício", "Belo Horizonte"));
        var modules = new SolarPlanModules(db, user, new(db, user), clock);

        var initial = await Offer("basico", "Plano de teste", 100, [SolarPlanModules.Radar]);
        var upper = await Offer("completo", "Plano completo de teste", 160, [SolarPlanModules.Comparison]);
        var uppermost = await Offer("avancado", "Plano avançado de teste", 220, [SolarPlanModules.Comparison, SolarPlanModules.Radar]);
        var nextOffer = await Offer("menor", "Plano de renovação de teste", 80, []);
        var initialId = await portal.RequestAsync(Request(initial), ct);
        var first = await Pay(initialId, "primeiro", 100, new(2026, 1, 31));
        Assert.Equal(new DateOnly(2026, 2, 27), first.Through);

        clock.Current = clock.Current.AddDays(14);
        var day = new DateOnly(2026, 2, 14);
        var nextRequest = Request(nextOffer);
        Assert.Null((await portal.PreviewAsync(nextRequest, ct)).Upgrade);
        var nextId = await portal.RequestAsync(nextRequest, ct);
        Assert.Equal("Programada", (await Pay(nextId, "renovacao", 80, day)).Status);

        var request = Request(upper);
        var preview = await portal.PreviewAsync(request, ct);
        Assert.Equal(new DateOnly(2026, 3, 28), preview.EstimatedStart);
        var upgrade = Assert.IsType<SolarPlanUpgrade>(preview.Upgrade);
        Assert.Equal(initialId, upgrade.FromInvoice);
        Assert.Equal(28, upgrade.CycleDays);
        Assert.Equal(14, upgrade.DaysRemaining);
        Assert.Equal(30, upgrade.Amount);
        Assert.Equal(first.Through, upgrade.Through);
        var selected = Select(request, upgrade);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.RequestAsync(selected with { UpgradeOn = day.AddDays(-1) }, ct));
        var upgradeId = await portal.RequestAsync(selected, ct);
        Assert.Equal(upgradeId, await portal.RequestAsync(selected, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.RequestAsync(request, ct));

        var pending = await portal.InvoiceAsync(upgradeId, ct);
        Assert.Equal(day, pending.Invoice.DueOn);
        Assert.Equal(30, pending.Invoice.Amount);
        Assert.Contains("financeiro@example.invalid", pending.PixPayload);
        Assert.Equal(initialId, (await portal.ReadAsync(1, ct)).Active?.Id);
        var before = await modules.ReadAsync(ct);
        Assert.True(before.Modules.Single(row => row.Code == SolarPlanModules.Radar).Enabled);
        Assert.False(before.Modules.Single(row => row.Code == SolarPlanModules.Comparison).Enabled);

        clock.Current = clock.Current.AddDays(1);
        var expired = await portal.InvoiceAsync(upgradeId, ct);
        Assert.Equal("Vencida", expired.Invoice.Status);
        Assert.Null(expired.PixPayload);
        await Assert.ThrowsAsync<InvalidData>(() => Pay(upgradeId, "atrasado", 30, day.AddDays(1)));
        await Assert.ThrowsAsync<InvalidData>(() => Pay(upgradeId, "parcial", 29, day));

        var replaced = await Pay(upgradeId, "proporcional", 30, day);
        Assert.Equal(day, replaced.StartsOn);
        Assert.Equal(first.Through, replaced.Through);
        Assert.Equal(replaced, await Pay(upgradeId, "proporcional", 30, day));
        var interim = await portal.ReadAsync(1, ct);
        Assert.Equal(upgradeId, interim.Active?.Id);
        Assert.Equal(nextId, interim.Next?.Id);
        Assert.Equal("Substituída pela troca de plano", interim.Invoices.Single(row => row.Id == initialId).Status);
        var after = await modules.ReadAsync(ct);
        Assert.False(after.Modules.Single(row => row.Code == SolarPlanModules.Radar).Enabled);
        Assert.True(after.Modules.Single(row => row.Code == SolarPlanModules.Comparison).Enabled);

        clock.Current = clock.Current.AddDays(6);
        var nextUpgrade = Request(uppermost);
        var nextQuote = Assert.IsType<SolarPlanUpgrade>((await portal.PreviewAsync(nextUpgrade, ct)).Upgrade);
        Assert.Equal(160, nextQuote.PreviousMonthly);
        Assert.Equal(new DateOnly(2026, 1, 31), nextQuote.CycleStart);
        Assert.Equal(7, nextQuote.DaysRemaining);
        Assert.Equal(15, nextQuote.Amount);
        var lastId = await portal.RequestAsync(Select(nextUpgrade, nextQuote), ct);
        Assert.True(await portal.CancelSubscriptionAsync(upgradeId, replaced.Version, ct));
        Assert.Equal(SolarPlanPortal.Cancelled, (await portal.InvoiceAsync(lastId, ct)).Invoice.Status);

        clock.Current = clock.Current.AddDays(7);
        Assert.Equal(nextId, (await portal.ReadAsync(1, ct)).Active?.Id);
        Assert.All((await modules.ReadAsync(ct)).Modules, module => Assert.False(module.Enabled));
        Assert.True(await db.Audit.AnyAsync(row => row.EntityId == upgradeId && row.Action == "solar.assinatura_troca_confirmar", ct));
        await transaction.RollbackAsync(ct);

        Task<SolarPlanOfferView> Offer(string key, string name, decimal amount, string[] entitlements) =>
            billing.ConfigureAsync(new(key + "-" + stamp, name, "Valores fictícios.", [], amount, true, 0, entitlements), ct);
        static SolarPlanRequest Request(SolarPlanOfferView offer) => new(Guid.NewGuid(), offer.Code, offer.Version);
        static SolarPlanRequest Select(SolarPlanRequest request, SolarPlanUpgrade quote) =>
            request with { UpgradeFrom = quote.FromInvoice, UpgradeVersion = quote.FromVersion, UpgradeOn = quote.PayOn };
        Task<SolarPlanInvoiceView> Pay(Guid id, string reference, decimal amount, DateOnly date) =>
            billing.ConfirmAsync(company.Id, id, new(reference + "-" + stamp, amount, date, 1), "Faturamento fictício", ct);
    }

    private sealed class SolarUpgradeClock(DateTimeOffset current) : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = current;
        public override DateTimeOffset GetUtcNow() => Current;
    }
}
