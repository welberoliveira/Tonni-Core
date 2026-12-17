using System.Data;
using System.Text.RegularExpressions;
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
    public async Task ClimateMonitoringBillingTransfersOnlyAcceptedPointsAndConcilesTheTonniRecipient()
    {
        var product = Products.Find("climatizacao")!;
        var connection = Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!;
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(), connection).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, product);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var nobody = new Access();
        var anonymousAudit = new AccessService(db, nobody);
        var keys = new EphemeralDataProtectionProvider();
        var clock = new ReconciliationTestClock(new(2026, 12, 15, 16, 0, 0, TimeSpan.Zero));
        const string pixKey = "monitoramento@example.invalid";
        var settings = new ClimateMonitoringBillingSettings(19.95m, "EMAIL", pixKey, "Tonni de Teste", "Belo Horizonte");
        var space = new ClimateCustomerSpace(db, admin, audit, product, keys);
        var visitor = new ClimateCustomerSpace(db, nobody, anonymousAudit, product, keys);
        var business = new ClimateMonitoringBilling(db, admin, audit, product, space, keys, clock, settings);
        var payer = new ClimateMonitoringBilling(db, nobody, anonymousAudit, product, visitor, keys, clock, settings);
        var worker = new ClimateMonitoringInvoices(db, keys, clock, settings);
        var site = await PrepareJointVisitAsync(db, product, admin, ct);
        var foreign = await PrepareJointVisitAsync(db, product, admin, ct);
        var assets = new ClimateAssets(db, admin, audit, product);
        var work = new WorkService(db, admin, audit, product);
        var monitoring = new ClimateMonitoring(db, admin, audit, work, product);
        var sensor = await Point(site.Assets[0], ClimateMonitoring.Controller);
        var second = await Point(site.Assets[1], ClimateMonitoring.Sitrad);
        var simulator = await Point(site.Assets[0], ClimateMonitoring.Test);
        var manual = await Point(site.Assets[0], ClimateMonitoring.Manual);
        var anotherClient = await Point(foreign.Assets[0], ClimateMonitoring.Controller);

        var designated = await Invite("Responsável pelo pagamento", null);
        var colleague = await Invite("Outro acesso completo", null);
        var restricted = await Invite("Acesso de um local", site.Place);
        var offer = new ClimateMonitoringBillingInput(Guid.NewGuid(), 0, site.Client, designated.Id, [sensor, second]);
        var choices = await business.OptionsAsync(site.Client, null, ct);
        Assert.Equal(new[] { sensor, second }.Order(), choices.Points.Select(item => item.Id).Order());
        Assert.DoesNotContain(choices.Payers, item => item.Id == restricted.Id);
        await Assert.ThrowsAsync<InvalidData>(() => business.SaveAsync(null, offer with { Payer = restricted.Id }, ct));
        foreach (var wrong in new[] { simulator, manual, anotherClient })
            await Assert.ThrowsAsync<InvalidData>(() => business.SaveAsync(null, offer with { Points = [wrong] }, ct));

        var id = await business.SaveAsync(null, offer, ct);
        Assert.Equal(id, await business.SaveAsync(null, offer, ct));
        var proposed = await business.DetailAsync(id, ct);
        Assert.Equal(39.90m, proposed.Subscription.Amount);
        Assert.Equal(id, Assert.Single((await business.ListAsync(site.Unique, 1, ct)).Rows).Id);
        var revision = offer with { Version = 1, Points = [sensor] };
        await business.SaveAsync(id, revision, ct);
        await Assert.ThrowsAsync<InvalidData>(() => business.SaveAsync(null, offer with { Operation = Guid.NewGuid(), Points = [sensor] }, ct));
        Assert.Empty((await payer.PortalAsync(site.Client, colleague.Token, ct)).Subscriptions);
        await Assert.ThrowsAsync<AccessDenied>(() => payer.PortalAsync(site.Client, restricted.Token, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => payer.RespondAsync(site.Client, colleague.Token, id, 2, "aceitar", true, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => payer.RespondAsync(site.Client, designated.Token, id, 1, "aceitar", true, ct));
        await Assert.ThrowsAsync<InvalidData>(() => payer.RespondAsync(site.Client, designated.Token, id, 2, "aceitar", false, ct));
        Assert.Equal(0, await worker.GenerateDueAsync(ct, id));

        await payer.RespondAsync(site.Client, designated.Token, id, 2, "aceitar", true, ct);
        Assert.True(await db.Audit.IgnoreQueryFilters().AnyAsync(row => row.EntityId == id && row.ActorId == designated.Id
            && row.Action == "clima.monitoramento_cobranca_aceitar", ct));
        var active = (await business.DetailAsync(id, ct)).Subscription;
        Assert.Equal(ClimateMonitoringBilling.Current, active.Status);
        Assert.Equal(new DateOnly(2027, 1, 1), active.FirstPeriod);
        Assert.Equal(19.95m, active.Amount);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => business.SaveAsync(id, revision with { Version = active.Version }, ct));
        Assert.Equal(0, await worker.GenerateDueAsync(ct, id));
        clock.Current = new(2027, 1, 1, 15, 0, 0, TimeSpan.Zero);
        Assert.Equal(1, await worker.GenerateDueAsync(ct, id));
        Assert.Equal(0, await worker.GenerateDueAsync(ct, id));

        var firstInvoice = Assert.Single((await business.DetailAsync(id, ct)).Invoices);
        var invoice = await db.ClimateMonitoringInvoices.AsNoTracking().SingleAsync(row => row.Id == firstInvoice.Id, ct);
        Assert.Equal(19.95m, firstInvoice.Amount);
        Assert.Equal(new DateOnly(2027, 1, 31), firstInvoice.DueOn);
        Assert.DoesNotContain(pixKey, invoice.ProtectedKey);
        var payment = await payer.PaymentAsync(site.Client, designated.Token, invoice.Id, ct);
        Assert.Contains(pixKey, payment.Pix);
        Assert.Contains(invoice.TransactionId, payment.Pix);
        await Assert.ThrowsAsync<MissingRecord>(() => payer.PaymentAsync(site.Client, colleague.Token, invoice.Id, ct));

        clock.Current = clock.Current.AddHours(1);
        var statement = new TestPixStatement();
        statement.Add(invoice.TransactionId, new SolarPixReceipt(invoice.TransactionId, "E" + new string('2', 31), pixKey, 19.95m, clock.Current.AddMinutes(-5), false));
        Assert.Equal(1, await worker.ReconcileAsync(statement, ct, id));
        Assert.Equal(0, await worker.ReconcileAsync(statement, ct, id));
        payment = await payer.PaymentAsync(site.Client, designated.Token, invoice.Id, ct);
        Assert.Equal(ClimateMonitoringInvoices.Paid, payment.Invoice.Status);
        Assert.Null(payment.Pix);
        clock.Current = new(2027, 2, 1, 15, 0, 0, TimeSpan.Zero);
        Assert.Equal(1, await worker.GenerateDueAsync(ct, id));
        var later = await db.ClimateMonitoringInvoices.AsNoTracking().SingleAsync(row => row.SubscriptionId == id && row.Id != invoice.Id, ct);
        clock.Current = clock.Current.AddHours(1);
        statement.Add(later.TransactionId, new SolarPixReceipt(later.TransactionId, "E" + new string('3', 31), pixKey, 19m, clock.Current.AddMinutes(-5), false));
        Assert.Equal(0, await worker.ReconcileAsync(statement, ct, id));
        var review = await payer.PaymentAsync(site.Client, designated.Token, later.Id, ct);
        Assert.Equal(ClimateMonitoringInvoices.Review, review.Invoice.Status);
        Assert.Null(review.Pix);

        var member = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id
            && row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId, ct);
        var permissions = member.Permissions;
        member.Permissions = [.. permissions, ClimatePermissions.FinanceReadOnly];
        await db.SaveChangesAsync(ct);
        await audit.ResolveLocalAsync(admin.User.Id, true, admin.CompanyId, admin.BranchId, ct);
        Assert.False(business.MayManage);
        Assert.Equal(id, Assert.Single((await business.ListAsync(site.Unique, 1, ct)).Rows).Id);
        Assert.Equal(2, (await business.DetailAsync(id, ct)).Invoices.Count);
        await Assert.ThrowsAsync<AccessDenied>(() => business.OptionsAsync(site.Client, id, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => business.SaveAsync(null, offer with { Operation = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => business.SaveAsync(id, revision with { Version = active.Version }, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => business.CloseAsync(id, active.Version, ct));
        Assert.Equal(ClimateMonitoringBilling.Current, (await business.DetailAsync(id, ct)).Subscription.Status);
        member.Permissions = permissions;
        await db.SaveChangesAsync(ct);
        await audit.ResolveLocalAsync(admin.User.Id, true, admin.CompanyId, admin.BranchId, ct);
        await business.CloseAsync(id, active.Version, ct);
        clock.Current = new(2027, 3, 1, 15, 0, 0, TimeSpan.Zero);
        Assert.Equal(0, await worker.GenerateDueAsync(ct, id));
        Assert.Equal(2, Assert.Single((await payer.PortalAsync(site.Client, designated.Token, ct)).Subscriptions).Invoices.Count);
        Assert.True((await monitoring.ReadSensorAsync(sensor, ct)).Sensor.Active);
        Assert.Contains((await business.OptionsAsync(site.Client, null, ct)).Points, item => item.Id == sensor);
        var otherUnit = admin.Units.First(item => item.Active && item.BranchId != admin.BranchId);
        var otherAdmin = await SignIn(db, "admin", otherUnit.CompanyId, otherUnit.BranchId);
        var otherAudit = new AccessService(db, otherAdmin);
        var outside = new ClimateMonitoringBilling(db, otherAdmin, otherAudit, product,
            new(db, otherAdmin, otherAudit, product, keys), keys, clock, settings);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.DetailAsync(id, ct));
        var designatedUser = await db.ClimateCustomerAccesses.AsNoTracking().SingleAsync(row => row.Id == designated.Id, ct);
        db.ClientContacts.Add(new ClientContact
        {
            ClientUnitId = site.Client, CompanyId = admin.CompanyId, BranchId = admin.BranchId, Name = "Pagador de teste",
            Email = designatedUser.Email, Phone = "31999001234", PreferredChannel = ClientDirectory.WhatsApp
        });
        await db.SaveChangesAsync(ct);
        var tiered = settings with { Plans = [new("basico", "Básico", 1, 22m), new("equipe", "Equipe", 5, 40m), new("amplo", "Amplo", 10, 75m)] };
        var notices = new ClimateMonitoringOfferNotices(db, product, new(true, _ => new(new Uri("http://127.0.0.1"), "teste")), clock);
        var planned = new ClimateMonitoringBilling(db, admin, audit, product, space, keys, clock, tiered, notices);
        var selection = offer with { Operation = Guid.NewGuid(), PlanCode = "equipe", PlanAmount = 40m };
        await Assert.ThrowsAsync<InvalidData>(() => planned.SaveAsync(null, selection with { PlanCode = "basico" }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => planned.SaveAsync(null, selection with { PlanAmount = 39m }, ct));
        var tierId = await planned.SaveAsync(null, selection, ct);
        Assert.Equal(tierId, await planned.SaveAsync(null, selection, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => planned.SaveAsync(null, selection with { PlanCode = "amplo", PlanAmount = 75m }, ct));
        var tierOffer = await planned.DetailAsync(tierId, ct);
        Assert.Equal(("equipe", "Equipe", 5, 40m), (tierOffer.Subscription.Plan!.Code, tierOffer.Subscription.Plan.Name,
            tierOffer.Subscription.Plan.PointLimit, tierOffer.Subscription.Amount));
        Assert.Equal(("Na fila", "Na fila"), (tierOffer.EmailNotice, tierOffer.WhatsAppNotice));
        var stored = await db.ClimateMonitoringSubscriptions.AsNoTracking().SingleAsync(row => row.Id == tierId, ct);
        var previousEmail = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == stored.OfferEmailJobId, ct);
        var previousWhatsApp = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == stored.OfferWhatsAppJobId, ct);
        var available = await planned.OptionsAsync(site.Client, tierId, ct);
        Assert.Equal(new[] { "basico", "equipe", "amplo" }, available.Plans.Select(plan => plan.Code));
        var repriced = tiered with { Plans = [new("equipe", "Equipe revisada", 3, 55m)] };
        var restarted = new ClimateMonitoringBilling(db, admin, audit, product, space, keys, clock, repriced, notices);
        var preserved = Assert.Single((await restarted.OptionsAsync(site.Client, tierId, ct)).Plans);
        Assert.Equal("Equipe", preserved.Name);
        Assert.Equal(40m, preserved.MonthlyAmount);
        await restarted.SaveAsync(tierId, selection with { Version = tierOffer.Subscription.Version }, ct);
        var delivered = new List<ClimateMonitoringOfferMessage>();
        Task Capture(ClimateMonitoringOfferMessage message, CancellationToken _) { delivered.Add(message); return Task.CompletedTask; }
        Assert.Null(await notices.DeliverAsync(previousEmail, "https://tonni.example.invalid", false, Capture, ct));
        Assert.Null(await notices.DeliverAsync(previousWhatsApp, "https://tonni.example.invalid", false, Capture, ct));
        var revisedTier = await planned.DetailAsync(tierId, ct);
        var revisionState = await db.ClimateMonitoringSubscriptions.AsNoTracking().SingleAsync(row => row.Id == tierId, ct);
        var email = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == revisionState.OfferEmailJobId, ct);
        var whatsapp = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == revisionState.OfferWhatsAppJobId, ct);
        Assert.Equal(tierId, await notices.DeliverAsync(email, "https://tonni.example.invalid", false, Capture, ct));
        Assert.Equal(tierId, await notices.DeliverAsync(whatsapp, "https://tonni.example.invalid", false, Capture, ct));
        Assert.Equal(designatedUser.Email, Assert.Single(delivered, message => !message.WhatsApp).Address);
        Assert.EndsWith("31999001234", Assert.Single(delivered, message => message.WhatsApp).Address);
        Assert.All(delivered, message => Assert.Contains("/climatizacao/espaco-cliente/" + site.Client + "/cobrancas-monitoramento", message.Body));
        await payer.RespondAsync(site.Client, designated.Token, tierId, revisedTier.Subscription.Version, "aceitar", true, ct);
        Assert.Null(await notices.DeliverAsync(email, "https://tonni.example.invalid", false, Capture, ct));
        clock.Current = new(2027, 4, 2, 15, 0, 0, TimeSpan.Zero);
        Assert.Equal(1, await worker.GenerateDueAsync(ct, tierId));
        Assert.Equal(40m, Assert.Single((await planned.DetailAsync(tierId, ct)).Invoices).Amount);
        await tx.RollbackAsync(ct);

        async Task<Guid> Point(Guid equipment, string mode)
        {
            var row = await assets.GetAsync("equipamentos", equipment, ct);
            var tag = Guid.NewGuid().ToString("N")[..8];
            return await monitoring.SaveSensorAsync(null, new()
            {
                Name = "Ponto fictício " + tag, Room = row.Form.ParentId!.Value, Equipment = equipment,
                Connection = mode, Hardware = "QA " + tag, Minimum = 0, Maximum = 35
            }, ct);
        }

        async Task<(Guid Id, string Token)> Invite(string name, Guid? place)
        {
            const string origin = "https://tonni.example.invalid";
            var email = $"{Guid.NewGuid():N}@example.invalid";
            var member = await space.SaveAsync(site.Client, null, new(Guid.NewGuid(), name, email, place, false), origin, ct);
            var before = db.IdentityMails.Local.Select(row => row.Id).ToHashSet();
            await visitor.RequestLoginAsync(site.Client, email, origin, ct);
            var mail = Assert.Single(db.IdentityMails.Local, item => !before.Contains(item.Id));
            var text = IdentityOutbox.Read(keys, mail.Payload).Message;
            var code = Regex.Match(text, "#acesso=([0-9a-f]{64})").Groups[1].Value;
            var session = Assert.IsType<ClimateCustomerLogin>(await visitor.SignInAsync(site.Client, code, null, ct));
            return (member, session.Secret);
        }
    }
}
