using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record NfseRow(Guid Id, string DpsId, string Status, string Message, string? Key, DateTimeOffset Updated, int Version);
public sealed record NfseJob(Guid Submission, bool Query);
public sealed record NfseClaim(NfseSubmission Submission, bool Query);

public sealed class Nfse(TonniDb db, Access access, AccessService audit, FiscalDocuments fiscal, NfseTransport transport)
{
    public const string Pending = "Envio na fila";
    public const string PendingQuery = "Consulta na fila";
    public const string Sending = "Em comunicação com a SEFIN";
    public const string Uncertain = "Aguardando confirmação";
    public const string Authorized = "Autorizada em homologação";
    public const string Rejected = "Rejeitada pela SEFIN";
    public const string Blocked = "Envio bloqueado";
    public bool Configured => transport.IsConfigured(access.CompanyId, access.BranchId);
    public static string JobKind(string product) => FiscalDocuments.AuditPrefix(product) + ".nfse";
    public static bool BlocksEdit(string status) => status is not (Rejected or Blocked);
    public static bool CanConsult(string status, DateTimeOffset updated) => status == Uncertain || status == Sending && updated < DateTimeOffset.UtcNow.AddMinutes(-2);

    private IQueryable<NfseSubmission> Local => db.NfseSubmissions.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public async Task<IReadOnlyList<NfseRow>> RowsAsync(Guid draft, CancellationToken ct)
    {
        await fiscal.CheckNfseDraftAsync(draft, ct);
        return await Local.AsNoTracking().Where(row => row.DraftId == draft).OrderByDescending(row => row.Created)
            .Take(25).Select(row => new NfseRow(row.Id, row.DpsId, row.Status, row.Message, row.AccessKey, row.Updated, row.Version)).ToArrayAsync(ct);
    }

    public async Task<Guid> QueueAsync(Guid draft, int version, Guid operation, byte[] bytes, CancellationToken ct)
    {
        await LockAsync(ct);
        if (operation == Guid.Empty) throw new InvalidData("Recarregue o documento fiscal para enviar a DPS.");
        var replay = await Local.AsNoTracking().SingleOrDefaultAsync(row => row.Id == operation, ct);
        if (replay is not null)
            return replay.DraftId == draft && replay.Dps.AsSpan().SequenceEqual(bytes) ? replay.Id : throw new ConcurrentEdit();
        if (!Configured) throw new InvalidData("A Produção Restrita da SEFIN aguarda a configuração do certificado e do XSD no servidor.");
        var (row, snapshot) = await fiscal.ForNfseAsync(draft, version, ct);
        var numbering = await fiscal.ClimateDpsNumberAsync(snapshot.ClimateService!.Issuer, ct);
        var dps = NfseXml.ValidateDps(bytes, snapshot, transport.Material(access.CompanyId, access.BranchId).DpsXsd, numbering);
        if (await db.NfseSubmissions.IgnoreQueryFilters().AnyAsync(item => item.DpsId == dps, ct))
            throw new ConcurrentEdit("Já existe um registro para o identificador desta DPS.");

        var now = DateTimeOffset.UtcNow;
        var submission = new NfseSubmission { Id = operation, CompanyId = access.CompanyId, BranchId = access.BranchId, DraftId = draft,
            ActorId = access.User.Id, DpsId = dps, Dps = bytes, DraftHash = AccessService.Hash(row.Snapshot), Created = now };
        db.NfseSubmissions.Add(submission);
        Enqueue(submission, false, now);
        row.Version++;
        audit.Log(submission.Id, JobKind(db.ProductSlug) + "_enfileirar");
        await db.SaveChangesAsync(ct);
        return submission.Id;
    }

