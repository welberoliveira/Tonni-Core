using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstSmtpInput(string? Host, int Port, string? Security, string? Username, string? Password, string? SenderName,
    string? SenderEmail, bool Enabled, int Version);
public sealed record SstSmtpTestInput(Guid Operation, string? Recipient, SstSmtpInput Configuration);
public sealed record SstSmtpSettingsView(string Host, int Port, string Security, string Username, bool PasswordSaved, string SenderName,
    string SenderEmail, bool Enabled, int Version, DateTimeOffset? Updated, IReadOnlyList<SstSmtpTestView> Tests);
public sealed record SstSmtpTestView(Guid Id, int ProfileVersion, string Status, string? Result, DateTimeOffset Requested, DateTimeOffset? Finished);
internal sealed record SstSmtpProbe(SstSmtpConnection Connection, string Recipient);

public sealed class SstSmtpSettings(TonniDb db, Access access, AccessService audit, Product product, IDataProtectionProvider protection, SstSmtpPolicy policy)
{
    public const string Path = "/automacoes/smtp";
    public const string Title = "SMTP das automações";
    public const string TestJob = "sst.smtp_teste";
    public const string Queued = "Na fila";
    public const string Sent = "Aceito pelo servidor";
    public const string Failed = "Falha no envio";
    public const string Replaced = "Configuração substituída";
    public const string Revoked = "Acesso revogado";
    public const string Expired = "Teste expirado";

    private IQueryable<SstSmtpProfile> Profiles => db.SstSmtpProfiles.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<SstSmtpTest> Tests => db.SstSmtpTests.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public static bool CanManage(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Operations);

    public void Require()
    {
        if (product.Slug != "sst") throw new MissingRecord();
        if (!CanManage(access.Unit)) throw new AccessDenied();
    }

    public async Task<SstSmtpSettingsView> ReadAsync(CancellationToken ct)
    {
        Require();
        var profile = await Profiles.AsNoTracking().SingleOrDefaultAsync(ct);
        var history = await Tests.AsNoTracking().OrderByDescending(row => row.Requested).ThenByDescending(row => row.Id)
            .Select(row => new SstSmtpTestView(row.Id, row.ProfileVersion, row.Status, row.Result, row.Requested, row.Finished)).Take(12).ToArrayAsync(ct);
        audit.Log(profile?.Id ?? access.BranchId, "sst.smtp_consultar");
        await db.SaveChangesAsync(ct);
        return new(profile?.Host ?? "", profile?.Port ?? 587, profile?.Security ?? SstSmtpPolicy.StartTls, profile?.Username ?? "",
            profile?.ProtectedPassword is not null, profile?.SenderName ?? "", profile?.SenderEmail ?? "", profile?.Enabled ?? false,
            profile?.Version ?? 0, profile?.Updated, history);
    }

