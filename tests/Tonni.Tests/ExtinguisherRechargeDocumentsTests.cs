using System.Data;
using System.Globalization;
using System.Text;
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
    public async Task ExtinguisherRechargeDocumentsKeepCustomerChannelsVersionedAndUseActualFiscalCharge()
    {
        var product = Products.Find("extintores")!;
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, product);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var keys = new EphemeralDataProtectionProvider();
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var unit = admin.Unit;
        var sibling = admin.Units.First(item => item.CompanyId == unit.CompanyId && item.BranchId != unit.BranchId && item.Administrator);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var schedule = new ExtinguisherSchedule(db, admin, audit, work, product);
        var plans = new ExtinguisherRechargePlans(db, admin, audit, schedule, work);
        var service = Documents(admin);
        var contacts = new ClientDirectory(db, admin, audit);
        var company = new CompanyService(db, admin, audit);
        var day = ExtinguisherBoard.Today;
        var serial = "QA-RD-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var name = "Cliente fictício " + serial;
        var mainEmail = $"{serial.ToLowerInvariant()}@example.invalid";
        var client = await company.AddClientAsync(new(name, null, "Rua fictícia, 8", "", mainEmail), ct);
        var other = await company.AddClientAsync(new("Outro cliente fictício " + serial, null, "Outra rua", "", ""), ct);
        var target = new ContactInput(client, "Contato fictício", null, "recarga@example.invalid", "(31) 99999-2001", ClientDirectory.WhatsApp);
        var phone = await contacts.SaveContactAsync(null, target, ct);
        var wrongPhone = await contacts.SaveContactAsync(null, target with { ClientId = other }, ct);
        var asset = await new ExtinguisherAssets(db, admin, audit, new(db, admin, audit, product), product)
            .SaveAsync(null, new(serial, client, "Hall", "Pó ABC", "6 kg", "Fabricante fictício", day.AddDays(2), null, null, 0), ct);
        var order = await work.CreateAsync(new("Inspeção fictícia da recarga", client, technician.User.Id, day), ct);
        await Advance("recebimentos", new() { ["ponto"] = "Hall", ["data"] = Iso(day), ["origem"] = "Balcão", ["responsavel_entrada"] = "Recepção", ["equipamentos"] = serial });
        await Advance("lotes", []);
        await Advance("inspecoes", new()
        {
            [$"inspecao_{asset:N}_lacre"] = "Sim", [$"inspecao_{asset:N}_visual"] = "Adequada",
            [$"inspecao_{asset:N}_manometro"] = "Não se aplica", [$"inspecao_{asset:N}_resultado"] = "Aprovado",
            [$"inspecao_{asset:N}_revisao"] = Iso(day.AddDays(20))
        });
        var inspection = await db.ExtinguisherInspections.Where(row => row.OrderId == order).Select(row => row.EventId).SingleAsync(ct);
        var input = new RechargePlanInput(Guid.NewGuid(), order, asset, inspection, technician.User.Id, 1, day.AddDays(20), 225.70m, "Observação sigilosa");
        var plan = await plans.SaveAsync(null, input, ct);
        var review = await service.ReadAsync(plan, ct);
        Assert.Equal((serial, "Mensal", input.NextDay), (review.Serial, review.Period, review.NextDay));
        Assert.Equal(2, review.Email.Count);
        var recipient = Assert.Single(review.WhatsApp);
        var plain = await service.PdfAsync(plan, false, ct);
        var printable = Encoding.Latin1.GetString(plain.Content);
        Assert.StartsWith("%PDF-", printable);
        Assert.Contains(serial, printable);
        Assert.DoesNotContain("225,70", printable);
        Assert.DoesNotContain("sigilosa", printable);
        Assert.DoesNotContain("example.invalid", printable);
        Assert.Contains("225,70", Encoding.Latin1.GetString((await service.PdfAsync(plan, true, ct)).Content));

        var channelRequest = Request(review, phone, recipient.Version);
        var whatsapp = new Uri((await service.WhatsAppAsync(plan, channelRequest, ct)).Url);
        Assert.Equal("wa.me", whatsapp.Host);
        Assert.Equal("/5531999992001", whatsapp.AbsolutePath);
        Assert.Contains(serial, Uri.UnescapeDataString(whatsapp.Query));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.WhatsAppAsync(plan, channelRequest with { Recipient = wrongPhone }, ct));
        var contact = review.Email.Single(row => row.Id == Guid.Empty);
        var sendRequest = Request(review, contact.Id, contact.Version);
        var email = await service.QueueEmailAsync(plan, sendRequest, ct);
        Assert.Equal(email, await service.QueueEmailAsync(plan, sendRequest, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.QueueEmailAsync(plan, sendRequest with { Operation = Guid.NewGuid() }, ct));
        Assert.Equal("Na fila", Assert.Single((await service.ReadAsync(plan, ct)).Deliveries).Status);

        var appointment = await plans.GenerateAsync(plan, Guid.NewGuid(), review.PlanVersion, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.WhatsAppAsync(plan, channelRequest, ct));
        var oldJob = await JobAsync(email);
        Assert.Null(await service.DeliverAsync(oldJob, (_, _) => throw new InvalidOperationException("Plano desatualizado."), ct));
        oldJob.Done = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        var current = await service.ReadAsync(plan, ct);
        Assert.Equal("Desatualizado", Assert.Single(current.Deliveries).Status);
        var live = await service.QueueEmailAsync(plan, Request(current, contact.Id, contact.Version), ct);
        var mailJob = await JobAsync(live);
        var delivered = new List<WorkshopDocumentEmail>();
        Assert.Equal(live, await service.DeliverAsync(mailJob, (mail, _) => { delivered.Add(mail); return Task.CompletedTask; }, ct));
        Assert.Equal(live, await service.DeliverAsync(mailJob, (_, _) => throw new InvalidOperationException("Duplicado."), ct));
        Assert.Equal(mainEmail, Assert.Single(delivered).Recipient);
        Assert.Equal((await service.PdfAsync(plan, false, ct)).Content, delivered[0].Content);

        Assert.Empty(await plans.HistoryAsync(plan, 2, 1, ct));
        var booked = await schedule.OpenOrderAsync(appointment, 1, ct);
        var fiscal = new FiscalDocuments(db, admin, audit, product);
        Assert.Empty(await ChargesAsync());
        var bill = EventFor("cobranca");
        db.WorkEvents.AddRange(EventFor("recargas"), bill);
        var charge = new WorkshopReceivable { CompanyId = unit.CompanyId, BranchId = unit.BranchId, ClientUnitId = client, OrderId = booked,
            BillingEventId = bill.Id, ClientName = name, Description = "Cobrança fictícia", IssuedOn = day, DueOn = day, Amount = 210 };
        db.WorkshopReceivables.Add(charge);
        await db.SaveChangesAsync(ct);
        Assert.Equal(charge.Id, (await ChargesAsync())[booked]);
        charge.CancelledAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        Assert.Empty(await ChargesAsync());

        var wrongBranch = Documents(await SignIn(db, "admin", unit.CompanyId, sibling.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => wrongBranch.PdfAsync(plan, false, ct));
        var limited = Documents(await SignIn(db, "tecnico", unit.CompanyId, unit.BranchId));
        await Assert.ThrowsAsync<AccessDenied>(() => limited.ReadAsync(plan, ct));

        admin = await SignIn(db, "admin", unit.CompanyId, unit.BranchId);
        var link = await db.Memberships.SingleAsync(row => row.BranchId == unit.BranchId && row.AccountId == admin.User.Id, ct);
        link.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        var noFinance = Documents(await SignIn(db, "admin", unit.CompanyId, unit.BranchId));
        Assert.Empty((await noFinance.ReadAsync(plan, ct)).Email);
        Assert.NotEmpty((await noFinance.PdfAsync(plan, false, ct)).Content);
        await Assert.ThrowsAsync<AccessDenied>(() => noFinance.PdfAsync(plan, true, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => noFinance.QueueEmailAsync(plan, sendRequest, ct));
        await transaction.RollbackAsync(ct);

        ExtinguisherRechargeDocuments Documents(Access actor) => new(db, actor, new(db, actor), product, keys);
        static RechargeContactInput Request(RechargeDocumentReview review, Guid recipient, int version) => new(Guid.NewGuid(), recipient,
            version, review.PlanVersion, review.ClientVersion, review.UnitVersion, review.AssetVersion);
        async Task<QueuedJob> JobAsync(Guid id)
        {
            var job = await db.ExtinguisherRechargeDeliveries.Where(row => row.Id == id).Select(row => row.JobId).SingleAsync(ct);
            return await db.Jobs.SingleAsync(row => row.Id == job, ct);
        }
        WorkEvent EventFor(string stage) => new() { CompanyId = unit.CompanyId, BranchId = unit.BranchId, OrderId = booked,
            ActorId = admin.User.Id, Stage = stage, OperationId = Guid.NewGuid(), Created = DateTimeOffset.UtcNow };
        async Task<IReadOnlyDictionary<Guid, Guid>> ChargesAsync() => await fiscal.WorkshopChargesForCompletedOrdersAsync(
            (await plans.HistoryAsync(plan, 1, 25, ct)).Where(row => row.Status == "Concluído").Select(row => row.OrderId).OfType<Guid>(), ct);
        static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        async Task Advance(string stage, Dictionary<string, string?> values)
        {
            var current = await work.GetAsync(order, false, ct);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), current.Order.Version, stage, values), false, ct);
        }
    }
}
