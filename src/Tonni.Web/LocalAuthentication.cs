using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Web;

public sealed record LocalSession(Guid Id, Guid AccountId, DateTimeOffset? Mfa)
{
    public bool RecentMfa => Mfa >= DateTimeOffset.UtcNow.AddMinutes(-15);
    public static LocalSession? From(HttpContext context) => context.Features.Get<LocalSession>();
}

public sealed record LoginAttempt(string? Challenge, LoginSession? Session);
public sealed record MfaCompletion(LoginSession Session, string[] RecoveryCodes);
public sealed record AccountSessionView(Guid Id, string Device, DateTimeOffset Seen, DateTimeOffset Expires, bool Current, string Status, bool MayRevoke);

public sealed partial class LocalAuthentication(TonniDb db, ProductSession product, IDataProtectionProvider protection)
{
    private readonly IDataProtector _mfa = protection.CreateProtector("Tonni.Mfa.v1");
    private static readonly TimeSpan Inactivity = TimeSpan.FromMinutes(40);
    private const string LoginPurpose = "mfa-login";
    private const string ResetPurpose = "senha";
    private const string ActivationPurpose = "ativar";
    private const string BackupPurpose = "reserva";

    public static string Destination(Product product, string? path)
    {
        if (path is null || path.Length > 2048 || !path.StartsWith(product.Prefix + "/", StringComparison.Ordinal)
            || path.Contains('\\') || path.Any(char.IsControl)) return product.Prefix + "/";
        var route = path.Split('?', '#')[0];
        var decoded = Uri.UnescapeDataString(route);
        if (decoded.Contains('\\') || decoded.Any(char.IsControl) || decoded.Split('/').Any(part => part is ".." or ".")
            || route.StartsWith(product.Prefix + "/login", StringComparison.Ordinal)) return product.Prefix + "/";
        return path;
    }

