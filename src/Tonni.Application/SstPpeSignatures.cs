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

public sealed record SstPpeSigningRow(Guid Id, string MaskedEmail, DateOnly ExpiresOn, DateTimeOffset Created, DateTimeOffset? RevokedAt,
    DateTimeOffset? SignedAt, int Version)
{
    public bool Pending => SignedAt is null && RevokedAt is null && ExpiresOn >= SstPpe.Today;
    public string Status => SignedAt.HasValue ? "Assinada" : RevokedAt.HasValue ? "Revogado" : ExpiresOn < SstPpe.Today ? "Expirado" : "Aguardando assinatura";
}
public enum SstPpeSigningKind { Delivery, Kit, WorkerTerm }
public sealed record SstPpeSigningHistory(string Code, Guid Worker, string Signer, bool HasEmail, bool CanCreate, IReadOnlyList<SstPpeSigningRow> Invites)
{
    public bool CanManage { get; init; }
}
public sealed record SstPpeSigningLanding(string MaskedEmail, DateOnly ExpiresOn, bool HasCode, bool IsTerm = false);
public sealed record SstPpeSigningDocument(string Code, string Signer, string DocumentHash, DateTimeOffset? SignedAt, bool IsTerm = false, string Consent = "");
public sealed record SstPpeSigningVerification(string Proof, SstPpeSigningDocument Document);
public sealed record SstPpeSigningProtocol(Guid Id, string Code, Guid Worker, string Signer, DateTimeOffset SignedAt, string DocumentHash)
{
    public string FileName => $"Protocolo-EPI-{Code}.pdf";
}