    public async Task SaveAsync(SstSmtpInput input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var saved = await Profiles.SingleOrDefaultAsync(ct);
        CheckVersion(saved, input.Version);
        var connection = Prepare(input, saved);
        var row = saved ?? new SstSmtpProfile { CompanyId = access.CompanyId, BranchId = access.BranchId };
        row.Host = connection.Host;
        row.Port = connection.Port;
        row.Security = connection.Security;
        row.Username = connection.Username;
        row.ProtectedPassword = connection.Password is { } password ? PasswordProtector(protection, row.CompanyId, row.BranchId).Protect(password) : null;
        row.SenderName = connection.SenderName;
        row.SenderEmail = connection.SenderEmail;
        row.Enabled = input.Enabled;
        row.Updated = DateTimeOffset.UtcNow;
        if (saved is null) db.SstSmtpProfiles.Add(row);
        else row.Version++;
        audit.Log(row.Id, "sst.smtp_salvar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> TestAsync(SstSmtpTestInput input, CancellationToken ct)
    {
        Require();
        if (input.Operation == Guid.Empty || input.Configuration is null)
            throw new InvalidData("Atualize o formulário e confira a configuração do teste.");
        await LockAsync(ct);
        var existing = await Tests.AsNoTracking().SingleOrDefaultAsync(row => row.ActorId == access.User.Id && row.Operation == input.Operation, ct);
        if (existing is not null)
        {
            if (existing.ProfileVersion != input.Configuration.Version) throw new ConcurrentEdit("Atualize o formulário antes de testar outra versão.");
            return existing.Id;
        }
        var saved = await Profiles.AsNoTracking().SingleOrDefaultAsync(ct);
        CheckVersion(saved, input.Configuration.Version);
        var connection = Prepare(input.Configuration, saved);
        var destination = CompanyService.Email(input.Recipient);
        if (await Tests.AnyAsync(row => row.Finished == null && row.ProfileVersion == input.Configuration.Version, ct))
            throw new ConcurrentEdit("Aguarde o resultado do teste desta configuração.");
        var test = new SstSmtpTest { CompanyId = access.CompanyId, BranchId = access.BranchId, ActorId = access.User.Id,
            ProfileVersion = input.Configuration.Version, Operation = input.Operation, Status = Queued, Requested = DateTimeOffset.UtcNow };
        test.ProtectedPayload = TestProtector(protection, test).Protect(JsonSerializer.Serialize(new SstSmtpProbe(connection, destination)));
        db.SstSmtpTests.Add(test);
        db.Jobs.Add(new QueuedJob { Id = test.Id, CompanyId = test.CompanyId, BranchId = test.BranchId, Kind = TestJob, Available = test.Requested });
        audit.Log(test.Id, "sst.smtp_testar");
        await db.SaveChangesAsync(ct);
        return test.Id;
    }

    private SstSmtpConnection Prepare(SstSmtpInput input, SstSmtpProfile? saved)
    {
        var host = CompanyService.Text(input.Host, "Servidor SMTP", 253).ToLowerInvariant();
        var security = input.Security ?? "";
        var username = CompanyService.Text(input.Username, "Usuário SMTP", 254, false);
        var sender = CompanyService.Email(input.SenderEmail);
        var name = CompanyService.Text(input.SenderName, "Nome do remetente", 120, false);
        if (name.Any(char.IsControl) || username.Any(char.IsControl) || input.Password is { Length: > 512 }
            || input.Password?.Any(char.IsControl) == true)
            throw new InvalidData("Confira o nome e as credenciais SMTP.");
        try { policy.Validate(host, input.Port, security, username.Length > 0); }
        catch (SstSmtpFailure error) { throw new InvalidData(error.Message); }

        var password = input.Password;
        if (username.Length == 0 && !string.IsNullOrEmpty(password))
            throw new InvalidData("Informe o usuário correspondente à senha SMTP.");
        if (username.Length > 0 && string.IsNullOrEmpty(password))
        {
            if (saved is null || saved.Host != host || saved.Port != input.Port || saved.Security != security || saved.Username != username
                || saved.ProtectedPassword is null)
                throw new InvalidData("Informe a senha para este servidor e usuário SMTP.");
            try { password = ReadPassword(protection, saved); }
            catch (SstSmtpFailure error) { throw new InvalidData(error.Message); }
        }
        return new(host, input.Port, security, username, string.IsNullOrEmpty(password) ? null : password, name, sender);
    }

    private static void CheckVersion(SstSmtpProfile? saved, int version)
    {
        if ((saved?.Version ?? 0) != version) throw new ConcurrentEdit("A configuração SMTP mudou. Confira a versão atual.");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private static IDataProtector PasswordProtector(IDataProtectionProvider provider, Guid company, Guid branch) =>
        provider.CreateProtector("Tonni.SST.SMTP.Senha.v1", company.ToString("D"), branch.ToString("D"));

    internal static string? ReadPassword(IDataProtectionProvider provider, SstSmtpProfile profile)
    {
        try { return profile.ProtectedPassword is null ? null : PasswordProtector(provider, profile.CompanyId, profile.BranchId).Unprotect(profile.ProtectedPassword); }
        catch (CryptographicException) { throw new SstSmtpFailure("A senha SMTP exige as chaves originais da filial. Informe uma nova senha para recuperar a configuração."); }
    }

    internal static IDataProtector TestProtector(IDataProtectionProvider provider, SstSmtpTest test) =>
        provider.CreateProtector("Tonni.SST.SMTP.Teste.v1", test.CompanyId.ToString("D"), test.BranchId.ToString("D"), test.Id.ToString("D"));
}
