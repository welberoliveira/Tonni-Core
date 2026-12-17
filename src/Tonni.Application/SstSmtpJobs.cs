using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed class SstSmtpJobs(TonniDb db, IDataProtectionProvider protection, ISstSmtpTransport transport)
{
    public async Task<bool> RunTestAsync(QueuedJob job, CancellationToken ct)
    {
        if (db.ProductSlug != "sst" || job.Kind != SstSmtpSettings.TestJob) throw new MissingRecord();
        var active = await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true);
        var test = await Scope(db.SstSmtpTests, job).SingleOrDefaultAsync(row => row.Id == job.Id, ct) ?? throw new MissingRecord();
        if (test.Finished.HasValue) return test.Status == SstSmtpSettings.Sent;
        if (!active || !await MayTestAsync(job, test.ActorId, ct))
            return await FinishAsync(test, SstSmtpSettings.Revoked, "O teste perdeu a autorização da filial.", ct);
        var current = await Profiles(job).Select(row => (int?)row.Version).SingleOrDefaultAsync(ct);
        if ((current ?? 0) != test.ProfileVersion)
            return await FinishAsync(test, SstSmtpSettings.Replaced, "Prepare um novo teste com a configuração atual.", ct);
        if (test.Requested.AddHours(1) <= DateTimeOffset.UtcNow || test.ProtectedPayload is null)
            return await FinishAsync(test, SstSmtpSettings.Expired, "Solicite outro teste SMTP.", ct);
        try
        {
            var probe = JsonSerializer.Deserialize<SstSmtpProbe>(SstSmtpSettings.TestProtector(protection, test).Unprotect(test.ProtectedPayload))
                ?? throw new JsonException();
            await transport.SendAsync(probe.Connection, probe.Recipient, "Teste SMTP do Tonni SST",
                "O servidor SMTP aceitou esta mensagem de teste da filial no Tonni SST.", test.Id, ct);
        }
        catch (Exception error) when (error is CryptographicException or JsonException)
        {
            return await FinishAsync(test, SstSmtpSettings.Failed, "O teste exige as chaves originais. Solicite outro teste SMTP.", ct);
        }
        catch (SstSmtpFailure error)
        {
            return await FinishAsync(test, SstSmtpSettings.Failed, error.Message, ct);
        }
        return await FinishAsync(test, SstSmtpSettings.Sent, "O servidor SMTP confirmou o recebimento da mensagem de teste.", ct);
    }

    public async Task SendForBranchAsync(QueuedJob job, IdentityMessage message, Guid id,
        Func<IdentityMessage, Guid, CancellationToken, Task> defaultTransport, CancellationToken ct)
    {
        if (db.ProductSlug != "sst") throw new MissingRecord();
        var profile = await Profiles(job).SingleOrDefaultAsync(row => row.Enabled, ct);
        if (profile is null)
        {
            await defaultTransport(message, id, ct);
            return;
        }
        var connection = new SstSmtpConnection(profile.Host, profile.Port, profile.Security, profile.Username,
            SstSmtpSettings.ReadPassword(protection, profile), profile.SenderName, profile.SenderEmail);
        await transport.SendAsync(connection, message.Email, message.Title, message.Message, id, ct);
    }

    private IQueryable<SstSmtpProfile> Profiles(QueuedJob job) => Scope(db.SstSmtpProfiles, job).AsNoTracking();

    private static IQueryable<T> Scope<T>(DbSet<T> values, QueuedJob job) where T : class, IBranchRecord =>
        values.IgnoreQueryFilters().Where(row => row.CompanyId == job.CompanyId && row.BranchId == job.BranchId);

    private async Task<bool> MayTestAsync(QueuedJob job, Guid actor, CancellationToken ct)
    {
        var membership = await Scope(db.Memberships, job).AsNoTracking().SingleOrDefaultAsync(row =>
            row.Active && row.AccountId == actor && row.Role == Roles.Administrator, ct);
        return membership?.Permissions.Contains(Permission.Operations) == true
            && await db.Accounts.IgnoreQueryFilters().AsNoTracking().AnyAsync(row => row.Active && row.Id == actor, ct);
    }

    private async Task<bool> FinishAsync(SstSmtpTest test, string status, string result, CancellationToken ct)
    {
        test.Finished = DateTimeOffset.UtcNow;
        test.Status = status;
        test.Result = result;
        test.ProtectedPayload = null;
        db.Audit.Add(new Audit { Action = "sst.smtp_teste_concluir", ActorId = test.ActorId, CompanyId = test.CompanyId,
            BranchId = test.BranchId, EntityId = test.Id, Result = status == SstSmtpSettings.Sent ? "permitido" : "falha",
            Detail = status, Created = test.Finished.Value });
        await db.SaveChangesAsync(ct);
        return status == SstSmtpSettings.Sent;
    }
}
