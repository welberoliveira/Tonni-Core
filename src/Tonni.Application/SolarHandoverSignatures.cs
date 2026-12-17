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

public sealed record SolarSigningInput(string? Signer, string? Email, DateOnly ExpiresOn);
public sealed record SolarSigningRow(Guid Id, string Signer, string MaskedEmail, DateTimeOffset Created, DateOnly ExpiresOn,
    DateTimeOffset? RevokedAt, DateTimeOffset? SignedAt, int Version)
{
    public bool Pending => !SignedAt.HasValue && !RevokedAt.HasValue && ExpiresOn >= SolarHandoverSignatures.Today;
    public string Status => SignedAt.HasValue ? "Assinado" : RevokedAt.HasValue ? "Revogado"
        : ExpiresOn < SolarHandoverSignatures.Today ? "Expirado" : "Aguardando assinatura";
}
public sealed record SolarSigningHistory(string Code, bool Enabled, bool HasPdf, bool CanCreate, IReadOnlyList<SolarSigningRow> Invites);
public sealed record SolarSigningLanding(string MaskedEmail, DateOnly ExpiresOn, bool HasCode);
public sealed record SolarSigningDocument(string Code, string Signer, string DocumentHash, DateTimeOffset? SignedAt);
public sealed record SolarSigningVerification(string Proof, SolarSigningDocument Document);

public sealed class SolarHandoverSignatures(TonniDb db, Access access, AccessService audit, IDataProtectionProvider protection, Product product)
{
    public const string PublicPath = "/assinar-termo";
    public const string JobKind = "solar.termo_codigo";
    public const string ConsentText = "Li o termo de entrega técnica, concordo com seu conteúdo e confirmo meu aceite eletrônico.";
    public static DateOnly Today => SolarEngineering.Today;
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ProofLifetime = TimeSpan.FromMinutes(30);
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private sealed class TermSource
    {
        public Guid Handover { get; init; }
        public Guid Order { get; init; }
        public Guid Document { get; init; }
        public string? TermCode { get; init; }
        public ushort Number { get; init; }
        public string Code => TermCode ?? SolarEngineering.DeliveryCode(Number);
        public bool Eligible { get; init; }
    }

    private IQueryable<TermSource> Sources(Guid company, Guid branch) =>
        from handover in db.SolarHandovers.IgnoreQueryFilters().AsNoTracking()
        join order in db.Orders.IgnoreQueryFilters().AsNoTracking() on new { handover.CompanyId, handover.BranchId, Id = handover.OrderId }
            equals new { order.CompanyId, order.BranchId, order.Id }
        join client in db.ClientUnits.IgnoreQueryFilters().AsNoTracking() on new { order.CompanyId, order.BranchId, Id = order.ClientUnitId }
            equals new { client.CompanyId, client.BranchId, client.Id }
        join file in db.IssuedStageDocuments.IgnoreQueryFilters().AsNoTracking()
            on new { handover.CompanyId, handover.BranchId, handover.OrderId, Event = handover.RegisteredEventId }
            equals new { file.CompanyId, file.BranchId, file.OrderId, Event = (Guid?)file.EventId }
        where handover.CompanyId == company && handover.BranchId == branch && file.Kind == SolarEngineering.HandoverTermKind
        select new TermSource
        {
            Handover = handover.Id, Order = order.Id, Document = file.Id, TermCode = handover.TermCode, Number = handover.Number,
            Eligible = handover.Active && !order.Archived && client.Active
        };