public sealed partial class SstPpeSignatures(TonniDb db, Access access, AccessService audit, SstExamNotices contacts,
    IDataProtectionProvider protection, Product product)
{
    public const string PublicPath = "/assinar-entrega-epi";
    public const string JobKind = "sst.epi_assinatura_codigo";
    private const string ConsentReading = "Li a ficha apresentada e confirmo que recebi";
    private const string ConsentDelivery = "os equipamentos de proteção nela registrados.";
    public const string ConsentText = ConsentReading + " " + ConsentDelivery;
    public const string MaterialConsentText = ConsentReading + " os itens nela registrados.";
    public const string TermConsentText = "Li o termo apresentado e assumo o compromisso de usar e cuidar dos EPIs conforme as orientações recebidas.";
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ProofLifetime = TimeSpan.FromMinutes(30);
    private static readonly TimeZoneInfo LocalTime = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public Task<SstPpeSigningHistory> HistoryAsync(bool kit, Guid source, CancellationToken ct) =>
        HistoryAsync(kit ? SstPpeSigningKind.Kit : SstPpeSigningKind.Delivery, source, ct);

    public async Task<SstPpeSigningHistory> HistoryAsync(SstPpeSigningKind kind, Guid source, CancellationToken ct)
    {
        Require(manage: kind != SstPpeSigningKind.WorkerTerm);
        var target = await SourceAsync(kind, source, ct);
        var query = SourceInvites(kind, source);
        var invites = await query.OrderByDescending(row => row.Created)
            .Select(row => new SstPpeSigningRow(row.Id, row.MaskedEmail, row.ExpiresOn, row.Created, row.RevokedAt, row.SignedAt, row.Version))
            .Take(30).ToArrayAsync(ct);
        var canManage = access.Unit.Administrator;
        var contact = canManage ? await EligibleContactAsync(access.CompanyId, access.BranchId, target.Worker, target.Establishment, ct) : null;
        var code = kind == SstPpeSigningKind.WorkerTerm
            ? await query.OrderByDescending(row => row.TermNumber).Select(row => row.Code).FirstOrDefaultAsync(ct) ?? target.Code
            : target.Code;
        audit.Log(source, "sst.epi_assinatura_consultar");
        await db.SaveChangesAsync(ct);
        return new(code, target.Worker, target.Signer, contact != null,
            contact is not null && !invites.Any(row => row.SignedAt.HasValue || row.Pending), invites) { CanManage = canManage };
    }

    public Task<string> CreateAsync(bool kit, Guid source, DateOnly expiresOn, CancellationToken ct) =>
        CreateAsync(kit ? SstPpeSigningKind.Kit : SstPpeSigningKind.Delivery, source, expiresOn, ct);

    public async Task<string> CreateAsync(SstPpeSigningKind kind, Guid source, DateOnly expiresOn, CancellationToken ct)
    {
        Require(manage: true);
        var today = SstPpe.Today;
        if (expiresOn < today || expiresOn > today.AddDays(30)) throw new InvalidData("Informe uma validade de hoje até 30 dias.");
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var target = await SourceAsync(kind, source, ct);
        var contact = await EligibleContactAsync(access.CompanyId, access.BranchId, target.Worker, target.Establishment, ct)
            ?? throw new InvalidData("Cadastre o e-mail do trabalhador ativo para gerar o convite.");
        if (await SourceInvites(kind, source).AnyAsync(row => row.SignedAt != null || row.RevokedAt == null && row.ExpiresOn >= today, ct))
            throw new ConcurrentEdit("Este documento já tem um convite vigente ou uma assinatura registrada.");
        var email = contacts.Unprotect(contact);
        var number = kind == SstPpeSigningKind.WorkerTerm ? await NextTermNumberAsync(ct) : (ushort?)null;
        var code = number is ushort termNumber ? RecordCode.Format(termNumber, TermPrefix) : target.Code;
        var pdf = number.HasValue ? TermPdf(target.Term!, code) : SstPpe.SheetPdf(target.Rows).Content;
        var secret = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var invite = new SstPpeSignature
        {
            CompanyId = access.CompanyId, BranchId = access.BranchId, WorkerId = target.Worker, EstablishmentId = target.Establishment,
            DeliveryId = kind == SstPpeSigningKind.Delivery ? source : null, KitIssueId = kind == SstPpeSigningKind.Kit ? source : null,
            TermNumber = number, Code = code, Signer = target.Signer,
            CreatedBy = access.User.Id, MaskedEmail = email[..1] + "***@***", ContactVersion = contact.Version,
            SecretHash = Digest(secret), DocumentPdf = pdf, DocumentHash = Digest(pdf), Created = DateTimeOffset.UtcNow, ExpiresOn = expiresOn,
            Consent = number.HasValue ? TermConsentText : target.Rows.Any(row => !row.IsPpe) ? MaterialConsentText : ConsentText
        };
        db.SstPpeSignatures.Add(invite);
        audit.Log(invite.Id, "sst.epi_assinatura_criar");
        await db.SaveChangesAsync(ct);
        return secret;
    }

    public Task RevokeAsync(bool kit, Guid source, Guid id, int version, CancellationToken ct) =>
        RevokeAsync(kit ? SstPpeSigningKind.Kit : SstPpeSigningKind.Delivery, source, id, version, ct);

    public async Task RevokeAsync(SstPpeSigningKind kind, Guid source, Guid id, int version, CancellationToken ct)
    {
        Require(manage: true);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var invite = await SourceInvites(kind, source).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (invite.RevokedAt.HasValue) return;
        if (invite.Version != version) throw new ConcurrentEdit();
        if (invite.SignedAt.HasValue) throw new InvalidData("A assinatura já foi registrada nesta ficha.");
        invite.RevokedAt = DateTimeOffset.UtcNow;
        invite.ChallengeHash = null;
        invite.Version++;
        audit.Log(id, "sst.epi_assinatura_revogar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<SstPpeSigningProtocol>> SignedAsync(Guid? worker, int page, CancellationToken ct)
    {
        Require();
        var signed = LocalInvites().AsNoTracking().Where(row => row.SignedAt != null && row.TermNumber == null);
        if (worker.HasValue) signed = signed.Where(row => row.WorkerId == worker);
        var rows = await Protocols(signed).Skip((Math.Clamp(page, 1, 10000) - 1) * SstPpe.PageSize).Take(SstPpe.PageSize).ToArrayAsync(ct);
        audit.Log(worker ?? access.BranchId, "sst.epi_assinatura_listar");
        await db.SaveChangesAsync(ct);
        return rows;
    }

    public async Task<SstPreventionFile> ReceiptAsync(Guid signature, CancellationToken ct)
    {
        Require();
        var row = await LocalInvites().AsNoTracking().Where(row => row.Id == signature && row.SignedAt != null)
            .Select(row => new { row.ReceiptPdf, row.Code }).SingleOrDefaultAsync(ct);
        if (row?.ReceiptPdf is not byte[] pdf) throw new MissingRecord();
        audit.Log(signature, "sst.epi_assinatura_comprovante");
        await db.SaveChangesAsync(ct);
        return new(pdf, ReceiptName(row.Code));
    }

    internal async Task<SstPpeSigningProtocol[]> SheetProtocolsAsync(IReadOnlyList<SstPpeDelivery> deliveries, bool? isPpe, CancellationToken ct)
    {
        Require();
        if (deliveries.Count == 0) return [];
        var individual = deliveries.Where(row => !row.KitIssueId.HasValue).Select(row => row.Id).ToArray();
        var kits = deliveries.Where(row => row.KitIssueId.HasValue).Select(row => row.KitIssueId!.Value).Distinct().ToArray();
        if (isPpe is bool category && kits.Length > 0)
        {
            var mixed = await db.SstPpeDeliveries.AsNoTracking().Where(row => row.CompanyId == access.CompanyId
                && row.BranchId == access.BranchId && row.KitIssueId.HasValue && kits.Contains(row.KitIssueId.Value) && row.IsPpe != category)
                .Select(row => row.KitIssueId!.Value).Distinct().ToArrayAsync(ct);
            kits = kits.Except(mixed).ToArray();
        }
        return await Protocols(LocalInvites().AsNoTracking().Where(row => row.SignedAt != null &&
            (row.DeliveryId.HasValue && individual.Contains(row.DeliveryId.Value) || row.KitIssueId.HasValue && kits.Contains(row.KitIssueId.Value))))
            .Take(1001).ToArrayAsync(ct);
    }

    public Task<SstPpeSigningLanding> OpenAsync(string? secret, CancellationToken ct) => PublicAsync(secret, (invite, _, now) =>
        Task.FromResult(Landing(invite, now)), ct);

    public Task<(SstPpeSigningLanding Landing, string Message)> SendCodeAsync(string? secret, CancellationToken ct) =>
        PublicAsync(secret, (invite, _, now) =>
        {
            if (invite.Requests >= 10) return Task.FromResult((Landing(invite, now), "Limite de envios atingido. Fale com quem emitiu o convite."));
            if (invite.ChallengeRequested > now.AddMinutes(-1))
                return Task.FromResult((Landing(invite, now), "Aguarde um minuto entre os pedidos de código."));
            var job = Guid.NewGuid();
            var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
            invite.ChallengeJobId = job;
            invite.ChallengeHash = Protector("Codigo", job).Protect(Digest(code));
            invite.ChallengeRequested = now;
            invite.Attempts = 0;
            invite.Requests++;
            invite.Version++;
            db.Jobs.Add(new QueuedJob
            {
                Id = job, CompanyId = invite.CompanyId, BranchId = invite.BranchId, Kind = JobKind, Available = now,
                Payload = JsonSerializer.Serialize(new { invite = invite.Id, code = Protector("Entrega", job).Protect(code) })
            });
            PublicAudit(invite, "sst.epi_assinatura_codigo_pedir", now);
            return Task.FromResult((Landing(invite, now), "Envio solicitado. Consulte a caixa de entrada e a pasta de spam."));
        }, ct);

    public Task<(SstPpeSigningLanding Landing, SstPpeSigningVerification? Verification)> VerifyAsync(string? secret, string? code, CancellationToken ct) =>
        PublicAsync<(SstPpeSigningLanding, SstPpeSigningVerification?)>(secret, (invite, _, now) =>
        {
            if (invite.ChallengeHash is null || invite.ChallengeJobId is not Guid job || !CodeActive(invite, now))
                return Task.FromResult<(SstPpeSigningLanding, SstPpeSigningVerification?)>((Landing(invite, now), null));
            invite.Attempts++;
            invite.Version++;
            var expected = Protector("Codigo", job).Unprotect(invite.ChallengeHash);
            if (code is not { Length: 6 } || !code.All(char.IsAsciiDigit) || !FixedMatch(expected, Digest(code)))
            {
                PublicAudit(invite, "sst.epi_assinatura_codigo_validar", now, "negado");
                return Task.FromResult<(SstPpeSigningLanding, SstPpeSigningVerification?)>((Landing(invite, now), null));
            }
            invite.ChallengeHash = null;
            var proof = Protector("Prova", invite.Id).ToTimeLimitedDataProtector().Protect(job.ToString("D"), ProofLifetime);
            PublicAudit(invite, "sst.epi_assinatura_codigo_validar", now);
            return Task.FromResult<(SstPpeSigningLanding, SstPpeSigningVerification?)>((Landing(invite, now), new(proof, Document(invite))));
        }, ct);

    public Task<SstPpeSigningDocument> AcceptAsync(string? secret, string? proof, bool agreed, CancellationToken ct) =>
        PublicAsync(secret, (invite, contact, now) =>
        {
            ValidateProof(invite, proof);
            if (!agreed) throw new InvalidData("Confirme que leu e concorda com o documento para assinar.");
            if (!FixedMatch(invite.DocumentHash, Digest(invite.DocumentPdf))) throw new MissingRecord();
            if (invite.SignedAt.HasValue) return Task.FromResult(Document(invite));
            var local = TimeZoneInfo.ConvertTime(now, LocalTime);
            invite.SignedAt = now;
            invite.VerifiedEmail = Protector("Destinatario", invite.Id).Protect(contacts.Unprotect(contact));
            var term = invite.TermNumber.HasValue;
            invite.Consent = PresentedConsent(invite);
            invite.ReceiptPdf = PdfReport.Create($"Protocolo de assinatura de EPI {invite.Code}",
            [
                $"{(term ? "Termo de responsabilidade" : "Ficha de entrega")} {invite.Code}", $"Trabalhador: {invite.Signer}", $"E-mail verificado: {invite.MaskedEmail}",
                $"Data e hora: {local:dd/MM/yyyy HH:mm:ss zzz} (Brasília)", "Método: código de confirmação por e-mail.",
                "Resumo SHA-256 do documento original", invite.DocumentHash, "",
                term ? "Li o termo apresentado e assumo o compromisso de usar" : ConsentReading,
                term ? "e cuidar dos EPIs conforme as orientações recebidas." :
                    invite.Consent == MaterialConsentText ? "os itens nela registrados." : ConsentDelivery, "",
                "O documento original está anexado a este PDF."
            ], [new(OriginalName(invite), invite.DocumentPdf)]);
            invite.Version++;
            PublicAudit(invite, "sst.epi_assinatura_registrar", now);
            return Task.FromResult(Document(invite));
        }, ct);

    public Task<SstPreventionFile> DownloadAsync(string? secret, string? proof, bool receipt, CancellationToken ct) =>
        PublicAsync(secret, (invite, _, now) =>
        {
            ValidateProof(invite, proof);
            if (receipt && (invite.SignedAt is null || invite.ReceiptPdf is null)
                || !receipt && !FixedMatch(invite.DocumentHash, Digest(invite.DocumentPdf))) throw new MissingRecord();
            PublicAudit(invite, receipt ? "sst.epi_assinatura_comprovante" : "sst.epi_assinatura_ficha", now);
            return Task.FromResult(receipt ? new SstPreventionFile(invite.ReceiptPdf!, ReceiptName(invite.Code))
                : new SstPreventionFile(invite.DocumentPdf, OriginalName(invite)));
        }, ct);

    public async Task<Guid?> DeliverAsync(QueuedJob job, Func<IdentityMessage, Guid, CancellationToken, Task> transport, CancellationToken ct)
    {
        EnsureProduct();
        using var json = JsonDocument.Parse(job.Payload);
        var id = json.RootElement.GetProperty("invite").GetGuid();
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) return null;
        var invite = await db.SstPpeSignatures.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id
            && row.CompanyId == job.CompanyId && row.BranchId == job.BranchId && row.ChallengeJobId == job.Id, ct);
        var now = DateTimeOffset.UtcNow;
        if (invite is null || !Available(invite, now) || !CodeActive(invite, now) || invite.ChallengeHash is null) return null;
        var contact = await CurrentContactAsync(invite, ct);
        if (contact is null) return null;
        var code = Protector("Entrega", job.Id).Unprotect(json.RootElement.GetProperty("code").GetString()!);
        var subject = invite.TermNumber.HasValue ? "Código para assinar termo de EPI · Tonni SST" : "Código para confirmar entrega de EPI · Tonni SST";
        await transport(new(contacts.Unprotect(contact), subject,
            $"Seu código de confirmação é {code}. Ele vale por até 15 minutos. Use-o na página em que solicitou o envio."), job.Id, ct);
        PublicAudit(invite, "sst.epi_assinatura_codigo_enviar", now);
        await db.SaveChangesAsync(ct);
        return invite.Id;
    }

    private async Task<T> PublicAsync<T>(string? secret, Func<SstPpeSignature, SstExamContact, DateTimeOffset, Task<T>> action, CancellationToken ct)
    {
        EnsureProduct();
        if (secret is not { Length: 64 } || !secret.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f')) throw new MissingRecord();
        var hash = Digest(secret);
        var invites = db.SstPpeSignatures.IgnoreQueryFilters().Where(row => row.SecretHash == hash);
        var target = await invites.Select(row => new { row.Id, row.CompanyId, row.BranchId }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await using var own = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, target.CompanyId, target.BranchId, ct)) throw new MissingRecord();
        var invite = await invites.SingleAsync(row => row.Id == target.Id && row.CompanyId == target.CompanyId && row.BranchId == target.BranchId, ct);
        var now = DateTimeOffset.UtcNow;
        if (!Available(invite, now)) throw new MissingRecord();
        var contact = await CurrentContactAsync(invite, ct) ?? throw new MissingRecord();
        var result = await action(invite, contact, now);
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
        return result;
    }

    private async Task<SstExamContact?> CurrentContactAsync(SstPpeSignature invite, CancellationToken ct)
    {
        var current = await EligibleContactAsync(invite.CompanyId, invite.BranchId, invite.WorkerId, invite.EstablishmentId, ct);
        return current?.Version == invite.ContactVersion ? current : null;
    }

    private Task<SstExamContact?> EligibleContactAsync(Guid company, Guid branch, Guid worker, Guid establishment, CancellationToken ct) =>
        db.SstExamContacts.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(contact => contact.CompanyId == company && contact.BranchId == branch
            && contact.WorkerId == worker && contact.EstablishmentId == establishment && contact.Enabled
            && db.Catalog.IgnoreQueryFilters().Any(row => row.CompanyId == company && row.BranchId == branch && row.Id == worker && row.Active)
            && db.SstEstablishments.IgnoreQueryFilters().Any(row => row.CompanyId == company && row.BranchId == branch && row.Id == establishment && row.Active), ct);

    private sealed record Source(string Code, Guid Worker, Guid Establishment, string Signer, IReadOnlyList<SstPpeDelivery> Rows, WorkerTerm? Term = null);
    private async Task<Source> SourceAsync(SstPpeSigningKind kind, Guid id, CancellationToken ct)
    {
        var company = access.CompanyId;
        var branch = access.BranchId;
        if (kind == SstPpeSigningKind.WorkerTerm)
        {
            var worker = await WorkerTermAsync(id, ct);
            return new(worker.Registration, id, worker.Establishment, worker.Name, [], worker);
        }
        var deliveries = db.SstPpeDeliveries.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && row.ConfirmedAt != null);
        if (kind == SstPpeSigningKind.Delivery)
        {
            var row = await deliveries.SingleOrDefaultAsync(row => row.Id == id && row.KitIssueId == null, ct) ?? throw new MissingRecord();
            return new(RecordCode.Format(row.Number, SstPpe.DeliveryPrefix), row.WorkerId, row.EstablishmentId, row.Worker, [row]);
        }
        var issue = await db.SstPpeKitIssues.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == company
            && row.BranchId == branch && row.Id == id, ct) ?? throw new MissingRecord();
        var items = await deliveries.Where(row => row.KitIssueId == id && row.WorkerId == issue.WorkerId && row.EstablishmentId == issue.EstablishmentId)
            .OrderBy(row => row.Number).ToArrayAsync(ct);
        if (items.Length == 0) throw new MissingRecord();
        return new(RecordCode.Format(issue.Number, SstPpe.KitIssuePrefix), issue.WorkerId, issue.EstablishmentId, items[0].Worker, items);
    }

    private IQueryable<SstPpeSignature> LocalInvites() => db.SstPpeSignatures.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<SstPpeSignature> SourceInvites(SstPpeSigningKind kind, Guid id) => kind switch
    {
        SstPpeSigningKind.Delivery => LocalInvites().Where(row => row.DeliveryId == id),
        SstPpeSigningKind.Kit => LocalInvites().Where(row => row.KitIssueId == id),
        SstPpeSigningKind.WorkerTerm => LocalInvites().Where(row => row.WorkerId == id && row.TermNumber != null),
        _ => throw new MissingRecord()
    };
    private static IQueryable<SstPpeSigningProtocol> Protocols(IQueryable<SstPpeSignature> query) => query.OrderByDescending(row => row.SignedAt).ThenBy(row => row.Id)
        .Select(row => new SstPpeSigningProtocol(row.Id, row.Code, row.WorkerId, row.Signer, row.SignedAt!.Value, row.DocumentHash));

    private void ValidateProof(SstPpeSignature invite, string? proof)
    {
        if (proof is not { Length: > 0 and <= 1024 }) throw new MissingRecord();
        try
        {
            var job = Protector("Prova", invite.Id).ToTimeLimitedDataProtector().Unprotect(proof);
            if (job != invite.ChallengeJobId?.ToString("D")) throw new MissingRecord();
        }
        catch (CryptographicException) { throw new MissingRecord(); }
    }

    private void PublicAudit(SstPpeSignature invite, string action, DateTimeOffset now, string result = "permitido") =>
        db.Audit.Add(new Audit { CompanyId = invite.CompanyId, BranchId = invite.BranchId, EntityId = invite.Id, ActorId = Guid.Empty,
            Action = action, Result = result, Created = now });
    private void EnsureProduct() { if (product.Slug != "sst") throw new MissingRecord(); }
    private void Require(bool manage = false)
    {
        EnsureProduct();
        access.Require(Permission.Operations);
        access.Require(Permission.Reports);
        if (manage) access.RequireAdmin();
    }
    private IDataProtector Protector(string purpose, Guid id) => protection.CreateProtector("Tonni.Sst.Epi.Assinatura.v1", purpose, id.ToString("D"));
    private static bool Available(SstPpeSignature invite, DateTimeOffset now) => invite.RevokedAt is null
        && invite.ExpiresOn >= DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, LocalTime).DateTime);
    private static bool CodeActive(SstPpeSignature invite, DateTimeOffset now) => invite.Attempts < 5 && invite.ChallengeRequested + CodeLifetime > now;
    private static SstPpeSigningLanding Landing(SstPpeSignature invite, DateTimeOffset now) => new(invite.MaskedEmail, invite.ExpiresOn,
        invite.ChallengeHash is not null && CodeActive(invite, now), invite.TermNumber.HasValue);
    private static SstPpeSigningDocument Document(SstPpeSignature invite) => new(invite.Code, invite.Signer, invite.DocumentHash, invite.SignedAt,
        invite.TermNumber.HasValue, PresentedConsent(invite));
    private static string PresentedConsent(SstPpeSignature invite) =>
        invite.Consent ?? (invite.TermNumber.HasValue ? TermConsentText : ConsentText);
    private static string OriginalName(SstPpeSignature invite) => $"{(invite.TermNumber.HasValue ? "Termo" : "Ficha")}-EPI-{invite.Code}.pdf";
    private static string ReceiptName(string code) => $"Protocolo-EPI-{code}.pdf";
    private static string Digest(byte[] value) => Convert.ToHexStringLower(SHA256.HashData(value));
    private static string Digest(string value) => Digest(Encoding.UTF8.GetBytes(value));
    private static bool FixedMatch(string expected, string actual) => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(actual));
}
