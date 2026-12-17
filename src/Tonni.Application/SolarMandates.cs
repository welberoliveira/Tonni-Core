using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarMandateConfirmation(int Version, string? Sha256, bool Confirmed);
public sealed record SolarMandateSignature(Guid Actor, string Name, string Crea, string State, DateTimeOffset SignedAt,
    string Sha256, string Consent, int Version);
public sealed record SolarMandateStatus(SolarMandateSignature? Signature, string? HashToSign);

public sealed partial class SolarEngineering
{
    public const string TechnicalMandate = "Procuração";
    public const string MandateConsent = "Li o PDF desta revisão e confirmo a assinatura eletrônica como responsável técnico.";
    private sealed record MandateEngineer(string Name, string Crea, string State);

    private async Task<MandateEngineer?> MandateEngineerAsync(Guid accountId, CancellationToken ct)
    {
        var row = await (from link in Within(db.Memberships).AsNoTracking()
                         join account in db.Accounts.AsNoTracking() on link.AccountId equals account.Id
                         where link.AccountId == accountId && link.Active && account.Active
                         select new { link.Id, link.Permissions, link.SolarTeamOrigin, link.SolarTeamProfile,
                             Name = link.SolarTeamName ?? account.Name }).SingleOrDefaultAsync(ct);
        if (row is null || !row.Permissions.Contains(Permission.Operations)) return null;
        var profile = TeamAdministration.ReadSolarProfile(protection, Company, row.SolarTeamOrigin ?? row.Id, row.SolarTeamProfile);
        return profile is { Engineer: true, Crea: { Length: > 0 } crea, CreaState: { Length: > 0 } state }
            ? new(row.Name, crea, state) : null;
    }

    private async Task<MandateEngineer> PrepareMandateAsync(Guid responsible, string? media, CancellationToken ct)
    {
        if (media != "application/pdf") throw new InvalidData("Anexe um PDF para preparar a procuração.");
        return await MandateEngineerAsync(responsible, ct)
            ?? throw new InvalidData("O responsável do projeto precisa estar ativo na equipe desta filial e cadastrado como engenheiro com CREA.");
    }

    private async Task<SolarMandateStatus?> MandateStatusAsync(TechnicalRow row, bool draft, CancellationToken ct)
    {
        if (row.Kind != TechnicalMandate) return null;
        if (row.MandateSignature is { } proof) return new(ReadMandate(proof), null);
        if (!draft || row.MandateSignerId != Actor || row.ProjectResponsible != Actor || row.FileMedia != "application/pdf"
            || await MandateEngineerAsync(Actor, ct) is null) return new(null, null);
        var content = await TechnicalRevisions.AsNoTracking().Where(revision => revision.Id == row.Id)
            .Select(revision => revision.FileContent).SingleAsync(ct);
        return new(null, content is { Length: > 0 } ? MandateHash(content) : null);
    }

    public async Task SignMandateAsync(Guid id, SolarMandateConfirmation input, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await TechnicalRows().SingleOrDefaultAsync(candidate => candidate.Id == id, ct) ?? throw new MissingRecord();
        if (row.Kind != TechnicalMandate) throw new MissingRecord();
        if (row.MandateSignerId != Actor) throw new AccessDenied();
        if (!input.Confirmed || input.Sha256 is not { Length: 64 } || !input.Sha256.All(char.IsAsciiHexDigit))
            throw new InvalidData("Abra o PDF da revisão e confirme o aceite para assinar a procuração.");
        var revision = await TechnicalRevisions.SingleAsync(item => item.Id == id, ct);
        var digest = input.Sha256.ToUpperInvariant();
        if (revision.MandateSignature is { } existing)
        {
            var recorded = ReadMandate(existing);
            if (recorded.Actor == Actor && recorded.Sha256 == digest && recorded.Version == input.Version) return;
            throw new ConcurrentEdit("Esta revisão já tem uma assinatura.");
        }
        if (revision.Version != input.Version || !row.Writable || !row.Current || revision.Archived || revision.Published is not null)
            throw new ConcurrentEdit("Consulte a revisão vigente antes de assinar.");
        if (row.ProjectResponsible != Actor) throw new AccessDenied();
        var signer = await MandateEngineerAsync(Actor, ct) ?? throw new AccessDenied();
        if (revision.FileMedia != "application/pdf" || revision.FileContent is not { Length: > 0 } content || digest != MandateHash(content))
            throw new ConcurrentEdit("O arquivo da revisão mudou. Abra o PDF atual antes de assinar.");
        revision.Responsible = signer.Name;
        revision.MandateSignature = JsonSerializer.Serialize(new SolarMandateSignature(Actor, signer.Name, signer.Crea,
            signer.State, DateTimeOffset.UtcNow, digest, MandateConsent, input.Version));
        revision.Version++;
        audit.Log(id, "solar.procuracao_assinar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<SolarFile> MandateReceiptAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await TechnicalRows().SingleOrDefaultAsync(item => item.Id == id && item.Kind == TechnicalMandate, ct)
            ?? throw new MissingRecord();
        if (row.MandateSignature is not { } proof) throw new MissingRecord();
        var code = RecordCode.Format(row.Number, TechnicalPrefix);
        var file = CreateMandateReceipt(code, row.Revision, row.Title, proof);
        audit.Log(id, "solar.procuracao_comprovante");
        await db.SaveChangesAsync(ct);
        return file;
    }

    internal static SolarFile CreateMandateReceipt(string code, int revision, string title, string proof)
    {
        var signed = ReadMandate(proof);
        var date = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(signed.SignedAt, "America/Sao_Paulo");
        return new($"{code}-rev{revision}-comprovante.pdf", "application/pdf",
            PdfReport.Create("Comprovante de assinatura eletrônica da procuração",
                [$"{code} · revisão {revision} · {title}", $"Responsável técnico: {signed.Name}", $"CREA-{signed.State}: {signed.Crea}",
                 $"Assinado em {date:dd/MM/yyyy HH:mm:ss zzz} · horário de Brasília", "SHA-256 do PDF original", signed.Sha256,
                 "Declaração de aceite", signed.Consent]));
    }

    private static string MandateHash(byte[] file) => Convert.ToHexString(SHA256.HashData(file));

    private static SolarMandateSignature ReadMandate(string proof) => JsonSerializer.Deserialize<SolarMandateSignature>(proof)
        ?? throw new InvalidData("O comprovante da procuração está indisponível.");

    private static void CheckSignedMandate(string? proof, byte[] file)
    {
        if (proof is null) throw new InvalidData("A procuração precisa da assinatura do responsável técnico para ser publicada.");
        if (ReadMandate(proof).Sha256 != MandateHash(file))
            throw new InvalidData("O PDF não corresponde ao documento assinado.");
    }
}
