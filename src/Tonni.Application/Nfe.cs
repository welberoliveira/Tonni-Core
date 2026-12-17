using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record NfeRow(Guid Id, string Key, string Status, string Message, string? Protocol, DateTimeOffset Updated, int Version);
public sealed record NfeJob(Guid Submission, bool Query);
public sealed record NfeClaim(NfeSubmission Submission, bool Query);

public sealed class Nfe(TonniDb db, Access access, AccessService audit, FiscalDocuments fiscal, NfeTransport transport)
{
    public const string Pending = "Envio na fila";
    public const string PendingQuery = "Consulta na fila";
    public const string Sending = "Em comunicação com a SEFAZ";
    public const string Uncertain = "Aguardando confirmação";
    public const string Authorized = "Autorizada em homologação";
    public const string Rejected = "Rejeitada pela SEFAZ";
    public const string Blocked = "Envio bloqueado";
    public const string Closed = "Encerrada pela SEFAZ";

    public static bool Supports(string? slug) => slug is "extintores" or "agua-e-gas";
    public static string JobKind(string slug) => FiscalDocuments.AuditPrefix(slug) + ".nfe";
    public static bool BlocksEdit(string status) => status is not (Rejected or Blocked);
    public static bool CanConsult(string status, DateTimeOffset updated) => status == Uncertain || status == Sending && updated < DateTimeOffset.UtcNow.AddMinutes(-2);
    public bool Configured => Supports(db.ProductSlug) && transport.Material(access.CompanyId, access.BranchId).Configured;
    private IQueryable<NfeSubmission> Local => db.NfeSubmissions.Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId);

    public async Task<IReadOnlyList<NfeRow>> RowsAsync(Guid draft, CancellationToken ct)
    {
        await fiscal.NfeDraftAsync(draft, ct);
        return await Local.AsNoTracking().Where(item => item.DraftId == draft).OrderByDescending(item => item.Created).ThenByDescending(item => item.Id)
            .Take(25).Select(item => new NfeRow(item.Id, item.AccessKey, item.Status, item.Message, item.Protocol, item.Updated, item.Version)).ToArrayAsync(ct);
    }

    public async Task<Guid> QueueAsync(Guid draft, int version, Guid operation, byte[] bytes, CancellationToken ct)
    {
        await LockAsync(ct);
        if (operation == Guid.Empty) throw new InvalidData("Recarregue a ficha para identificar o envio da NF-e.");
        var replay = await Local.AsNoTracking().SingleOrDefaultAsync(item => item.Id == operation, ct);
        if (replay is not null)
            return replay.DraftId == draft && replay.SignedXml.AsSpan().SequenceEqual(bytes) ? replay.Id : throw new ConcurrentEdit();
        var material = transport.Material(access.CompanyId, access.BranchId);
        if (!material.Configured) throw new InvalidData("Configure a inscrição estadual, a identificação do certificado e os XSD de Homologação de Minas Gerais.");
        var draftRow = await fiscal.NfeDraftAsync(draft, ct, version);
        var (source, hash) = await fiscal.CheckNfeSourceAsync(draftRow, ct);
        var invoice = NfeXml.Validate(bytes, source, material.StateRegistration!, material.Fingerprint!, material.Schema("nfe"));
        await NfeInvalidations.EnsureInvoiceNumberAvailableAsync(db, access, invoice.Key, ct);
        var item = new NfeSubmission { Id = operation, CompanyId = access.CompanyId, BranchId = access.BranchId, DraftId = draft,
            ActorId = access.User.Id, AccessKey = invoice.Key, ReservedKey = invoice.Key, SignedXml = bytes, Digest = invoice.Digest,
            SignerFingerprint = material.Fingerprint!, StateRegistration = material.StateRegistration!, SourceHash = hash, Created = DateTimeOffset.UtcNow };
        db.NfeSubmissions.Add(item);
        Enqueue(item, false);
        draftRow.Version++;
        audit.Log(item.Id, JobKind(db.ProductSlug) + "_enfileirar");
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException error) when (error.InnerException is MySqlException { Number: 1062 })
        { throw new ConcurrentEdit("Já existe um envio ativo com esta chave ou identificador de operação."); }
        return item.Id;
    }

    public async Task QueryAsync(Guid draft, Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var item = await Local.SingleOrDefaultAsync(row => row.Id == id && row.DraftId == draft, ct) ?? throw new MissingRecord();
        if (item.Version != version || !CanConsult(item.Status, item.Updated)) throw new ConcurrentEdit();
        if (!Configured) throw new InvalidData("Configure a credencial da filial para consultar a chave da NF-e.");
        item.ActorId = access.User.Id;
        item.Version++;
        Enqueue(item, true);
        audit.Log(item.Id, JobKind(db.ProductSlug) + "_consultar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<(byte[] Content, string Name)> InvoiceAsync(Guid draft, Guid id, CancellationToken ct)
    {
        fiscal.Require();
        if (!Supports(db.ProductSlug)) throw new MissingRecord();
        var stored = await Local.AsNoTracking().Where(item => item.Id == id && item.DraftId == draft && item.Status == Authorized)
            .Select(item => new { item.AccessKey, item.AuthorizedXml }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        if (stored.AuthorizedXml is not { Length: > 0 } || !NfeXml.ValidKey(stored.AccessKey)) throw new MissingRecord();
        audit.Log(id, JobKind(db.ProductSlug) + "_exportar");
        await db.SaveChangesAsync(ct);
        return (stored.AuthorizedXml, $"nfe-homologacao-{stored.AccessKey}.xml");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        fiscal.Require();
        if (!Supports(db.ProductSlug) || !await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private void Enqueue(NfeSubmission item, bool query)
    {
        var job = new QueuedJob { CompanyId = item.CompanyId, BranchId = item.BranchId, Kind = JobKind(db.ProductSlug),
            Payload = JsonSerializer.Serialize(new NfeJob(item.Id, query)), Available = DateTimeOffset.UtcNow };
        item.JobId = job.Id;
        item.Status = query ? PendingQuery : Pending;
        item.Message = query ? "Consulta pela chave aguardando processamento." : "NF-e assinada aguardando envio à SEFAZ de Minas Gerais.";
        item.Updated = job.Available;
        db.Jobs.Add(job);
    }

    public static async Task<NfeClaim?> ClaimAsync(TonniDb db, QueuedJob job, CancellationToken ct)
    {
        var payload = JsonSerializer.Deserialize<NfeJob>(job.Payload);
        var item = payload is null ? null : await db.NfeSubmissions.IgnoreQueryFilters().SingleOrDefaultAsync(row =>
            row.CompanyId == job.CompanyId && row.BranchId == job.BranchId && row.Id == payload.Submission && row.JobId == job.Id, ct);
        if (payload is null || item is null || item.Status != (payload.Query ? PendingQuery : Pending))
        {
            job.Done = DateTimeOffset.UtcNow;
            job.Payload = "{}";
            await db.SaveChangesAsync(ct);
            return null;
        }
        var access = await FiscalDocuments.ResolveWorkerAsync(db, item.CompanyId, item.BranchId, item.ActorId, ct);
        if (access is null || !payload.Query && !await CurrentAsync(db, item, access, ct))
        {
            await FinishAsync(db, job, item, new(payload.Query ? Uncertain : Blocked,
                "A filial, a autorização do responsável ou a origem fiscal mudou antes do processamento."), ct);
            return null;
        }

        // A fila confirma a tentativa antes da chamada. Uma interrupção é reconciliada pela chave.
        item.Status = Sending;
        item.Message = "Comunicação em andamento. Consulte a chave se o retorno ficar indefinido.";
        item.Updated = DateTimeOffset.UtcNow;
        item.Version++;
        job.Attempts++;
        job.Failed = item.Updated;
        job.LastError = "NfeAguardandoConfirmacao";
        await db.SaveChangesAsync(ct);
        return new(item, payload.Query);
    }

    private static async Task<bool> CurrentAsync(TonniDb db, NfeSubmission item, Access access, CancellationToken ct)
    {
        var draft = await db.FiscalDrafts.AsNoTracking().SingleOrDefaultAsync(row => row.Id == item.DraftId && row.CompanyId == item.CompanyId
            && row.BranchId == item.BranchId && row.Kind == FiscalDocuments.Goods && row.Environment == FiscalDocuments.Sandbox && row.ArchivedAt == null, ct);
        if (draft is null) return false;
        var fiscal = new FiscalDocuments(db, access, new AccessService(db, access), Products.Find(db.ProductSlug)!);
        try { return (await fiscal.CheckNfeSourceAsync(draft, ct)).Hash == item.SourceHash; }
        catch (Exception error) when (error is MissingRecord or ConcurrentEdit or InvalidData) { return false; }
    }

    public static async Task FinishAsync(TonniDb db, QueuedJob job, NfeSubmission item, NfeOutcome outcome, CancellationToken ct)
    {
        item.Status = outcome.Status;
        item.Message = outcome.Message;
        item.Protocol = outcome.Protocol;
        item.AuthorizedXml = outcome.AuthorizedXml;
        if (!BlocksEdit(item.Status)) item.ReservedKey = null;
        item.Updated = DateTimeOffset.UtcNow;
        item.Version++;
        job.Done = item.Updated;
        job.Failed = null;
        job.LastError = null;
        job.Payload = "{}";
        db.Audit.Add(new Audit { CompanyId = item.CompanyId, BranchId = item.BranchId, EntityId = item.Id, ActorId = item.ActorId,
            Action = JobKind(db.ProductSlug) + "_retorno", Result = outcome.Status, Detail = outcome.Message, Created = item.Updated });
        await db.SaveChangesAsync(ct);
    }
}