    public async Task QueryAsync(Guid draft, Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Local.SingleOrDefaultAsync(row => row.Id == id && row.DraftId == draft, ct) ?? throw new MissingRecord();
        if (row.Version != version || !CanConsult(row.Status, row.Updated))
            throw new ConcurrentEdit();
        if (!Configured) throw new InvalidData("O certificado da filial precisa estar configurado para consultar a SEFIN.");
        row.ActorId = access.User.Id;
        row.Version++;
        Enqueue(row, true, DateTimeOffset.UtcNow);
        audit.Log(id, JobKind(db.ProductSlug) + "_consultar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<(byte[] Content, string Name)> InvoiceAsync(Guid draft, Guid id, CancellationToken ct)
    {
        fiscal.Require();
        var row = await Local.AsNoTracking().Where(row => row.Id == id && row.DraftId == draft && row.Status == Authorized)
            .Select(row => new { row.Invoice, row.AccessKey }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        if (row.Invoice is not { Length: > 0 } || !NfseXml.ValidKey(row.AccessKey)) throw new MissingRecord();
        audit.Log(id, JobKind(db.ProductSlug) + "_exportar");
        await db.SaveChangesAsync(ct);
        return (row.Invoice, $"nfse-homologacao-{row.AccessKey}.xml");
    }

    private void Enqueue(NfseSubmission row, bool query, DateTimeOffset now)
    {
        var job = new QueuedJob { CompanyId = row.CompanyId, BranchId = row.BranchId, Kind = JobKind(db.ProductSlug),
            Payload = JsonSerializer.Serialize(new NfseJob(row.Id, query)), Available = now };
        row.JobId = job.Id;
        row.Status = query ? PendingQuery : Pending;
        row.Message = query ? "Consulta de resultado aguardando processamento." : "DPS assinada aguardando envio para Produção Restrita.";
        row.Updated = now;
        db.Jobs.Add(job);
    }

    private async Task LockAsync(CancellationToken ct)
    {
        fiscal.RequireIssue();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    public static async Task<NfseClaim?> ClaimAsync(TonniDb db, QueuedJob job, CancellationToken ct)
    {
        var payload = JsonSerializer.Deserialize<NfseJob>(job.Payload);
        var submission = payload is null ? null : await db.NfseSubmissions.IgnoreQueryFilters().SingleOrDefaultAsync(row =>
            row.CompanyId == job.CompanyId && row.BranchId == job.BranchId && row.Id == payload.Submission && row.JobId == job.Id, ct);
        if (payload is null || submission is null || submission.Status != (payload.Query ? PendingQuery : Pending))
        {
            job.Done = DateTimeOffset.UtcNow;
            job.Payload = "{}";
            await db.SaveChangesAsync(ct);
            return null;
        }
        var access = await FiscalDocuments.ResolveWorkerAsync(db, job.CompanyId, job.BranchId, submission.ActorId, ct);
        if (access is null || !payload.Query && !await IsCurrentAsync(db, submission, access, ct))
        {
            await FinishAsync(db, job, submission, new(payload.Query ? Uncertain : Blocked,
                "A filial, a autorização do responsável ou os dados de origem foram alterados antes do processamento."), ct);
            return null;
        }

        // A marcação é confirmada antes da chamada HTTP. Uma interrupção fica disponível para consulta pelo mesmo ID da DPS.
        submission.Status = Sending;
        submission.Message = "Comunicação em andamento. A confirmação pode ser recuperada pelo identificador da DPS.";
        submission.Version++;
        submission.Updated = DateTimeOffset.UtcNow;
        job.Attempts++;
        job.Failed = submission.Updated;
        job.LastError = "NfseAguardandoConfirmacao";
        await db.SaveChangesAsync(ct);
        return new(submission, payload.Query);
    }

    private static async Task<bool> IsCurrentAsync(TonniDb db, NfseSubmission submission, Access access, CancellationToken ct)
    {
        var (company, branch) = (submission.CompanyId, submission.BranchId);
        var draft = await db.FiscalDrafts.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row =>
            row.CompanyId == company && row.BranchId == branch && row.Id == submission.DraftId && row.ArchivedAt == null, ct);
        if (draft is null || draft.Kind != FiscalDocuments.Services || draft.Environment != FiscalDocuments.Sandbox
            || submission.DraftHash != AccessService.Hash(draft.Snapshot)) return false;
        var fiscal = new FiscalDocuments(db, access, new AccessService(db, access), Products.Find(db.ProductSlug)!);
        try { await fiscal.CheckNfseSnapshotAsync(draft, ct); }
        catch (Exception error) when (error is MissingRecord or ConcurrentEdit or InvalidData) { return false; }
        return true;
    }

    public static async Task FinishAsync(TonniDb db, QueuedJob job, NfseSubmission row, NfseOutcome outcome, CancellationToken ct)
    {
        row.Status = outcome.Status;
        row.Message = outcome.Message;
        row.AccessKey = outcome.Key;
        row.Invoice = outcome.Invoice;
        if (db.ProductSlug == "climatizacao")
        {
            var metadata = outcome.Status == Authorized && outcome.Invoice is { } invoice
                ? NfseXml.ReadInvoiceMetadata(invoice, row.DpsId, outcome.Key) : null;
            row.InvoiceNumber = metadata?.Number;
            row.InvoiceIssuedAt = metadata?.IssuedAt;
            row.InvoiceNetTotal = metadata?.NetTotal;
        }
        row.Version++;
        row.Updated = DateTimeOffset.UtcNow;
        job.Done = row.Updated;
        job.Payload = "{}";
        job.Failed = null;
        job.LastError = null;
        db.Audit.Add(new Audit { CompanyId = row.CompanyId, BranchId = row.BranchId, EntityId = row.Id, ActorId = row.ActorId,
            Action = JobKind(db.ProductSlug) + "_retorno", Result = outcome.Status, Detail = outcome.Message, Created = row.Updated });
        await db.SaveChangesAsync(ct);
    }
}
