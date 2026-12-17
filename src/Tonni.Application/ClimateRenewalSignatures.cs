using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateSigningInput(string? Signer, string? Email, DateOnly ExpiresOn);
public sealed record ClimateSigningRow(Guid Id, string Signer, string MaskedEmail, DateTimeOffset Created, DateOnly ExpiresOn,
    DateTimeOffset? RevokedAt, DateTimeOffset? SignedAt, int Version)
{
    public string Status => SignedAt.HasValue ? "Assinado" : RevokedAt.HasValue ? "Revogado"
        : ExpiresOn < ClimatePortal.Today ? "Expirado" : "Aguardando assinatura";
    public bool Pending => !SignedAt.HasValue && !RevokedAt.HasValue && ExpiresOn >= ClimatePortal.Today;
}
public sealed record ClimateSigningHistory(string Term, IReadOnlyList<ClimateSigningRow> Invites, bool CanCreate);
public sealed record ClimateSigningLanding(string MaskedEmail, DateOnly ExpiresOn, bool HasCode);
public sealed record ClimateSigningDocument(string Term, string Signer, string DocumentHash, DateTimeOffset? SignedAt);
public sealed record ClimateSigningVerification(string Proof, ClimateSigningDocument Document);

public sealed class ClimateRenewalSignatures(TonniDb db, Access access, AccessService audit, IDataProtectionProvider protection, Product product)
{
    public const string PublicPath = "/assinar-renovacao";
    public const string JobKind = "clima.renovacao_codigo";
    public const string ConsentText = "Li o termo de renovação apresentado, concordo com seu conteúdo e confirmo meu aceite eletrônico.";
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ProofLifetime = TimeSpan.FromMinutes(30);
    private static readonly TimeZoneInfo LocalTime = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private bool CanRead => access.Unit.Administrator && access.Unit.Can(Permission.Operations) && access.Unit.Can(Permission.Finance);
    public bool Manage => access.Unit.Can(Permission.Operations) && ClimatePermissions.CanManageFinance(access.Unit);

    public async Task<ClimateSigningHistory> HistoryAsync(Guid contract, Guid renewal, CancellationToken ct)
    {
        Require();
        var term = await LocalTerm(contract, renewal).Select(row => row.Revision).SingleOrDefaultAsync(ct);
        if (term == 0) throw new MissingRecord();
        var history = await LocalInvites(contract, renewal).OrderByDescending(row => row.Created)
            .Select(row => new ClimateSigningRow(row.Id, row.Signer, row.MaskedEmail, row.Created, row.ExpiresOn,
                row.RevokedAt, row.SignedAt, row.Version)).ToArrayAsync(ct);
        var available = Manage && !history.Any(row => row.Pending || row.SignedAt.HasValue)
            && await EligibleAsync(access.CompanyId, access.BranchId, contract, ct);
        audit.Log(renewal, "clima.assinatura_consultar");
        await db.SaveChangesAsync(ct);
        return new(TermName(term), history, available);
    }

