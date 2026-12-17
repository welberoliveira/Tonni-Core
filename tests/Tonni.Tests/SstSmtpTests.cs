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
    public async Task SstSmtpSettingsProtectSecretsKeepTestsSeparateAndRouteAutomationByBranch()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var admin = await SignIn(db, "admin");
        var protection = new EphemeralDataProtectionProvider();
        var policy = new SstSmtpPolicy(["127.0.0.1:27999"]);
        var settings = For(admin);
        var before = await settings.ReadAsync(ct);
        const string secret = "Senha-fixture-privada";
        var draft = new SstSmtpInput("smtp.exemplo.test", 587, SstSmtpPolicy.StartTls, "conta@exemplo.test", secret,
            "SST fictício", "remetente@exemplo.test", true, before.Version);
        var request = new SstSmtpTestInput(Guid.NewGuid(), "destino@exemplo.test", draft);
        var queued = await settings.TestAsync(request, ct);
        Assert.Equal(queued, await settings.TestAsync(request, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => settings.TestAsync(request with { Operation = Guid.NewGuid() }, ct));
        var pending = await db.SstSmtpTests.AsNoTracking().SingleAsync(row => row.Id == queued, ct);
        Assert.NotNull(pending.ProtectedPayload);
        Assert.DoesNotContain(secret, pending.ProtectedPayload);
        Assert.DoesNotContain(request.Recipient!, pending.ProtectedPayload);
        Assert.Equal(before.Version, (await settings.ReadAsync(ct)).Version);
        await Assert.ThrowsAsync<InvalidData>(() => settings.SaveAsync(draft with { Host = "127.0.0.1", Port = 25 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => settings.SaveAsync(draft with { Port = 22 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => settings.SaveAsync(draft with
            { Host = "127.0.0.1", Port = 27999, Security = SstSmtpPolicy.Plain }, ct));
        await settings.SaveAsync(draft, ct);
        var stored = await db.SstSmtpProfiles.AsNoTracking().SingleAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId, ct);
        Assert.NotNull(stored.ProtectedPassword);
        Assert.DoesNotContain(secret, stored.ProtectedPassword);
        var view = await settings.ReadAsync(ct);
        Assert.True(view.PasswordSaved);
        Assert.Equal(before.Version + 1, view.Version);
        Assert.True(view.Enabled);
        Assert.DoesNotContain(secret, System.Text.Json.JsonSerializer.Serialize(view));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => settings.SaveAsync(draft, ct));
        await Assert.ThrowsAsync<InvalidData>(() => settings.SaveAsync(draft with { Version = view.Version, Host = "outro.exemplo.test", Password = null }, ct));
        await settings.SaveAsync(draft with { Version = view.Version, Password = null, SenderName = "SST atualizado" }, ct);
        var another = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var sibling = await SignIn(db, "admin", another.CompanyId, another.BranchId);
        Assert.DoesNotContain((await For(sibling).ReadAsync(ct)).Tests, row => row.Id == queued);
        var tech = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        await Assert.ThrowsAsync<AccessDenied>(() => For(tech).ReadAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => For(tech).TestAsync(request, ct));

        var source = new QueuedJob { CompanyId = admin.CompanyId, BranchId = admin.BranchId, Kind = SstArchiveMailDelivery.JobKind };
        var mailer = new RecordingSmtp();
        var worker = new SstSmtpJobs(db, protection, mailer);
        var usedDefault = false;
        Task DefaultTransport(IdentityMessage _, Guid __, CancellationToken ___) { usedDefault = true; return Task.CompletedTask; }
        var message = new IdentityMessage("destino@exemplo.test", "Assunto fictício", "Corpo fictício");
        await worker.SendForBranchAsync(source, message, source.Id, DefaultTransport, ct);
        Assert.False(usedDefault);
        Assert.Equal(secret, Assert.Single(mailer.Connections).Password);
        Assert.Equal("SST atualizado", Assert.Single(mailer.Connections).SenderName);
        await settings.SaveAsync(draft with { Version = view.Version + 1, Password = null, Enabled = false }, ct);
        await worker.SendForBranchAsync(source, message, source.Id, DefaultTransport, ct);
        Assert.True(usedDefault);
        Assert.Single(mailer.Connections);
        await transaction.RollbackAsync(ct);

        SstSmtpSettings For(Access actor) => new(db, actor, new(db, actor), product, protection, policy);
    }

    private sealed class RecordingSmtp : ISstSmtpTransport
    {
        public List<SstSmtpConnection> Connections { get; } = [];
        public Task SendAsync(SstSmtpConnection connection, string destination, string subject, string body, Guid id, CancellationToken ct)
        {
            Connections.Add(connection);
            return Task.CompletedTask;
        }
    }
}
