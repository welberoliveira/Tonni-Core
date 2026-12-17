using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPcmsoAnnualReviewInput(Guid Operation, DateOnly? From, DateOnly? To, string? Remarks, string? Discussion);
public sealed record SstPcmsoAnnualConfirmation(string? Proof);
public sealed record SstPcmsoAnnualReview(SstPcmsoAnnual Report, string Proof, string? Corrects);
public sealed record SstPcmsoAnnualEdition(Guid Id, ushort Number, DateOnly From, DateOnly To, DateTimeOffset Issued, string Author,
    string Credential, int ProgramRevision, Guid? PreviousId, Guid? SupersedesId, ushort? SupersedesNumber)
{
    public string Code => RecordCode.Format(Number, SstPcmsoAnnualIssuance.Prefix);
    public string? SupersedesCode => SupersedesNumber is { } number ? RecordCode.Format(number, SstPcmsoAnnualIssuance.Prefix) : null;
}
public sealed record SstPcmsoAnnualDetail(SstPcmsoAnnualEdition Edition, SstPcmsoAnnual Report);
public sealed record SstPcmsoAnnualHistory(IReadOnlyList<SstPcmsoAnnualEdition> Rows, bool HasNext);

public sealed class SstPcmsoAnnualIssuance(TonniDb db, Access access, AccessService audit, SstPcmso pcmso,
    IDataProtectionProvider protection, TimeProvider? clock = null)
{
    private sealed record ReviewProof(SstPcmsoAnnualReviewInput Input, string Fingerprint);
    private sealed record Prepared(SstPcmsoPublished Revision, string Credential, Guid? Supersedes, ushort? SupersedesNumber, SstPcmsoAnnual Report, string Fingerprint);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public const string Prefix = "RA";
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private Guid Actor => access.User.Id;
    private IQueryable<SstPcmsoAnnualIssue> Records(Guid program) => db.SstPcmsoAnnualIssues.AsNoTracking()
        .Where(row => row.CompanyId == Company && row.BranchId == Branch && row.ProgramId == program);

    public async Task<bool> CanReviewAsync(Guid id, CancellationToken ct)
    {
        if (!pcmso.MayUseCats) return false;
        var detail = await pcmso.ReadAsync(id, ct);
        return detail.Active && detail.Published is { } published && await CredentialAsync(published.DoctorId, ct) is not null;
    }

    public async Task<SstPcmsoAnnualReview> ReviewAsync(Guid id, SstPcmsoAnnualReviewInput input, CancellationToken ct)
    {
        Require();
        var prepared = await PrepareAsync(id, input, ct);
        var proof = Protector(id).Protect(JsonSerializer.Serialize(new ReviewProof(input, prepared.Fingerprint), Json), TimeSpan.FromMinutes(10));
        await AuditAsync(id, "sst.pcmso_emissao_anual_revisar", ct);
        return new(prepared.Report, proof,
            prepared.SupersedesNumber is { } number ? RecordCode.Format(number, Prefix) : null);
    }

    public async Task<Guid> IssueAsync(Guid id, SstPcmsoAnnualConfirmation input, CancellationToken ct)
    {
        Require();
        var review = ReadProof(id, input.Proof);
        await SstEncounters.LockClinicalWriteAsync(db, access, ct, requireReports: true);
        var records = Records(id);
        var repeated = await records.Where(row => row.OperationId == review.Input.Operation)
            .Select(row => new { row.Id, row.Fingerprint, row.ActorId }).SingleOrDefaultAsync(ct);
        if (repeated is not null)
            return repeated.ActorId == Actor && repeated.Fingerprint == review.Fingerprint
                ? repeated.Id : throw new ConcurrentEdit("Identificador de emissão já utilizado.");
        var prepared = await PrepareAsync(id, review.Input, ct);
        if (prepared.Fingerprint != review.Fingerprint)
            throw new ConcurrentEdit("Os dados ou a emissão de referência mudaram. Revise o relatório atualizado antes de emitir.");
        var next = (await records.MaxAsync(row => (int?)row.Number, ct) ?? 0) + 1;
        if (next > ushort.MaxValue) throw new InvalidData("A sequência de emissões do programa atingiu o limite.");
        var report = prepared.Report;
        var author = access.User.Name;
        var row = new SstPcmsoAnnualIssue
        {
            CompanyId = Company, BranchId = Branch, ProgramId = id, ProgramRevisionId = prepared.Revision.Id, Number = (ushort)next,
            ActorId = Actor, Author = author[..Math.Min(author.Length, 150)], Credential = prepared.Credential,
            OperationId = review.Input.Operation, PreviousId = report.Comparison?.Previous.Id, SupersedesId = prepared.Supersedes,
            From = report.From, To = report.To, Issued = (clock ?? TimeProvider.System).GetUtcNow(), Fingerprint = prepared.Fingerprint,
            Snapshot = JsonSerializer.Serialize(report, Json)
        };
        var edition = new SstPcmsoAnnualEdition(row.Id, row.Number, row.From, row.To, row.Issued, row.Author, row.Credential,
            prepared.Revision.Number, row.PreviousId, row.SupersedesId, prepared.SupersedesNumber);
        row.Pdf = SstPcmso.AnnualFile(report, false, edition).Content;
        row.Word = SstPcmso.AnnualFile(report, true, edition).Content;
        db.SstPcmsoAnnualIssues.Add(row);
        await AuditAsync(row.Id, "sst.pcmso_emissao_anual_emitir", ct);
        return row.Id;
    }

    public async Task<SstPcmsoAnnualHistory> HistoryAsync(Guid id, int page, CancellationToken ct)
    {
        Require();
        await pcmso.ReadAsync(id, ct);
        var rows = await Editions(id).Skip((Math.Clamp(page, 1, 10000) - 1) * SstPcmso.PageSize)
            .Take(SstPcmso.PageSize + 1).ToArrayAsync(ct);
        await AuditAsync(id, "sst.pcmso_emissao_anual_listar", ct);
        return new(rows.Take(SstPcmso.PageSize).ToArray(), rows.Length > SstPcmso.PageSize);
    }

    public async Task<SstPcmsoAnnualDetail> ReadAsync(Guid id, Guid issue, CancellationToken ct)
    {
        Require();
        var edition = await Editions(id, issue).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var snapshot = await Records(id).Where(row => row.Id == issue).Select(row => row.Snapshot).SingleAsync(ct);
        var report = JsonSerializer.Deserialize<SstPcmsoAnnual>(snapshot, Json)
            ?? throw new InvalidData("A emissão está indisponível.");
        await AuditAsync(issue, "sst.pcmso_emissao_anual_consultar", ct);
        return new(edition, report);
    }

    public async Task<SstPreventionFile> DownloadAsync(Guid id, Guid issue, bool word, CancellationToken ct)
    {
        Require();
        var row = await Records(id).Where(item => item.Id == issue).Select(item => new { item.Number, item.From, item.To,
            Content = word ? item.Word : item.Pdf }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await AuditAsync(issue, "sst.pcmso_emissao_anual_baixar", ct);
        var name = $"{RecordCode.Format(row.Number, Prefix)}-pcmso-{row.From:yyyyMMdd}-{row.To:yyyyMMdd}";
        return new(row.Content, name + (word ? ".docx" : ".pdf"), word ? WordReport.MediaType : "application/pdf");
    }

    private async Task<Prepared> PrepareAsync(Guid id, SstPcmsoAnnualReviewInput input, CancellationToken ct)
    {
        if (input.Operation == Guid.Empty) throw new InvalidData("Atualize o formulário antes de revisar.");
        if (input.From is not { } from || input.To is not { } to || to > SstTrainings.Today)
            throw new InvalidData("Informe as datas do período concluído, com fim até hoje.");
        var detail = await pcmso.ReadAsync(id, ct);
        if (!detail.Active || detail.Published is not { } revision)
            throw new InvalidData("Use um PCMSO ativo com revisão publicada.");
        var credential = await CredentialAsync(revision.DoctorId, ct) ?? throw new AccessDenied();
        var result = await pcmso.AnnualAsync(id, from, to, input.Remarks, ct);
        var previous = Records(id);
        if (await previous.AnyAsync(row => row.From <= to && row.To >= from && (row.From != from || row.To != to), ct))
            throw new InvalidData("O período coincide parcialmente com outra emissão. Ajuste o recorte ou use as datas exatas para corrigir.");
        var corrects = await previous.Where(row => row.From == from && row.To == to).OrderByDescending(row => row.Number)
            .Select(row => new { row.Id, row.Number }).FirstOrDefaultAsync(ct);
        var notes = CompanyService.Text(input.Discussion, "Discussão das variações ou justificativa da correção", 3000,
            result.Comparison is not null || corrects is not null);
        var report = result with { Discussion = notes };
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { revision.Id, Credential = credential,
            Supersedes = corrects?.Id, Report = report }, Json)));
        return new(revision, credential, corrects?.Id, corrects?.Number, report, hash);
    }

    private Task<string?> CredentialAsync(Guid doctor, CancellationToken ct)
    {
        var today = SstTrainings.Today;
        var people = db.SstProfessionals.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch && row.Active
            && row.Category == SstClinicalGrant.ClinicalCategory && row.Credential != "" && (row.ExpiresOn == null || row.ExpiresOn >= today));
        return (from grant in db.SstClinicalGrants.AsNoTracking()
                join owner in people on grant.ProfessionalId equals owner.Id
                join responsible in people.Where(row => row.Id == doctor) on owner.Credential equals responsible.Credential
                where grant.CompanyId == Company && grant.BranchId == Branch && grant.AccountId == Actor && grant.RevokedAt == null
                    && grant.ExpiresOn >= today && owner.ClientUnitId == null && grant.Credential == owner.Credential
                select responsible.Credential).SingleOrDefaultAsync(ct);
    }

    private IQueryable<SstPcmsoAnnualEdition> Editions(Guid id, Guid? issue = null)
    {
        var issues = Records(id);
        return from row in issues
               join revision in db.SstPcmsoRevisions.AsNoTracking() on row.ProgramRevisionId equals revision.Id
               join correction in issues on row.SupersedesId equals (Guid?)correction.Id into corrections
               from corrected in corrections.DefaultIfEmpty()
               where revision.CompanyId == Company && revision.BranchId == Branch && revision.ProgramId == id
                   && (!issue.HasValue || row.Id == issue)
               orderby row.Number descending
               select new SstPcmsoAnnualEdition(row.Id, row.Number, row.From, row.To, row.Issued, row.Author, row.Credential,
                   revision.Number, row.PreviousId, row.SupersedesId, corrected == null ? null : corrected.Number);
    }

    private void Require()
    {
        pcmso.Require();
        access.Require(Permission.Reports);
        access.Require(Permission.Clinical);
    }

    private ITimeLimitedDataProtector Protector(Guid id) => protection.CreateProtector("Tonni.Sst.Pcmso.EmissaoAnual.v1",
        Company.ToString("D"), Branch.ToString("D"), Actor.ToString("D"), id.ToString("D")).ToTimeLimitedDataProtector();

    private ReviewProof ReadProof(Guid id, string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 65536) throw new InvalidData("Revise o relatório antes de emitir.");
        try { return JsonSerializer.Deserialize<ReviewProof>(Protector(id).Unprotect(value), Json) ?? throw new CryptographicException(); }
        catch (Exception error) when (error is CryptographicException or JsonException)
        { throw new InvalidData("A revisão do relatório expirou ou mudou. Abra a prévia novamente."); }
    }

    private async Task AuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