    public async Task<string> CreateAsync(Guid contract, Guid renewal, ClimateSigningInput input, CancellationToken ct)
    {
        Require(manage: true);
        var name = CompanyService.Text(input.Signer, "Nome do signatário", 150);
        var email = CompanyService.Email(input.Email);
        var today = ClimatePortal.Today;
        if (input.ExpiresOn < today || input.ExpiresOn > today.AddDays(30))
            throw new InvalidData("Informe uma validade de hoje até 30 dias.");
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)
            || !await EligibleAsync(access.CompanyId, access.BranchId, contract, ct)) throw new MissingRecord();
        if (await LocalInvites(contract, renewal).AnyAsync(row => row.SignedAt != null || row.RevokedAt == null && row.ExpiresOn >= today, ct))
            throw new ConcurrentEdit("Este termo já tem um convite vigente ou uma assinatura registrada.");
        var pdf = await LocalTerm(contract, renewal).Select(row => row.Pdf).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var secret = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var invite = new ClimateRenewalSignature
        {
            CompanyId = access.CompanyId, BranchId = access.BranchId, ContractId = contract, RenewalId = renewal, CreatedBy = access.User.Id,
            Signer = name, MaskedEmail = email[..1] + "***@***", SecretHash = Digest(secret), DocumentHash = Digest(pdf),
            Created = DateTimeOffset.UtcNow, ExpiresOn = input.ExpiresOn
        };
        invite.Recipient = Protector("Destinatario", invite.Id).Protect(email);
        db.ClimateRenewalSignatures.Add(invite);
        audit.Log(invite.Id, "clima.assinatura_criar");
        await db.SaveChangesAsync(ct);
        return secret;
    }

    public async Task RevokeAsync(Guid contract, Guid renewal, Guid id, int version, CancellationToken ct)
    {
        Require(manage: true);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var invite = await LocalInvites(contract, renewal).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (invite.RevokedAt.HasValue) return;
        if (invite.Version != version) throw new ConcurrentEdit();
        if (invite.SignedAt.HasValue) throw new InvalidData("A assinatura já foi registrada neste termo.");
        invite.RevokedAt = DateTimeOffset.UtcNow;
        invite.ChallengeHash = null;
        invite.Version++;
        audit.Log(id, "clima.assinatura_revogar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<ClimatePortalFile> ReceiptAsync(Guid contract, Guid renewal, Guid id, CancellationToken ct)
    {
        Require();
        var pdf = await LocalInvites(contract, renewal).Where(row => row.Id == id && row.SignedAt != null)
            .Select(row => row.ReceiptPdf).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var revision = await LocalTerm(contract, renewal).Select(row => row.Revision).SingleAsync(ct);
        audit.Log(id, "clima.assinatura_comprovante");
        await db.SaveChangesAsync(ct);
        return new(pdf, ReceiptName(revision));
    }

    public Task<ClimateSigningLanding> OpenAsync(string? secret, CancellationToken ct) => PublicAsync(secret, (invite, _) =>
        Task.FromResult(Landing(invite)), ct);

    public Task<(ClimateSigningLanding Landing, string Message)> SendCodeAsync(string? secret, CancellationToken ct) =>
        PublicAsync(secret, (invite, now) =>
        {
            if (invite.Requests >= 10) return Task.FromResult((Landing(invite), "Limite de envios atingido. Fale com quem emitiu o link."));
            if (invite.ChallengeRequested > now.AddMinutes(-1))
                return Task.FromResult((Landing(invite), "Aguarde um minuto entre os pedidos de código."));
            var job = Guid.NewGuid();
            var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
            var payload = Protector("Entrega", job).Protect(code);
            invite.ChallengeJobId = job;
            invite.ChallengeHash = Protector("Codigo", job).Protect(Digest(code));
            invite.ChallengeRequested = now;
            invite.Attempts = 0;
            invite.Requests++;
            invite.Version++;
            db.Jobs.Add(new QueuedJob
            {
                Id = job, CompanyId = invite.CompanyId, BranchId = invite.BranchId, Kind = JobKind,
                Available = now, Payload = JsonSerializer.Serialize(new { invite = invite.Id, code = payload })
            });
            PublicAudit(invite, "clima.assinatura_codigo_pedir", now);
            return Task.FromResult((Landing(invite), "Envio solicitado. Consulte sua caixa de entrada e a pasta de spam."));
        }, ct);

    public Task<(ClimateSigningLanding Landing, ClimateSigningVerification? Verification)> VerifyAsync(string? secret, string? code,
        CancellationToken ct) => PublicAsync<(ClimateSigningLanding, ClimateSigningVerification?)>(secret, async (invite, now) =>
    {
        if (invite.ChallengeHash is null || invite.ChallengeJobId is not Guid job || !CodeActive(invite, now))
            return (Landing(invite), null);
        invite.Attempts++;
        invite.Version++;
        var expected = Protector("Codigo", job).Unprotect(invite.ChallengeHash);
        if (code is not { Length: 6 } || !code.All(char.IsAsciiDigit) || !FixedMatch(expected, Digest(code)))
        {
            PublicAudit(invite, "clima.assinatura_codigo_validar", now, "negado");
            return (Landing(invite), null);
        }
        invite.ChallengeHash = null;
        var proof = Protector("Prova", invite.Id).ToTimeLimitedDataProtector().Protect(job.ToString("D"), ProofLifetime);
        PublicAudit(invite, "clima.assinatura_codigo_validar", now);
        var revision = await TermQuery(invite).Select(row => row.Revision).SingleAsync(ct);
        return (Landing(invite), new(proof, Document(invite, revision)));
    }, ct);

    public Task<ClimateSigningDocument> AcceptAsync(string? secret, string? proof, bool agreed, CancellationToken ct) =>
        PublicAsync(secret, async (invite, now) =>
        {
            ValidateProof(invite, proof);
            if (!agreed) throw new InvalidData("Confirme que você leu e aceitou o termo de renovação.");
            var term = await TermQuery(invite).Select(row => new { row.Pdf, row.Revision }).SingleAsync(ct);
            if (!FixedMatch(invite.DocumentHash, Digest(term.Pdf))) throw new MissingRecord();
            if (invite.SignedAt.HasValue) return Document(invite, term.Revision);
            var local = TimeZoneInfo.ConvertTime(now, LocalTime);
            var recipient = Protector("Destinatario", invite.Id).Unprotect(invite.Recipient);
            invite.SignedAt = now;
            invite.Consent = ConsentText;
            invite.ReceiptPdf = PdfReport.Create($"Comprovante de assinatura {RecordCode.Format(term.Revision, ClimateRenewalRow.Prefix)}",
            [
                TermName(term.Revision), $"Signatário: {invite.Signer}", $"E-mail verificado: {recipient}",
                $"Data e hora: {local:dd/MM/yyyy HH:mm:ss zzz} (Brasília)", "Método: código de confirmação enviado por e-mail.",
                "Resumo SHA-256 do PDF original", invite.DocumentHash, "", ConsentText
            ]);
            invite.Version++;
            PublicAudit(invite, "clima.assinatura_registrar", now);
            return Document(invite, term.Revision);
        }, ct);

    public Task<ClimatePortalFile> DownloadAsync(string? secret, string? proof, bool receipt, CancellationToken ct) =>
        PublicAsync(secret, async (invite, now) =>
        {
            ValidateProof(invite, proof);
            if (receipt && (invite.SignedAt is null || invite.ReceiptPdf is null)) throw new MissingRecord();
            var term = await TermQuery(invite).Select(row => new { row.Revision, Pdf = receipt ? null : row.Pdf }).SingleAsync(ct);
            if (!receipt && (term.Pdf is null || !FixedMatch(invite.DocumentHash, Digest(term.Pdf)))) throw new MissingRecord();
            PublicAudit(invite, receipt ? "clima.assinatura_comprovante" : "clima.assinatura_termo", now);
            return receipt ? new ClimatePortalFile(invite.ReceiptPdf!, ReceiptName(term.Revision))
                : new ClimatePortalFile(term.Pdf!, $"renovacao-{RecordCode.Format(term.Revision, ClimateRenewalRow.Prefix)}.pdf");
        }, ct);

    public async Task<Guid?> DeliverAsync(QueuedJob job, Func<IdentityMessage, Guid, CancellationToken, Task> transport, CancellationToken ct)
    {
        EnsureProduct();
        using var json = JsonDocument.Parse(job.Payload);
        var id = json.RootElement.GetProperty("invite").GetGuid();
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) return null;
        var invite = await db.ClimateRenewalSignatures.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id
            && row.CompanyId == job.CompanyId && row.BranchId == job.BranchId && row.ChallengeJobId == job.Id, ct);
        var now = DateTimeOffset.UtcNow;
        if (invite is null || !Available(invite, now) || !CodeActive(invite, now) || invite.ChallengeHash is null
            || !await EligibleAsync(invite.CompanyId, invite.BranchId, invite.ContractId, ct)) return null;
        var code = Protector("Entrega", job.Id).Unprotect(json.RootElement.GetProperty("code").GetString()!);
        var recipient = Protector("Destinatario", invite.Id).Unprotect(invite.Recipient);
        await transport(new(recipient, "Código para assinar termo de renovação · Tonni Climatização",
            $"Seu código de confirmação é {code}. Ele vale por até 15 minutos a partir do pedido. Use-o na página em que solicitou o envio."), job.Id, ct);
        PublicAudit(invite, "clima.assinatura_codigo_enviar", now);
        await db.SaveChangesAsync(ct);
        return invite.Id;
    }

    private async Task<T> PublicAsync<T>(string? secret, Func<ClimateRenewalSignature, DateTimeOffset, Task<T>> action, CancellationToken ct)
    {
        EnsureProduct();
        if (secret is not { Length: 64 } || !secret.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f')) throw new MissingRecord();
        var hash = Digest(secret);
        var invites = db.ClimateRenewalSignatures.IgnoreQueryFilters().Where(row => row.SecretHash == hash);
        var target = await invites.Select(row => new { row.Id, row.CompanyId, row.BranchId }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await using var own = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, target.CompanyId, target.BranchId, ct)) throw new MissingRecord();
        var invite = await invites.SingleAsync(row => row.Id == target.Id && row.CompanyId == target.CompanyId && row.BranchId == target.BranchId, ct);
        var now = DateTimeOffset.UtcNow;
        if (!Available(invite, now) || !await EligibleAsync(invite.CompanyId, invite.BranchId, invite.ContractId, ct)) throw new MissingRecord();
        var result = await action(invite, now);
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
        return result;
    }

    private void ValidateProof(ClimateRenewalSignature invite, string? proof)
    {
        if (proof is not { Length: > 0 and <= 1024 }) throw new MissingRecord();
        try
        {
            var job = Protector("Prova", invite.Id).ToTimeLimitedDataProtector().Unprotect(proof);
            if (job != invite.ChallengeJobId?.ToString("D")) throw new MissingRecord();
        }
        catch (CryptographicException) { throw new MissingRecord(); }
    }

    private Task<bool> EligibleAsync(Guid company, Guid branch, Guid contract, CancellationToken ct) =>
        (from agreement in db.ClimateContracts.IgnoreQueryFilters()
         join unit in db.ClientUnits.IgnoreQueryFilters() on new { agreement.CompanyId, agreement.BranchId, Id = agreement.ClientUnitId }
             equals new { unit.CompanyId, unit.BranchId, unit.Id }
         where agreement.Id == contract && agreement.CompanyId == company && agreement.BranchId == branch && agreement.Active && unit.Active
         select agreement.Id).AnyAsync(ct);

    private IQueryable<ClimateRenewalSignature> LocalInvites(Guid contract, Guid renewal) => db.ClimateRenewalSignatures
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.ContractId == contract && row.RenewalId == renewal);
    private IQueryable<ClimateContractRenewal> LocalTerm(Guid contract, Guid renewal) => db.ClimateContractRenewals
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.ContractId == contract && row.Id == renewal);
    private IQueryable<ClimateContractRenewal> TermQuery(ClimateRenewalSignature invite) => db.ClimateContractRenewals.IgnoreQueryFilters()
        .Where(row => row.CompanyId == invite.CompanyId && row.BranchId == invite.BranchId && row.ContractId == invite.ContractId && row.Id == invite.RenewalId);

    private void PublicAudit(ClimateRenewalSignature invite, string action, DateTimeOffset now, string result = "permitido") =>
        db.Audit.Add(new Audit { CompanyId = invite.CompanyId, BranchId = invite.BranchId, EntityId = invite.Id, ActorId = Guid.Empty,
            Action = action, Result = result, Created = now });

    private IDataProtector Protector(string purpose, Guid id) => protection.CreateProtector("Tonni.Clima.Assinatura.v1", purpose, id.ToString("D"));
    private static bool Available(ClimateRenewalSignature invite, DateTimeOffset now) => invite.RevokedAt is null && invite.ExpiresOn >= ClimateAgenda.LocalDay(now);
    private static bool CodeActive(ClimateRenewalSignature invite, DateTimeOffset now) => invite.Attempts < 5 && invite.ChallengeRequested + CodeLifetime > now;
    private static ClimateSigningLanding Landing(ClimateRenewalSignature invite) => new(invite.MaskedEmail, invite.ExpiresOn,
        invite.ChallengeHash is not null && CodeActive(invite, DateTimeOffset.UtcNow));
    private static ClimateSigningDocument Document(ClimateRenewalSignature invite, int revision) =>
        new(TermName(revision), invite.Signer, invite.DocumentHash, invite.SignedAt);
    private static string TermName(int revision) => $"Termo de renovação {RecordCode.Format(revision, ClimateRenewalRow.Prefix)}";
    private static string ReceiptName(int revision) => $"assinatura-{RecordCode.Format(revision, ClimateRenewalRow.Prefix)}.pdf";
    private static string Digest(byte[] value) => Convert.ToHexStringLower(SHA256.HashData(value));
    private static string Digest(string value) => Digest(Encoding.UTF8.GetBytes(value));
    private static bool FixedMatch(string expected, string actual) => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(actual));

    private void EnsureProduct() { if (product.Slug != "climatizacao") throw new MissingRecord(); }
    private void Require(bool manage = false)
    {
        EnsureProduct();
        if (manage ? !Manage : !CanRead) throw new AccessDenied();
    }
}
