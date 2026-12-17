using System.Data;
using System.Globalization;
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
    [Fact]
    public async Task ClimateCustomerSpaceEnforcesOneTimeEntryRevocationAndClientScope()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var admin = await SignIn(db, "admin");
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var other = await PrepareJointVisitAsync(db, product, admin, ct);
        var keys = new EphemeralDataProtectionProvider();
        var space = new ClimateCustomerSpace(db, admin, new(db, admin), product, keys);
        var guest = new ClimateCustomerSpace(db, new(), new(db, new Access()), product, keys);
        var email = "espaco-" + fixture.Unique + "@example.invalid";
        const string origin = "https://tonni.example.invalid";
        var invite = new ClimateCustomerInvitation(Guid.NewGuid(), "Pessoa convidada", email, fixture.Place, true);
        var before = db.IdentityMails.Local.Select(row => row.Id).ToList();
        var member = await space.SaveAsync(fixture.Client, null, invite, origin, ct);
        Assert.Equal(member, await space.SaveAsync(fixture.Client, null, invite, origin, ct));
        var welcome = ReadMail();
        Assert.Contains("/espaco-cliente/" + fixture.Client.ToString("D") + "/entrar", welcome.Message);
        Assert.DoesNotContain("#acesso=", welcome.Message);
        var pending = await space.MemberAsync(fixture.Client, member, ct);
        Assert.Equal("Convidado", pending.Status);
        Assert.Null(pending.LastLogin);
        await Assert.ThrowsAsync<InvalidData>(() => space.SaveAsync(fixture.Client, null, invite with { Operation = Guid.NewGuid() }, origin, ct));
        await Assert.ThrowsAsync<InvalidData>(() => space.SaveAsync(fixture.Client, null,
            invite with { Operation = Guid.NewGuid(), Email = "outra@example.invalid", Place = other.Place }, origin, ct));

        await guest.RequestLoginAsync(other.Client, email, origin, ct);
        Assert.DoesNotContain(db.IdentityMails.Local, row => !before.Contains(row.Id));
        await guest.RequestLoginAsync(fixture.Client, email.ToUpperInvariant(), origin, ct);
        await guest.RequestLoginAsync(fixture.Client, email, origin, ct);
        var login = ReadMail();
        var code = Token(login);
        Assert.Null(await guest.SignInAsync(other.Client, code, null, ct));
        Assert.NotEqual(code, (await db.ClimateCustomerAccesses.SingleAsync(row => row.Id == member, ct)).LoginHash);
        var session = Assert.IsType<ClimateCustomerLogin>(await guest.SignInAsync(fixture.Client, code, null, ct));
        Assert.Null(await guest.SignInAsync(fixture.Client, code, null, ct));
        var active = await space.MemberAsync(fixture.Client, member, ct);
        Assert.Equal("Ativo", active.Status);
        Assert.NotNull(active.LastLogin);
        Assert.Equal(active, Assert.Single((await space.MembersAsync(fixture.Client, 1, ct)).Rows));
        Assert.Equal(1, (await guest.ReadAsync(fixture.Client, session.Secret, null, null, null, 1, ct)).Places);
        var locations = await guest.ReadAsync(fixture.Client, session.Secret, ClimateCustomerSpace.Locations, null, null, 1, ct);
        Assert.Equal(fixture.Place, Assert.Single(locations.Locations).Id);
        Assert.Equal(2, locations.Assets!.Rows.Count);
        await Assert.ThrowsAsync<MissingRecord>(() => guest.ReadAsync(fixture.Client, session.Secret, ClimateCustomerSpace.Locations,
            fixture.Elsewhere, null, 1, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => guest.ReadAsync(other.Client, session.Secret, null, null, null, 1, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => guest.MembersAsync(fixture.Client, 1, ct));
        Assert.Contains(await db.Audit.AsNoTracking().Where(item => item.EntityId == member).ToListAsync(ct),
            item => item.Action == "clima.espaco_entrar" && item.ActorId == Guid.Empty);

        await space.SaveAsync(fixture.Client, member, invite with { Version = active.Version, Place = null, Send = false }, origin, ct);
        await Assert.ThrowsAsync<AccessDenied>(() => guest.ReadAsync(fixture.Client, session.Secret, null, null, null, 1, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => space.SetAsync(fixture.Client, member, active.Version, false, false, origin, ct));
        var edited = await space.MemberAsync(fixture.Client, member, ct);
        await space.SetAsync(fixture.Client, member, edited.Version, false, false, origin, ct);
        Assert.Equal("Revogado", (await space.MemberAsync(fixture.Client, member, ct)).Status);
        await guest.RequestLoginAsync(fixture.Client, email, origin, ct);
        Assert.DoesNotContain(db.IdentityMails.Local, row => !before.Contains(row.Id));

        await space.SetAsync(fixture.Client, member, edited.Version + 1, true, false, origin, ct);
        var reopened = await db.ClimateCustomerAccesses.SingleAsync(row => row.Id == member, ct);
        Assert.Equal("Convidado", (await space.MemberAsync(fixture.Client, member, ct)).Status);
        reopened.LoginRequested = DateTimeOffset.UtcNow.AddMinutes(-3);
        await db.SaveChangesAsync(ct);
        await guest.RequestLoginAsync(fixture.Client, email, origin, ct);
        var next = Assert.IsType<ClimateCustomerLogin>(await guest.SignInAsync(fixture.Client, Token(ReadMail()), null, ct));
        Assert.Equal(2, (await guest.ReadAsync(fixture.Client, next.Secret, null, null, null, 1, ct)).Places);
        await guest.SignOutAsync(fixture.Client, next.Secret, ct);
        await Assert.ThrowsAsync<AccessDenied>(() => guest.ReadAsync(fixture.Client, next.Secret, null, null, null, 1, ct));

        var otherUnit = admin.Units.First(item => item.Administrator && item.BranchId != admin.BranchId);
        var outsider = await SignIn(db, "admin", otherUnit.CompanyId, otherUnit.BranchId);
        var elsewhere = new ClimateCustomerSpace(db, outsider, new(db, outsider), product, keys);
        await Assert.ThrowsAsync<MissingRecord>(() => elsewhere.MembersAsync(fixture.Client, 1, ct));
        await transaction.RollbackAsync(ct);

        IdentityMessage ReadMail()
        {
            var row = Assert.Single(db.IdentityMails.Local, item => !before.Contains(item.Id));
            before.Add(row.Id);
            var message = IdentityOutbox.Read(keys, row.Payload);
            Assert.Equal(email, message.Email);
            return message;
        }
        static string Token(IdentityMessage message)
        {
            var token = Regex.Match(message.Message, "#acesso=([0-9a-f]{64})").Groups[1].Value;
            Assert.Equal(64, token.Length);
            return token;
        }
    }

    [Fact]
    public async Task ClimateCustomerSpendingUsesValidReceiptsAndAllocatesClosingWithinTheAuthorizedEquipment()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var admin = await SignIn(db, "admin");
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var other = await PrepareJointVisitAsync(db, product, admin, ct);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var billing = new ClimateBilling(db, admin, audit, product);
        var verifier = new FileVerification(null, 0, requireScanner: false);
        var identity = new ClimateCompanyIdentity(db, admin, audit, new(db, admin, audit), new(db, admin, audit, product, verifier));
        var keys = new EphemeralDataProtectionProvider();
        var space = new ClimateCustomerSpace(db, admin, audit, product, keys);
        var guest = new ClimateCustomerSpace(db, new(), new(db, new Access()), product, keys);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var cutoff = today.AddMonths(-12);
        var first = fixture.Assets[0];
        var unpaid = fixture.Assets[1];
        var elsewhere = fixture.Assets[2];
        var policy = (await identity.ReadAsync(ct)).Service;
        await identity.SaveServiceAsync(policy with { RequireAttendancePhoto = false, RequireCustomerSignature = false,
            ShowCustomerMaintenanceSpending = false }, ct);
        var disabled = (await identity.ReadAsync(ct)).Service;

        var oldOrder = await Finish(first, 100, false, cutoff, fixture.Client);
        var oldBill = Assert.IsType<Guid>(await billing.ByOrderAsync(oldOrder, ct));
        await Pay(oldBill, 100, cutoff);
        var currentOrder = await Finish(first, 100, false, today, fixture.Client);
        var currentBill = Assert.IsType<Guid>(await billing.ByOrderAsync(currentOrder, ct));
        await Pay(currentBill, 50, today);
        var reversed = await Pay(currentBill, 25, today);
        var current = await billing.GetAsync(currentBill, ct);
        await billing.ReverseAsync(currentBill, reversed, Guid.NewGuid(), current.Bill.Version, "Estorno fictício", ct);
        _ = await Finish(unpaid, 40, false, today, fixture.Client);
        var foreignOrder = await Finish(other.Assets[0], 900, false, today, other.Client);
        await Pay(Assert.IsType<Guid>(await billing.ByOrderAsync(foreignOrder, ct)), 900, today);

        var firstClosing = await Finish(first, 100, true, today, fixture.Client);
        var secondClosing = await Finish(unpaid, 50, true, today, fixture.Client);
        var thirdClosing = await Finish(elsewhere, 25, true, today, fixture.Client);
        var installation = await Finish(first, 25, true, today, fixture.Client);
        db.ClimateOrderOpenings.Add(new ClimateOrderOpening { OrderId = installation, CompanyId = admin.CompanyId, BranchId = admin.BranchId,
            OperationId = Guid.NewGuid(), OpenedBy = admin.User.Id, PlaceId = fixture.Place, Place = "Local fictício",
            Category = "Instalação", Priority = "Normal", Problem = "Instalação fictícia" });
        await db.SaveChangesAsync(ct);
        var closed = await billing.CloseOrdersAsync(new(Guid.NewGuid(), fixture.Client, null, null,
            [firstClosing, secondClosing, thirdClosing, installation], 180, today, "Fechamento com ajuste"), ct);
        await Pay(closed, 150, today);

        const string origin = "https://tonni.example.invalid";
        var email = $"gastos-{fixture.Unique}@example.invalid";
        var member = await space.SaveAsync(fixture.Client, null, new(Guid.NewGuid(), "Cliente convidado", email, fixture.Place, false), origin, ct);
        var priorMails = db.IdentityMails.Local.Select(row => row.Id).ToArray();
        await guest.RequestLoginAsync(fixture.Client, email, origin, ct);
        var mail = IdentityOutbox.Read(keys, Assert.Single(db.IdentityMails.Local, row => !priorMails.Contains(row.Id)).Payload);
        var code = Regex.Match(mail.Message, "#acesso=([0-9a-f]{64})").Groups[1].Value;
        var session = Assert.IsType<ClimateCustomerLogin>(await guest.SignInAsync(fixture.Client, code, null, ct));
        Assert.Null((await Read(first)).Spending);
        await identity.SaveServiceAsync(disabled with { ShowCustomerMaintenanceSpending = true }, ct);
        var enabled = (await identity.ReadAsync(ct)).Service;
        var asset = await Read(first);
        Assert.Equal(first, asset.Asset.Id);
        Assert.Equal((125m, 225m, cutoff.AddDays(1), today), (asset.Spending!.LastTwelveMonths, asset.Spending.Total,
            asset.Spending.Since, asset.Spending.Through));
        Assert.Equal(37.50m, (await Read(unpaid)).Spending!.Total);
        await Assert.ThrowsAsync<MissingRecord>(() => Read(elsewhere));
        await Assert.ThrowsAsync<MissingRecord>(() => Read(other.Assets[0]));
        var preview = await space.PreviewAsync(fixture.Client, ClimateCustomerSpace.Locations, fixture.Elsewhere, null, 1, ct, elsewhere);
        Assert.Equal(18.75m, preview.SelectedEquipment!.Spending!.Total);
        Assert.Contains(await db.Audit.Where(row => row.EntityId == member).ToListAsync(ct),
            row => row.Action == "clima.espaco_gastos_consultar" && row.Detail == null);

        var membership = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id && row.BranchId == admin.BranchId &&
            row.CompanyId == admin.CompanyId, ct);
        var permissions = membership.Permissions;
        membership.Permissions = permissions.Where(permission => permission != Permission.Finance).ToArray();
        await db.SaveChangesAsync(ct);
        var restricted = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var restrictedAudit = new AccessService(db, restricted);
        var restrictedIdentity = new ClimateCompanyIdentity(db, restricted, restrictedAudit, new(db, restricted, restrictedAudit),
            new(db, restricted, restrictedAudit, product, verifier));
        await Assert.ThrowsAsync<AccessDenied>(() => restrictedIdentity.SaveServiceAsync(enabled with { ShowCustomerMaintenanceSpending = false }, ct));
        var restrictedPreview = new ClimateCustomerSpace(db, restricted, restrictedAudit, product, keys);
        Assert.Null((await restrictedPreview.PreviewAsync(fixture.Client, null, null, null, 1, ct, first)).SelectedEquipment!.Spending);
        membership.Permissions = permissions;
        await db.SaveChangesAsync(ct);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await identity.SaveServiceAsync(enabled with { ShowCustomerMaintenanceSpending = false }, ct);
        Assert.Null((await Read(first)).Spending);
        await tx.RollbackAsync(ct);

        async Task<ClimateCustomerEquipment> Read(Guid equipment) =>
            (await guest.ReadAsync(fixture.Client, session.Secret, null, null, null, 1, ct, equipment)).SelectedEquipment!;

        async Task<Guid> Finish(Guid assetId, decimal amount, bool deferred, DateOnly due, Guid client)
        {
            var id = await PrepareClimateClosingOrderAsync(work, client, admin.User.Id, $"OS fictícia {Guid.NewGuid():N}", today, ct, assetId);
            var detail = await work.GetAsync(id, false, ct);
            var fields = new Dictionary<string, string?> { ["valor"] = amount.ToString("0.00", CultureInfo.InvariantCulture) };
            if (deferred) fields[ClimateBillingMode.Field] = ClimateBillingMode.Deferred;
            else fields["vencimento"] = due.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            Assert.True((await work.AdvanceAsync(id, new(Guid.NewGuid(), detail.Order.Version, "recebimentos", fields), false, ct)).Completed);
            return id;
        }

        async Task<Guid> Pay(Guid bill, decimal amount, DateOnly paid)
        {
            var view = await billing.GetAsync(bill, ct);
            return await billing.PayAsync(bill, new(Guid.NewGuid(), view.Bill.Version, paid, amount, "Pix", null), ct);
        }
    }

    [Fact]
    public async Task ClimateCustomerSpaceCountsOnlyAuthorizedLiveAlertsAndAssets()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var admin = await SignIn(db, "admin");
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var other = await PrepareJointVisitAsync(db, product, admin, ct);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var directory = new ClimateAssets(db, admin, audit, product);
        var monitoring = new ClimateMonitoring(db, admin, audit, work, product);
        var keys = new EphemeralDataProtectionProvider();
        var space = new ClimateCustomerSpace(db, admin, audit, product, keys);
        await PrepareAlarm(fixture.Assets[0], "Alerta real", false);
        await PrepareAlarm(fixture.Assets[1], "Alerta simulado", true);
        await PrepareAlarm(fixture.Assets[2], "Outro local", false);
        await PrepareAlarm(other.Assets[0], "Outro cliente", false);
        var before = db.IdentityMails.Local.Select(row => row.Id).ToList();
        var email = "alertas-" + fixture.Unique + "@example.invalid";
        const string origin = "https://tonni.example.invalid";
        await space.SaveAsync(fixture.Client, null, new(Guid.NewGuid(), "Pessoa convidada", email, fixture.Place, false), origin, ct);
        await space.RequestLoginAsync(fixture.Client, email, origin, ct);
        var outbox = Assert.Single(db.IdentityMails.Local, row => !before.Contains(row.Id));
        var message = IdentityOutbox.Read(keys, outbox.Payload);
        var code = Regex.Match(message.Message, "#acesso=([0-9a-f]{64})").Groups[1].Value;
        var login = Assert.IsType<ClimateCustomerLogin>(await space.SignInAsync(fixture.Client, code, null, ct));
        var view = await space.ReadAsync(fixture.Client, login.Secret, ClimateCustomerSpace.Alerts, fixture.Place, ClimateCustomerSpace.OpenAlerts, 1, ct);
        Assert.Equal(1, view.OpenAlerts);
        Assert.Equal(2, view.Equipment);
        Assert.Equal("Alerta real", Assert.Single(view.Alerts!.Rows).Title);
        var preview = await space.PreviewAsync(fixture.Client, ClimateCustomerSpace.Alerts, null, null, 1, ct);
        Assert.Equal(new[] { "Alerta real", "Outro local" }, preview.Alerts!.Rows.Select(row => row.Title).Order().ToArray());
        Assert.Empty((await space.ReadAsync(fixture.Client, login.Secret, ClimateCustomerSpace.Alerts, null, ClimateCustomerSpace.ClosedAlerts, 1, ct)).Alerts!.Rows);

        var profile = await directory.GetAsync("equipamentos", fixture.Assets[0], ct);
        await directory.SetActiveAsync("equipamentos", fixture.Assets[0], false, profile.Form.Version, ct);
        var updated = await space.ReadAsync(fixture.Client, login.Secret, ClimateCustomerSpace.Locations, null, null, 1, ct);
        Assert.Equal(1, updated.Equipment);
        Assert.DoesNotContain(updated.Assets!.Rows, row => row.Code == profile.Form.Code);
        await transaction.RollbackAsync(ct);

        async Task PrepareAlarm(Guid equipment, string label, bool simulated)
        {
            var entry = await directory.SnapshotAsync(equipment, ct);
            var sensor = await monitoring.SaveSensorAsync(null, new() { Room = entry.RoomId, Equipment = equipment, Name = label,
                Minimum = 2, Maximum = 8 }, ct);
            var rule = await monitoring.SaveRuleAsync(null, new() { Sensor = sensor, Name = label, Minimum = 2, Maximum = 8,
                DelayMinutes = 5 }, ct);
            var measured = DateTimeOffset.UtcNow.AddMinutes(-10);
            await monitoring.RecordLocalAsync(sensor, new(Guid.NewGuid(), 10, measured), ct);
            await monitoring.RecordLocalAsync(sensor, new(Guid.NewGuid(), 11, measured.AddMinutes(5)), ct);
            var alarm = await db.ClimateAlarms.SingleAsync(row => row.RuleId == rule, ct);
            alarm.Simulated = simulated;
            await db.SaveChangesAsync(ct);
        }
    }
}