    public async Task<LocalSession?> ValidateAsync(ClaimsPrincipal? principal, CancellationToken ct)
    {
        if (principal?.FindFirstValue("segmento") != product.Product.Slug
            || !Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var account)
            || !Guid.TryParse(principal.FindFirstValue("sessao"), out var id)) return null;
        var now = DateTimeOffset.UtcNow;
        var idle = now.Subtract(Inactivity);
        var found = await (from session in db.Sessions.AsNoTracking()
                           join credential in db.Credentials.AsNoTracking() on session.AccountId equals credential.AccountId
                           join user in db.Accounts.IgnoreQueryFilters().AsNoTracking() on session.AccountId equals user.Id
                           where session.Id == id && session.AccountId == account && user.Active && !session.Revoked
                               && session.Version == credential.Version && session.Expires > now && session.Seen > idle
                           select new { Session = session, credential.Support, Enrolled = credential.Totp != null }).SingleOrDefaultAsync(ct);
        if (found is null || (product.TwoFactorEnabled && found.Session.Mfa is null
            && (found.Enrolled || await RequiresMfaAsync(account, found.Support, ct)))) return null;
        if (found.Session.Seen < now.AddMinutes(-4))
            await db.Sessions.Where(row => row.Id == id && row.Seen < now.AddMinutes(-4) && !row.Revoked)
                .ExecuteUpdateAsync(values => values.SetProperty(row => row.Seen, now), ct);
        return new LocalSession(id, account, found.Session.Mfa);
    }

    public async Task<LoginAttempt?> StartAsync(string? login, string? password, string origin, string agent, CancellationToken ct)
    {
        var normalized = Normalize(login);
        if (!await AllowAsync("entrada", normalized, origin, ct)) { await RecordAsync(null, "entrada", "limite", ct); return null; }
        var person = await FindAsync(normalized, ct);
        var verified = IdentitySecurity.Verify(person?.Credential.PasswordHash, password is { Length: <= 128 } ? password : "");
        if (person is null || !person.Active || verified == PasswordVerificationResult.Failed)
        {
            await RecordAsync(person?.Credential.AccountId, "entrada", "recusada", ct);
            return null;
        }

        var now = DateTimeOffset.UtcNow;
        var candidate = person.Credential;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var credential = await LockCredentialAsync(candidate.AccountId, ct);
        if (credential is null || credential.Version != candidate.Version || credential.PasswordHash != candidate.PasswordHash) return null;
        await ClearAccountLimitAsync("entrada", normalized, ct);
        if (verified == PasswordVerificationResult.SuccessRehashNeeded) credential.PasswordHash = IdentitySecurity.HashPassword(password!);
        if (product.TwoFactorEnabled && (credential.Totp is not null || await RequiresMfaAsync(credential.AccountId, credential.Support, ct)))
        {
            var secret = credential.Totp is null ? _mfa.Protect(IdentitySecurity.CreateSecret()) : null;
            var challenge = NewToken(credential, LoginPurpose, now.AddMinutes(5), secret);
            await RecordAsync(credential.AccountId, "entrada", "segundo_fator", ct);
            await transaction.CommitAsync(ct);
            return new LoginAttempt(challenge, null);
        }
        var session = NewSession(credential, now, false, agent);
        await RecordAsync(credential.AccountId, "entrada", "permitida", ct);
        await transaction.CommitAsync(ct);
        return new LoginAttempt(null, session);
    }

    public async Task<string?> SetupKeyAsync(string? raw, CancellationToken ct)
    {
        if (!product.TwoFactorEnabled) return null;
        var found = await FindTokenAsync(raw, LoginPurpose, ct);
        return found?.ProtectedData is { } data ? _mfa.Unprotect(data) : null;
    }

    public async Task<MfaCompletion?> CompleteAsync(string? raw, string? code, string origin, string agent, CancellationToken ct)
    {
        if (!product.TwoFactorEnabled) return null;
        var pending = await FindTokenAsync(raw, LoginPurpose, ct);
        if (pending is null || !await AllowAsync("mfa", pending.AccountId.ToString(), origin, ct)) return null;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var credential = await LockCredentialAsync(pending.AccountId, ct);
        var token = await LockTokenAsync(pending.Hash, ct);
        var now = DateTimeOffset.UtcNow;
        if (credential is null || token is null || credential.Version != token.Version || token.Expires <= now
            || !await IsActiveAsync(credential.AccountId, ct)) return null;
        var enroll = credential.Totp is null;
        var secret = credential.Totp ?? token.ProtectedData;
        if (secret is null || !await VerifySecondFactorAsync(credential, secret, code, now, !enroll, ct))
        {
            await RecordAsync(credential.AccountId, "segundo_fator", "recusado", ct);
            await transaction.CommitAsync(ct);
            return null;
        }
        var codes = Array.Empty<string>();
        if (enroll)
        {
            credential.Totp = secret;
            credential.Version++;
            codes = Enumerable.Range(0, 10).Select(_ => Convert.ToHexString(RandomNumberGenerator.GetBytes(16))).ToArray();
            foreach (var backup in codes)
                db.IdentityTokens.Add(new IdentityToken { Hash = IdentitySecurity.Hash(backup), AccountId = credential.AccountId,
                    Version = credential.Version, Expires = now.AddYears(2), Purpose = BackupPurpose });
        }
        db.IdentityTokens.Remove(token);
        var session = NewSession(credential, now, true, agent);
        await RecordAsync(credential.AccountId, enroll ? "segundo_fator.configurar" : "entrada", "permitida", ct);
        await transaction.CommitAsync(ct);
        return new MfaCompletion(session, codes);
    }

    public async Task<bool> RefreshMfaAsync(LocalSession session, string? code, string origin, CancellationToken ct)
    {
        if (!product.TwoFactorEnabled) return false;
        if (!await AllowAsync("mfa", session.AccountId.ToString(), origin, ct)) return false;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var credential = await LockCredentialAsync(session.AccountId, ct);
        var now = DateTimeOffset.UtcNow;
        var row = await db.Sessions.SingleOrDefaultAsync(item => item.Id == session.Id && !item.Revoked && item.Expires > now, ct);
        if (credential?.Totp is not { } secret || row is null || row.Version != credential.Version
            || !await VerifySecondFactorAsync(credential, secret, code, now, false, ct)) return false;
        row.Mfa = now;
        await RecordAsync(session.AccountId, "segundo_fator.renovar", "permitida", ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task<string?> PrepareEnrollmentAsync(LocalSession session, string? password, string origin, CancellationToken ct)
    {
        if (!product.TwoFactorEnabled) return null;
        if (!await AllowAsync("reauth", session.AccountId.ToString(), origin, ct)) return null;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var credential = await LockCredentialAsync(session.AccountId, ct);
        if (credential is null || credential.Totp is not null || !await SessionCurrentAsync(session, credential, ct)
            || IdentitySecurity.Verify(credential.PasswordHash, password is { Length: <= 128 } ? password : "") == PasswordVerificationResult.Failed) return null;
        var token = NewToken(credential, LoginPurpose, DateTimeOffset.UtcNow.AddMinutes(5), _mfa.Protect(IdentitySecurity.CreateSecret()));
        await RecordAsync(session.AccountId, "segundo_fator.iniciar", "permitida", ct);
        await transaction.CommitAsync(ct);
        return token;
    }

    public async Task<bool> HasMfaAsync(Guid account, CancellationToken ct) =>
        await db.Credentials.AnyAsync(row => row.AccountId == account && row.Totp != null, ct);

    public async Task RequestPasswordAsync(string? login, string origin, CancellationToken ct)
    {
        var normalized = Normalize(login);
        if (!await AllowAsync("recuperar", normalized, origin, ct)) return;
        var person = await FindAsync(normalized, ct);
        if (person is not { Active: true, Credential.EmailVerified: true } || person.Credential.Email is null) return;

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var credential = await LockCredentialAsync(person.Credential.AccountId, ct);
        if (credential?.Email is not { } email || !credential.EmailVerified) return;
        var now = DateTimeOffset.UtcNow;
        var purpose = credential.PasswordHash is null ? ActivationPurpose : ResetPurpose;
        if (await db.IdentityTokens.AnyAsync(row => row.AccountId == credential.AccountId && row.Purpose == purpose
            && row.Version == credential.Version && row.Expires > now.AddMinutes(25), ct)) return;
        var expires = now.AddMinutes(30);
        var token = NewToken(credential, purpose, expires);
        var url = (product.PublicOrigin ?? throw new InvalidOperationException("Configure a origem pública.")) + product.Product.Prefix
            + "/esqueci-a-senha?codigo=" + token;
        IdentityOutbox.Add(db, protection, new IdentityMessage(email,
            (purpose == ActivationPurpose ? "Ativação da conta · " : "Redefinição de senha · ") + product.Product.Name,
            "Defina sua senha no endereço " + url + "\r\nO link fica disponível por 30 minutos."), expires, now);
        await RecordAsync(credential.AccountId, "senha.solicitar", "enfileirada", ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<bool> ResetAsync(string? raw, string password, string origin, CancellationToken ct)
    {
        var pending = await FindTokenAsync(raw, ResetPurpose, ct) ?? await FindTokenAsync(raw, ActivationPurpose, ct);
        if (pending is null || !await AllowAsync("redefinir", pending.AccountId.ToString(), origin, ct)) return false;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var credential = await LockCredentialAsync(pending.AccountId, ct);
        var token = await LockTokenAsync(pending.Hash, ct);
        if (credential is null || token is null || credential.Version != token.Version || token.Expires <= DateTimeOffset.UtcNow
            || !await IsActiveAsync(pending.AccountId, ct)) return false;
        credential.PasswordHash = IdentitySecurity.HashPassword(password);
        credential.Version++;
        db.IdentityTokens.Remove(token);
        await RecordAsync(credential.AccountId, token.Purpose == ActivationPurpose ? "conta.ativar" : "senha.redefinir", "permitida", ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task<bool> ChangeAsync(LocalSession session, string? current, string password, string origin, CancellationToken ct)
    {
        if (!await AllowAsync("reauth", session.AccountId.ToString(), origin, ct)) return false;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var credential = await LockCredentialAsync(session.AccountId, ct);
        if (credential is null || !await SessionCurrentAsync(session, credential, ct) ||
            IdentitySecurity.Verify(credential.PasswordHash, current is { Length: <= 128 } ? current : "") == PasswordVerificationResult.Failed)
            return false;
        credential.PasswordHash = IdentitySecurity.HashPassword(password);
        credential.Version++;
        await RecordAsync(credential.AccountId, "senha.alterar", "permitida", ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public Task<ClimateOwnAccountInvitation?> OwnAccountPreviewAsync(string? raw, CancellationToken ct) => ValidToken(raw)
        ? ClimateOwnAccounts.PreviewInvitationAsync(db, IdentitySecurity.Hash(raw!), ct)
        : Task.FromResult<ClimateOwnAccountInvitation?>(null);

    public async Task<bool> AcceptInviteAsync(string? raw, LocalSession? session, string? username, string? name,
        string? password, CancellationToken ct, bool authorizeAssistance = false)
    {
        if (!ValidToken(raw)) return false;
        var hash = IdentitySecurity.Hash(raw!);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var candidate = await db.Invitations.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row => row.TokenHash == hash, ct);
        if (candidate is null) return false;
        var ownAccount = authorizeAssistance ? await ClimateOwnAccounts.ForInvitationAsync(db, candidate, ct) : null;
        if (ownAccount is not null && !await DbScope.LockActiveBranchAsync(db, ownAccount.CompanyId, ownAccount.BranchId, ct, shared: true))
            ownAccount = null;
        var targets = await DbScope.InvitationBranchIdsAsync(db, candidate, ct);
        foreach (var branch in targets.Order())
            if (!await DbScope.LockActiveBranchAsync(db, candidate.CompanyId, branch, ct)) return false;
        var invite = await DbScope.TeamInviteForUpdateAsync(db, candidate.CompanyId, candidate.Id, ct);
        var now = DateTimeOffset.UtcNow;
        if (invite is null || invite.TokenHash != hash || invite.Accepted.HasValue || invite.Revoked.HasValue || invite.Expires <= now)
            return false;
        Guid accountId;
        var email = Normalize(invite.Email);
        if (session is not null)
        {
            var existing = await LockCredentialAsync(session.AccountId, ct);
            if (existing is null || !existing.EmailVerified || existing.Email != email || !await SessionCurrentAsync(session, existing, ct)) return false;
            accountId = existing.AccountId;
        }
        else
        {
            var login = Normalize(username);
            var display = name?.Trim();
            if (login.Length is < 3 or > 100 || !login.All(letter => char.IsAsciiLetterOrDigit(letter) || letter is '_' or '-' or '.')
                || display is not { Length: >= 2 and <= 150 } || password is null
                || await db.Credentials.AnyAsync(row => row.Login == login || row.Email == email, ct)
                || await db.Accounts.IgnoreQueryFilters().AnyAsync(row => row.Email == email, ct)) return false;
            var account = new Account { Issuer = "tonni-local:" + product.Product.Slug, Subject = Guid.NewGuid().ToString("N"),
                Name = display, Email = email };
            accountId = account.Id;
            db.AddRange(account, new Credential { AccountId = accountId, Login = login, Email = email,
                EmailVerified = true, PasswordHash = IdentitySecurity.HashPassword(password) });
        }
        if (await db.Memberships.IgnoreQueryFilters().AnyAsync(row => row.AccountId == accountId && row.CompanyId == invite.CompanyId
            && targets.Contains(row.BranchId), ct)) return false;
        var permissions = product.Product.Slug == "sst" ? invite.Permissions.Where(permission => permission != Permission.Clinical).ToArray() : invite.Permissions;
        await SstThirdPartyAccess.ValidateInvitationAsync(db, invite, targets, ct);
        await TeamAdministration.AddAcceptedMembershipsAsync(db, invite, accountId, permissions, targets, ct);
        await ClimateTechnicians.AttachAcceptedAsync(db, invite, accountId, targets, ct);
        db.Audit.AddRange(targets.Select(branch => new Audit { ActorId = accountId, CompanyId = invite.CompanyId, BranchId = branch,
            EntityId = invite.Id, Action = "permissao.aceitar_convite", Result = "permitido", Created = now }));
        if (ownAccount is not null) await ClimateOwnAccounts.GrantAssistanceAsync(db, ownAccount, accountId, now, ct);
        invite.Accepted = now;
        try
        {
            await RecordAsync(accountId, "convite.aceitar", "permitida", ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        catch (DbUpdateException error) when (error.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 })
        {
            return false;
        }
    }

    public async Task RevokeAsync(LocalSession session, CancellationToken ct)
    {
        var row = await db.Sessions.SingleOrDefaultAsync(item => item.Id == session.Id && item.AccountId == session.AccountId, ct);
        if (row is not null) row.Revoked = true;
        await RecordAsync(session.AccountId, "saida", "revogada", ct);
    }

    public async Task<IReadOnlyList<AccountSessionView>> GetSessionsAsync(LocalSession session, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var version = await db.Credentials.Where(row => row.AccountId == session.AccountId).Select(row => row.Version).SingleAsync(ct);
        var rows = await db.Sessions.AsNoTracking().Where(row => row.AccountId == session.AccountId)
            .OrderByDescending(row => row.Id == session.Id).ThenByDescending(row => row.Seen).ThenBy(row => row.Id).Take(50).ToListAsync(ct);
        return rows.Select(row =>
        {
            var active = !row.Revoked && row.Version == version && row.Expires > now && row.Seen > now.Subtract(Inactivity);
            return new AccountSessionView(row.Id, row.Device ?? "Dispositivo não registrado", row.Seen, row.Expires, row.Id == session.Id,
                row.Revoked || row.Version != version ? "Encerrada" : active ? "Ativa" : "Expirada", active && row.Id != session.Id);
        }).ToArray();
    }

    public async Task<bool> RevokeOtherSessionAsync(LocalSession session, Guid id, CancellationToken ct)
    {
        if (id == session.Id || id == Guid.Empty) return false;
        var row = await db.Sessions.SingleOrDefaultAsync(item => item.Id == id && item.AccountId == session.AccountId, ct);
        if (row is null) return false;
        if (!row.Revoked)
        {
            row.Revoked = true;
            await RecordAsync(session.AccountId, "sessao.encerrar", "revogada", ct);
        }
        return true;
    }

    private async Task<bool> VerifySecondFactorAsync(Credential credential, string protectedSecret, string? code,
        DateTimeOffset now, bool allowBackup, CancellationToken ct)
    {
        code = code?.Trim() ?? "";
        if (IdentitySecurity.MatchTotp(_mfa.Unprotect(protectedSecret), code, now, credential.LastTotp) is { } step)
        {
            credential.LastTotp = step;
            return true;
        }
        if (!allowBackup || code.Length != 32 || !code.All(Uri.IsHexDigit)) return false;
        var token = await LockTokenAsync(IdentitySecurity.Hash(code.ToUpperInvariant()), ct);
        if (token is null || token.AccountId != credential.AccountId || token.Purpose != BackupPurpose || token.Expires <= now) return false;
        db.IdentityTokens.Remove(token);
        return true;
    }

    private async Task<bool> AllowAsync(string flow, string login, string origin, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var until = now.AddMinutes(10);
        var table = db.Table("limite_acesso");
        foreach (var (value, maximum) in new[] { ("origem:" + origin, 100), ("conta:" + login, 8) })
        {
            var key = IdentitySecurity.Hash(flow + "/" + value);
            var update = $"INSERT INTO `{table}` (`key`,attempts,`until`) VALUES ({{0}},1,{{1}}) " +
                "ON DUPLICATE KEY UPDATE attempts = IF(`until` <= {2}, 1, LEAST(attempts + 1, 1000)), `until` = IF(`until` <= {2}, {1}, `until`)";
            await db.Database.ExecuteSqlRawAsync(update, new object[] { key, until.UtcDateTime, now.UtcDateTime }, ct);
            if (await db.LoginLimits.AsNoTracking().AnyAsync(row => row.Key == key && row.Attempts > maximum, ct)) return false;
        }
        return true;
    }

    private Task<int> ClearAccountLimitAsync(string flow, string login, CancellationToken ct)
    {
        var key = IdentitySecurity.Hash(flow + "/conta:" + login);
        return db.LoginLimits.Where(row => row.Key == key).ExecuteUpdateAsync(values => values.SetProperty(row => row.Attempts, 0), ct);
    }

    private sealed record Person(Credential Credential, bool Active);

    private Task<Person?> FindAsync(string identifier, CancellationToken ct) => (from credential in db.Credentials.AsNoTracking()
        join account in db.Accounts.IgnoreQueryFilters().AsNoTracking() on credential.AccountId equals account.Id
        where identifier.Contains('@') ? credential.Email == identifier && credential.EmailVerified : credential.Login == identifier
        select new Person(credential, account.Active)).SingleOrDefaultAsync(ct);

    private Task<bool> IsActiveAsync(Guid account, CancellationToken ct) =>
        db.Accounts.IgnoreQueryFilters().AnyAsync(row => row.Id == account && row.Active, ct);

    private Task<bool> SessionCurrentAsync(LocalSession session, Credential credential, CancellationToken ct) =>
        db.Sessions.AnyAsync(row => row.Id == session.Id && row.AccountId == credential.AccountId && row.Version == credential.Version
            && !row.Revoked && row.Expires > DateTimeOffset.UtcNow, ct);

    private async Task<bool> RequiresMfaAsync(Guid account, bool support, CancellationToken ct)
    {
        if (support) return true;
        var grants = await db.Memberships.IgnoreQueryFilters().AsNoTracking().Where(row => row.AccountId == account && row.Active)
            .Select(row => new { row.Role, row.Permissions }).ToListAsync(ct);
        return grants.Any(row => row.Role == Roles.Administrator || row.Permissions.Contains(Permission.Clinical));
    }

    private static string Normalize(string? value) => value is { Length: <= 254 } ? value.Trim().ToLowerInvariant() : "";
    private static bool ValidToken(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private async Task<IdentityToken?> FindTokenAsync(string? value, string purpose, CancellationToken ct)
    {
        if (!ValidToken(value)) return null;
        var hash = IdentitySecurity.Hash(value!);
        return await db.IdentityTokens.AsNoTracking().SingleOrDefaultAsync(row => row.Hash == hash && row.Purpose == purpose
            && row.Expires > DateTimeOffset.UtcNow, ct);
    }

    private async Task<Credential?> LockCredentialAsync(Guid account, CancellationToken ct)
    {
        var query = $"SELECT * FROM `{db.Table("credencial")}` WHERE account_id = {{0}} FOR UPDATE";
        return (await db.Credentials.FromSqlRaw(query, account.ToString()).ToListAsync(ct)).SingleOrDefault();
    }

    private async Task<IdentityToken?> LockTokenAsync(string hash, CancellationToken ct)
    {
        var query = $"SELECT * FROM `{db.Table("codigo_acesso")}` WHERE hash = {{0}} FOR UPDATE";
        return (await db.IdentityTokens.FromSqlRaw(query, hash).ToListAsync(ct)).SingleOrDefault();
    }

    private string NewToken(Credential credential, string purpose, DateTimeOffset expires, string? protectedData = null)
    {
        var raw = IdentitySecurity.Token();
        db.IdentityTokens.Add(new IdentityToken { Hash = IdentitySecurity.Hash(raw), AccountId = credential.AccountId,
            Version = credential.Version, Purpose = purpose, Expires = expires, ProtectedData = protectedData });
        return raw;
    }

    private LoginSession NewSession(Credential credential, DateTimeOffset now, bool mfa, string agent)
    {
        var row = new LoginSession { AccountId = credential.AccountId, Expires = now.AddHours(8), Seen = now,
            Version = credential.Version, Mfa = mfa ? now : null, Device = Device(agent) };
        db.Sessions.Add(row);
        return row;
    }

    private static string Device(string agent)
    {
        string? system = agent.Contains("Android", StringComparison.OrdinalIgnoreCase) ? "Android"
            : agent.Contains("iPhone", StringComparison.OrdinalIgnoreCase) ? "iPhone"
            : agent.Contains("iPad", StringComparison.OrdinalIgnoreCase) ? "iPad"
            : agent.Contains("Windows", StringComparison.OrdinalIgnoreCase) ? "Windows"
            : agent.Contains("Macintosh", StringComparison.OrdinalIgnoreCase) ? "macOS"
            : agent.Contains("Linux", StringComparison.OrdinalIgnoreCase) ? "Linux" : null;
        string? browser = agent.Contains("Edg", StringComparison.OrdinalIgnoreCase) ? "Microsoft Edge"
            : agent.Contains("Firefox", StringComparison.OrdinalIgnoreCase) ? "Mozilla Firefox"
            : agent.Contains("Chrome", StringComparison.OrdinalIgnoreCase) ? "Google Chrome"
            : agent.Contains("Safari", StringComparison.OrdinalIgnoreCase) ? "Safari" : null;
        return string.Join(" · ", new[] { browser, system }.OfType<string>().DefaultIfEmpty("Navegador não identificado"));
    }

    private Task RecordAsync(Guid? account, string action, string result, CancellationToken ct)
    {
        db.IdentityAudits.Add(new IdentityAudit { AccountId = account, Action = action, Result = result, Created = DateTimeOffset.UtcNow });
        return db.SaveChangesAsync(ct);
    }
}

public sealed class LocalCookieEvents(LocalAuthentication authentication) : CookieAuthenticationEvents
{
    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var session = await authentication.ValidateAsync(context.Principal, context.HttpContext.RequestAborted);
        if (session is null) context.RejectPrincipal();
        else context.HttpContext.Features.Set(session);
    }

    public static Task SignInAsync(HttpContext context, ProductSession scope, LoginSession session)
    {
        context.Response.Cookies.Delete(scope.ContextCookie, scope.ContextCookieOptions(context.Request));
        Claim[] claims = [new(ClaimTypes.NameIdentifier, session.AccountId.ToString()), new("sessao", session.Id.ToString()),
            new("segmento", scope.Product.Slug)];
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
        return context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal, new AuthenticationProperties
        {
            ExpiresUtc = session.Expires
        });
    }
}
