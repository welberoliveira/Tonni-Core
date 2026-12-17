using System.Net.Mail;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Infrastructure;

namespace Tonni.Web;

public sealed partial class LocalAuthentication
{
    private const string EmailChangePurpose = "confirmar-email";
    private readonly IDataProtector _emailChange = protection.CreateProtector("Tonni.AlteracaoEmail.v1");

    public async Task<bool> RequestEmailChangeAsync(LocalSession session, string? email, string? password, string origin, CancellationToken ct,
        bool verifyCurrent = false)
    {
        if (verifyCurrent && product.Product.Slug != "seguranca") return false;
        var address = Normalize(email);
        if ((!verifyCurrent && !IsConfirmationAddress(address)) || !await AllowAsync(EmailChangePurpose, session.AccountId.ToString(), origin, ct))
            return false;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var credential = await LockCredentialAsync(session.AccountId, ct);
        if (credential is null || !await SessionCurrentAsync(session, credential, ct)
            || IdentitySecurity.Verify(credential.PasswordHash, password is { Length: <= 128 } ? password : "") == PasswordVerificationResult.Failed)
            return false;
        if (verifyCurrent)
        {
            if (credential.EmailVerified || credential.Email is not { } pending || !IsConfirmationAddress(pending)) return false;
            address = pending;
        }
        else if (credential.Email == address) return false;
        if (await EmailUsedAsync(credential.AccountId, address, ct)) return false;
        await db.IdentityTokens.Where(row => row.AccountId == credential.AccountId && row.Purpose == EmailChangePurpose).ExecuteDeleteAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var expires = now.AddMinutes(30);
        var token = NewToken(credential, EmailChangePurpose, expires, _emailChange.Protect(address));
        var publicOrigin = product.PublicOrigin ?? throw new InvalidOperationException("Configure a origem pública.");
        var url = publicOrigin + product.Product.Prefix + "/confirmar-email?codigo=" + token;
        var subject = verifyCurrent ? "Confirmação do e-mail de acesso" : "Confirmação de novo e-mail";
        var opening = verifyCurrent ? "Confirme seu e-mail de acesso no endereço " : "Confirme seu novo e-mail no endereço ";
        IdentityOutbox.Add(db, protection, new IdentityMessage(address, subject + " · " + product.Product.Name,
            opening + url + "\r\nO link fica disponível por 30 minutos."), expires, now);
        await RecordAsync(credential.AccountId, "email.solicitar", "enfileirada", ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task<bool> ConfirmEmailChangeAsync(LocalSession session, string? value, string origin, CancellationToken ct)
    {
        var pending = await FindTokenAsync(value, EmailChangePurpose, ct);
        if (pending?.AccountId != session.AccountId || !await AllowAsync("confirmar_novo_email", session.AccountId.ToString(), origin, ct)) return false;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var credential = await LockCredentialAsync(session.AccountId, ct);
        var token = await LockTokenAsync(pending.Hash, ct);
        if (credential is null || token?.ProtectedData is not { } payload || token.Version != credential.Version
            || token.Expires <= DateTimeOffset.UtcNow || !await SessionCurrentAsync(session, credential, ct)) return false;
        var address = _emailChange.Unprotect(payload);
        if (await EmailUsedAsync(session.AccountId, address, ct)) return false;
        var account = await db.Accounts.IgnoreQueryFilters().SingleAsync(row => row.Id == session.AccountId, ct);
        account.Email = address;
        credential.Email = address;
        credential.EmailVerified = true;
        var previousVersion = credential.Version;
        credential.Version++;
        var nextVersion = credential.Version;
        await db.IdentityTokens.Where(row => row.AccountId == session.AccountId && row.Purpose == BackupPurpose && row.Version == previousVersion)
            .ExecuteUpdateAsync(values => values.SetProperty(row => row.Version, nextVersion), ct);
        db.IdentityTokens.Remove(token);
        try
        {
            await RecordAsync(session.AccountId, "email.confirmar", "permitida", ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        catch (DbUpdateException error) when (error.InnerException is MySqlException { Number: 1062 }) { return false; }
    }

    private static bool IsConfirmationAddress(string address) => MailAddress.TryCreate(address, out var mailbox)
        && string.Equals(mailbox.Address, address, StringComparison.Ordinal) && address.Contains('@');

    private Task<bool> EmailUsedAsync(Guid accountId, string address, CancellationToken ct) =>
        db.Credentials.AnyAsync(row => row.AccountId != accountId && (row.Email == address || row.Login == address), ct);
}