    private IQueryable<SolarTermSignature> Invites(Guid document) =>
        db.SolarTermSignatures.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.DocumentId == document);

    public async Task<SolarSigningHistory> HistoryAsync(Guid id, CancellationToken ct)
    {
        Require();
        var record = await db.SolarHandovers.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.Id == id)
            .Select(row => new { row.TermCode, row.Number }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var source = await SourceAsync(id, ct);
        var enabled = await EnabledAsync(access.CompanyId, access.BranchId, ct);
        SolarSigningRow[] invites = source is null ? [] : await Invites(source.Document).AsNoTracking().OrderByDescending(row => row.Created)
            .Select(row => new SolarSigningRow(row.Id, row.Signer, row.MaskedEmail, row.Created, row.ExpiresOn, row.RevokedAt, row.SignedAt, row.Version))
            .ToArrayAsync(ct);
        audit.Log(id, "solar.termo_assinatura_consultar");
        await db.SaveChangesAsync(ct);
        return new(record.TermCode ?? SolarEngineering.DeliveryCode(record.Number), enabled, source is not null, enabled && source?.Eligible == true, invites);
    }

    public async Task<Guid> CreateAsync(Guid id, SolarSigningInput input, CancellationToken ct)
    {
        Require();
        var name = CompanyService.Text(input.Signer, "Nome do signatário", 150);
        var email = CompanyService.Email(input.Email);
        if (input.ExpiresOn < Today || input.ExpiresOn > Today.AddDays(30))
            throw new InvalidData("Informe uma validade de hoje até 30 dias.");
        await LockAsync(ct);
        var source = await SourceAsync(id, ct);
        if (source is not { Eligible: true } || !await EnabledAsync(access.CompanyId, access.BranchId, ct))
            throw new InvalidData("Habilite a assinatura na filial e emita o PDF do termo antes de criar o convite.");

        var existing = await Invites(source.Document).AsNoTracking().Where(row => row.RevokedAt == null
            && (row.SignedAt != null || row.ExpiresOn >= Today))
            .Select(row => new { row.Id, row.Recipient, row.Signer, row.ExpiresOn, row.SignedAt }).ToArrayAsync(ct);
        foreach (var row in existing)
        {
            if (Protector("Destinatario", row.Id).Unprotect(row.Recipient) != email) continue;
            if (row.SignedAt is null && row.Signer == name && row.ExpiresOn == input.ExpiresOn) return row.Id;
            throw new ConcurrentEdit("Este e-mail já tem um convite ativo ou uma assinatura registrada para o termo.");
        }

        var now = DateTimeOffset.UtcNow;
        var code = DocumentShareTokens.Create();
        var pdf = await PdfAsync(access.CompanyId, access.BranchId, source, ct);
        var invite = new SolarTermSignature
        {
            CompanyId = access.CompanyId, BranchId = access.BranchId, OrderId = source.Order, DocumentId = source.Document,
            CreatedBy = access.User.Id, Signer = name, MaskedEmail = $"{email[0]}***@***", SecretHash = DocumentShareTokens.Hash(code),
            DocumentHash = Fingerprint(pdf), Created = now, ExpiresOn = input.ExpiresOn
        };
        invite.Recipient = Protector("Destinatario", invite.Id).Protect(email);
        invite.ShareSecret = Protector("Convite", invite.Id).Protect(code);
        db.SolarTermSignatures.Add(invite);
        audit.Log(invite.Id, "solar.termo_assinatura_criar");
        await db.SaveChangesAsync(ct);
        return invite.Id;
    }

    public async Task<string> ShareCodeAsync(Guid handover, Guid id, CancellationToken ct)
    {
        Require();
        var source = await SourceAsync(handover, ct);
        if (source is not { Eligible: true } || !await EnabledAsync(access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var secret = await Invites(source.Document).AsNoTracking().Where(row => row.Id == id && row.RevokedAt == null
            && row.SignedAt == null && row.ExpiresOn >= Today).Select(row => row.ShareSecret).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        audit.Log(id, "solar.termo_assinatura_link");
        await db.SaveChangesAsync(ct);
        return Protector("Convite", id).Unprotect(secret);
    }

    public async Task RevokeAsync(Guid handover, Guid id, int version, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var source = await SourceAsync(handover, ct) ?? throw new MissingRecord();
        var invite = await Invites(source.Document).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (invite.RevokedAt.HasValue) return;
        if (invite.Version != version) throw new ConcurrentEdit();
        if (invite.SignedAt.HasValue) throw new InvalidData("A assinatura já foi registrada neste termo.");
        invite.RevokedAt = DateTimeOffset.UtcNow;
        invite.ChallengeHash = null;
        invite.ShareSecret = null;
        invite.Version++;
        audit.Log(id, "solar.termo_assinatura_revogar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<SolarFile> ReceiptAsync(Guid handover, Guid id, CancellationToken ct)
    {
        Require();
        var source = await SourceAsync(handover, ct) ?? throw new MissingRecord();
        var pdf = await Invites(source.Document).AsNoTracking().Where(row => row.Id == id && row.SignedAt != null)
            .Select(row => row.ReceiptPdf).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        audit.Log(id, "solar.termo_assinatura_comprovante");
        await db.SaveChangesAsync(ct);
        return new(ReceiptName(source), "application/pdf", pdf);
    }

    public Task<SolarSigningLanding> OpenAsync(string? secret, CancellationToken ct) =>
        PublicAsync(secret, (invite, _, now) => Task.FromResult(Landing(invite, now)), ct);

    public Task<(SolarSigningLanding Landing, string Notice)> SendCodeAsync(string? secret, CancellationToken ct) =>
        PublicAsync(secret, (invite, _, now) =>
        {
            if (invite.Requests >= 10) return Task.FromResult((Landing(invite, now), "Limite de envios atingido. Fale com quem emitiu o convite."));
            if (invite.ChallengeRequested > now.AddMinutes(-1))
                return Task.FromResult((Landing(invite, now), "Aguarde um minuto entre os pedidos de código."));
            var job = Guid.NewGuid();
            var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
            invite.ChallengeJobId = job;
            invite.ChallengeRequested = now;
            invite.ChallengeHash = Protector("Codigo", job).Protect(DocumentShareTokens.Hash(code));
            invite.Attempts = 0;
            invite.Requests++;
            invite.Version++;
            db.Jobs.Add(new QueuedJob
            {
                Id = job, CompanyId = invite.CompanyId, BranchId = invite.BranchId, Kind = JobKind, Available = now,
                Payload = JsonSerializer.Serialize(new { invite = invite.Id, code = Protector("Entrega", job).Protect(code) })
            });
            PublicAudit(invite, "solar.termo_codigo_pedir", now);
            return Task.FromResult((Landing(invite, now), "Envio solicitado. Consulte a caixa de entrada e a pasta de spam."));
        }, ct);

    public Task<(SolarSigningLanding Landing, SolarSigningVerification? Verification)> VerifyAsync(string? secret, string? code, CancellationToken ct) =>
        PublicAsync<(SolarSigningLanding, SolarSigningVerification?)>(secret, (invite, source, now) =>
        {
            if (invite.ChallengeHash is null || invite.ChallengeJobId is not Guid job || !CodeActive(invite, now))
                return Task.FromResult<(SolarSigningLanding, SolarSigningVerification?)>((Landing(invite, now), null));
            invite.Attempts++;
            invite.Version++;
            var expected = Protector("Codigo", job).Unprotect(invite.ChallengeHash);
            if (code is not { Length: 6 } || !code.All(char.IsAsciiDigit) || !Matches(expected, DocumentShareTokens.Hash(code)))
            {
                PublicAudit(invite, "solar.termo_codigo_validar", now, "restrito");
                return Task.FromResult<(SolarSigningLanding, SolarSigningVerification?)>((Landing(invite, now), null));
            }
            invite.ChallengeHash = null;
            var proof = Protector("Prova", invite.Id).ToTimeLimitedDataProtector().Protect(job.ToString("D"), ProofLifetime);
            PublicAudit(invite, "solar.termo_codigo_validar", now);
            return Task.FromResult<(SolarSigningLanding, SolarSigningVerification?)>((Landing(invite, now), new(proof, Document(invite, source))));
        }, ct);

    public Task<SolarSigningDocument> ReadVerifiedAsync(string? secret, string? proof, CancellationToken ct) =>
        PublicAsync(secret, (invite, source, _) =>
        {
            VerifyProof(invite, proof);
            return Task.FromResult(Document(invite, source));
        }, ct);

    public Task<SolarSigningDocument> AcceptAsync(string? secret, string? proof, bool agreed, CancellationToken ct) =>
        PublicAsync(secret, async (invite, source, now) =>
        {
            VerifyProof(invite, proof);
            if (!agreed) throw new InvalidData("Confirme que você leu e aceitou o termo de entrega.");
            await OriginalAsync(invite, source, ct);
            if (invite.SignedAt.HasValue) return Document(invite, source);

            var email = Protector("Destinatario", invite.Id).Unprotect(invite.Recipient);
            var local = TimeZoneInfo.ConvertTime(now, SaoPaulo);
            invite.SignedAt = now;
            invite.Consent = ConsentText;
            invite.ReceiptPdf = PdfReport.Create("Comprovante de assinatura " + source.Code,
            [
                $"Termo de entrega {source.Code}", $"Signatário: {invite.Signer}", $"E-mail verificado: {email}",
                $"Data e hora: {local:dd/MM/yyyy HH:mm:ss zzz} (Brasília)", "Confirmação por código enviado por e-mail.",
                "Resumo SHA-256 do PDF original", invite.DocumentHash, "", ConsentText
            ]);
            invite.ShareSecret = null;
            invite.Version++;
            PublicAudit(invite, "solar.termo_assinatura_registrar", now);
            return Document(invite, source);
        }, ct);

    public Task<SolarFile> DownloadAsync(string? secret, string? proof, bool receipt, CancellationToken ct) =>
        PublicAsync(secret, async (invite, source, now) =>
        {
            VerifyProof(invite, proof);
            if (receipt && (invite.SignedAt is null || invite.ReceiptPdf is null)) throw new MissingRecord();
            var content = receipt ? invite.ReceiptPdf! : await OriginalAsync(invite, source, ct);
            PublicAudit(invite, receipt ? "solar.termo_assinatura_comprovante_publico" : "solar.termo_assinatura_pdf", now);
            return new SolarFile(receipt ? ReceiptName(source) : source.Code + "-termo.pdf", "application/pdf", content);
        }, ct);

    public async Task<Guid?> DeliverAsync(QueuedJob job, Func<IdentityMessage, Guid, CancellationToken, Task> transport, CancellationToken ct)
    {
        EnsureProduct();
        using var payload = JsonDocument.Parse(job.Payload);
        var id = payload.RootElement.GetProperty("invite").GetGuid();
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) return null;
        var invite = await db.SolarTermSignatures.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id
            && row.CompanyId == job.CompanyId && row.BranchId == job.BranchId && row.ChallengeJobId == job.Id, ct);
        var now = DateTimeOffset.UtcNow;
        if (invite is null || !Available(invite) || !CodeActive(invite, now) || invite.ChallengeHash is null
            || !await EnabledAsync(invite.CompanyId, invite.BranchId, ct)
            || !await Sources(invite.CompanyId, invite.BranchId).AnyAsync(row => row.Document == invite.DocumentId && row.Eligible, ct)) return null;

        var code = Protector("Entrega", job.Id).Unprotect(payload.RootElement.GetProperty("code").GetString()!);
        var email = Protector("Destinatario", invite.Id).Unprotect(invite.Recipient);
        await transport(new(email, "Código para assinar termo de entrega · Tonni Energia Solar",
            $"Seu código de confirmação é {code}. Ele vale por 15 minutos a partir do pedido."), job.Id, ct);
        PublicAudit(invite, "solar.termo_codigo_enviar", now);
        await db.SaveChangesAsync(ct);
        return invite.Id;
    }

    private async Task<T> PublicAsync<T>(string? secret, Func<SolarTermSignature, TermSource, DateTimeOffset, Task<T>> action, CancellationToken ct)
    {
        EnsureProduct();
        if (!DocumentShareTokens.IsCode(secret)) throw new MissingRecord();
        var key = DocumentShareTokens.Hash(secret!);
        var invites = db.SolarTermSignatures.IgnoreQueryFilters().Where(row => row.SecretHash == key);
        var target = await invites.Select(row => new { row.Id, row.CompanyId, row.BranchId }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, target.CompanyId, target.BranchId, ct)) throw new MissingRecord();
        var invite = await invites.SingleOrDefaultAsync(row => row.Id == target.Id && row.CompanyId == target.CompanyId && row.BranchId == target.BranchId, ct)
            ?? throw new MissingRecord();
        if (!Available(invite) || !await EnabledAsync(invite.CompanyId, invite.BranchId, ct)) throw new MissingRecord();
        var source = await Sources(invite.CompanyId, invite.BranchId).SingleOrDefaultAsync(row => row.Order == invite.OrderId
            && row.Document == invite.DocumentId && row.Eligible, ct) ?? throw new MissingRecord();
        var result = await action(invite, source, DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return result;
    }

    private Task<TermSource?> SourceAsync(Guid id, CancellationToken ct) =>
        Sources(access.CompanyId, access.BranchId).SingleOrDefaultAsync(row => row.Handover == id, ct);

    private async Task<bool> EnabledAsync(Guid company, Guid branch, CancellationToken ct)
    {
        var json = await db.Branches.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == company && row.Id == branch && row.Active)
            .Select(row => row.SolarHandoverTermJson).SingleOrDefaultAsync(ct);
        return SolarEngineering.ParseHandoverTermSettings(json)?.ElectronicSignature == true;
    }

    private async Task<byte[]> PdfAsync(Guid company, Guid branch, TermSource source, CancellationToken ct) =>
        await db.IssuedStageDocuments.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch
            && row.OrderId == source.Order && row.Id == source.Document && row.Kind == SolarEngineering.HandoverTermKind)
            .Select(row => row.Content).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();

    private async Task<byte[]> OriginalAsync(SolarTermSignature invite, TermSource source, CancellationToken ct)
    {
        var pdf = await PdfAsync(invite.CompanyId, invite.BranchId, source, ct);
        if (!Matches(invite.DocumentHash, Fingerprint(pdf))) throw new MissingRecord();
        return pdf;
    }

    private void VerifyProof(SolarTermSignature invite, string? proof)
    {
        if (proof is not { Length: > 0 and <= 1024 }) throw new MissingRecord();
        try
        {
            var job = Protector("Prova", invite.Id).ToTimeLimitedDataProtector().Unprotect(proof);
            if (job != invite.ChallengeJobId?.ToString("D")) throw new MissingRecord();
        }
        catch (CryptographicException) { throw new MissingRecord(); }
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private void EnsureProduct() { if (product.Slug != "energia-solar") throw new MissingRecord(); }
    private void Require() { EnsureProduct(); access.RequireAdmin(); access.Require(Permission.Operations); }
    private IDataProtector Protector(string purpose, Guid id) => protection.CreateProtector("Tonni.Solar.Termo.Assinatura.v1", purpose, id.ToString("D"));
    private static string Fingerprint(byte[] pdf) => Convert.ToHexStringLower(SHA256.HashData(pdf));
    private static bool Matches(string first, string second) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(first), Encoding.ASCII.GetBytes(second));
    private static bool Available(SolarTermSignature row) => row.RevokedAt is null && row.ExpiresOn >= Today;
    private static bool CodeActive(SolarTermSignature row, DateTimeOffset now) => row.Attempts < 5 && row.ChallengeRequested + CodeLifetime > now;
    private static SolarSigningLanding Landing(SolarTermSignature row, DateTimeOffset now) =>
        new(row.MaskedEmail, row.ExpiresOn, row.ChallengeHash is not null && CodeActive(row, now));
    private static SolarSigningDocument Document(SolarTermSignature row, TermSource source) => new(source.Code, row.Signer, row.DocumentHash, row.SignedAt);
    private static string ReceiptName(TermSource source) => source.Code + "-assinatura.pdf";
    private void PublicAudit(SolarTermSignature invite, string action, DateTimeOffset now, string result = "permitido") =>
        db.Audit.Add(new Audit { CompanyId = invite.CompanyId, BranchId = invite.BranchId, EntityId = invite.Id, ActorId = Guid.Empty,
            Action = action, Result = result, Created = now });
}
