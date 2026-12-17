using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record FiscalAccountantInput(string? Recipient = null, string? Environment = null, string? Format = null,
    DateOnly? From = null, DateOnly? To = null, Guid? Document = null);
public sealed record FiscalAccountantDocument(Guid Id, string Code, string Kind, string Client, DateTimeOffset Created, decimal Total,
    int Version, Guid? Submission = null, int? SubmissionVersion = null);
public sealed record FiscalAccountantPreview(string Recipient, string Environment, string Format,
    IReadOnlyList<FiscalAccountantDocument> Documents, string Confirmation);
public sealed record FiscalAccountantHistory(string Recipient, string Environment, string Format, string Author,
    DateTimeOffset Requested, DateTimeOffset? Delivered, int Attempts, int Count, string Status);
public sealed record FiscalAccountantOutgoing(string Recipient, string Subject, string Body, string FileName, byte[] Attachment);

public sealed class WaterFiscalAccountant(TonniDb db, Access access, AccessService audit, FiscalDocuments fiscal, Nfe nfe, Nfse nfse,
    IDataProtectionProvider protection)
{
    public const string Path = "/fiscal/enviar-contador";
    public const string JobKind = "agua.fiscal_contador";
    public const string Pdf = "Prévia em PDF";
    public const string Xml = "XML autorizado";
    public const int DocumentLimit = 20;
    private const int AttachmentLimit = 5 * 1024 * 1024;
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private sealed record Package(Guid Id, Guid Actor, string Author, DateTimeOffset Requested, FiscalAccountantInput Input,
        FiscalAccountantDocument[] Documents);
    private sealed record Submission(Guid Document, Guid Id, int Version, DateTimeOffset Updated);

    private IQueryable<FiscalDraft> Drafts => db.FiscalDrafts.AsNoTracking()
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.ArchivedAt == null);
    private IQueryable<NfeSubmission> Goods => db.NfeSubmissions.AsNoTracking()
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.Status == Nfe.Authorized && row.AuthorizedXml != null);
    private IQueryable<NfseSubmission> Services => db.NfseSubmissions.AsNoTracking()
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.Status == Nfse.Authorized && row.Invoice != null);
    private IQueryable<QueuedJob> Jobs => db.Jobs.AsNoTracking()
        .Where(row => row.Kind == JobKind && row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public async Task<FiscalAccountantPreview> PreviewAsync(FiscalAccountantInput input, CancellationToken ct)
    {
        Require();
        input = Normalize(input);
        var documents = await SelectAsync(input, ct);
        var package = new Package(Guid.NewGuid(), access.User.Id, access.User.Name, DateTimeOffset.UtcNow, input, documents);
        var confirmation = Ticket(access.CompanyId, access.BranchId).Protect(JsonSerializer.Serialize(package), TimeSpan.FromMinutes(20));
        return new(input.Recipient!, input.Environment!, input.Format!, documents, confirmation);
    }

    public async Task<Guid> QueueAsync(string? confirmation, CancellationToken ct)
    {
        Require();
        if (string.IsNullOrEmpty(confirmation) || confirmation.Length > 60_000) throw PreviewRequired();
        string value;
        try { value = Ticket(access.CompanyId, access.BranchId).Unprotect(confirmation); }
        catch (Exception error) when (error is CryptographicException or FormatException) { throw PreviewRequired(); }
        var package = Parse(value);
        if (package.Actor != access.User.Id) throw new AccessDenied();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var existing = await Jobs.SingleOrDefaultAsync(row => row.Id == package.Id, ct);
        if (existing is not null)
        {
            if (Open(existing) != value) throw new ConcurrentEdit();
            return package.Id;
        }
        FiscalAccountantDocument[] documents;
        try { documents = await SelectAsync(package.Input, ct); }
        catch (Exception error) when (error is InvalidData or MissingRecord)
        { throw new ConcurrentEdit("Os documentos mudaram. Confira uma nova prévia antes do envio."); }
        if (!documents.SequenceEqual(package.Documents)) throw new ConcurrentEdit("Os documentos mudaram. Confira uma nova prévia antes do envio.");
        db.Jobs.Add(new QueuedJob { Id = package.Id, CompanyId = access.CompanyId, BranchId = access.BranchId,
            Available = DateTimeOffset.UtcNow, Kind = JobKind, Payload = JsonSerializer.Serialize(Store(access.CompanyId, access.BranchId).Protect(value)) });
        audit.Log(package.Id, JobKind + "_enfileirar");
        await db.SaveChangesAsync(ct);
        return package.Id;
    }

    public async Task<IReadOnlyList<FiscalAccountantHistory>> HistoryAsync(CancellationToken ct)
    {
        Require();
        var recent = await Jobs.OrderByDescending(row => row.Available).ThenByDescending(row => row.Id).Take(25).ToListAsync(ct);
        return recent.Select(row =>
        {
            var package = Parse(Open(row));
            var status = row switch
            {
                { Done: not null } => "Aceito pelo servidor de e-mail",
                { Failed: not null, LastError: JobKind + ".permissao" } => "Envio interrompido por permissão",
                { Failed: not null, LastError: JobKind + ".dados" } => "Envio interrompido por dados ou limite do lote",
                { Failed: not null } => "Envio interrompido após retentativas",
                { Attempts: > 0 } => "Aguardando nova tentativa",
                _ => "Na fila"
            };
            return new FiscalAccountantHistory(DocumentShareTokens.MaskEmail(package.Input.Recipient), package.Input.Environment!, package.Input.Format!,
                package.Author, package.Requested, row.Done, row.Attempts, package.Documents.Length, status);
        }).OrderByDescending(row => row.Requested).ToArray();
    }

    public async Task<Guid?> DeliverAsync(QueuedJob job, Func<FiscalAccountantOutgoing, CancellationToken, Task> send, CancellationToken ct)
    {
        if (db.ProductSlug != "agua-e-gas" || job.Kind != JobKind) throw new MissingRecord();
        var package = Parse(Open(job));
        if (package.Id != job.Id) throw new MissingRecord();
        if (job.Done.HasValue) return job.Id;
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) throw new AccessDenied();
        await audit.ResolveBranchAutomationAsync(package.Actor, job.CompanyId, job.BranchId, ct, requireFinance: true);
        Require();
        var ids = package.Documents.Select(row => row.Id).ToArray();
        var current = await ReadAsync(Drafts.Where(row => ids.Contains(row.Id) && row.Environment == package.Input.Environment), package.Input.Format!, ct);
        if (!current.SequenceEqual(package.Documents)) throw new InvalidData("O lote mudou antes do envio.");

        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            var length = 0L;
            foreach (var document in current)
            {
                var (content, name) = document.Submission is not Guid submission ? await fiscal.DocumentAsync(document.Id, null, ct)
                    : document.Kind == FiscalDocuments.Goods ? await nfe.InvoiceAsync(document.Id, submission, ct)
                    : await nfse.InvoiceAsync(document.Id, submission, ct);
                length += content.LongLength;
                if (length > AttachmentLimit) throw new InvalidData("O lote excede 5 MB. Selecione um período menor.");
                var entry = archive.CreateEntry(name);
                entry.LastWriteTime = package.Requested;
                await using var file = entry.Open();
                await file.WriteAsync(content, ct);
            }
        }
        if (output.Length > AttachmentLimit) throw new InvalidData("O ZIP excede 5 MB. Selecione um período menor.");
        var environment = package.Input.Environment!;
        var scope = environment == FiscalDocuments.Sandbox ? "homologacao" : "producao";
        var label = package.Input.Format == Pdf ? "Prévias em PDF sem valor fiscal" : "XMLs autorizados";
        await send(new(package.Input.Recipient!, $"Documentos para conferência contábil · {environment}",
            $"{access.Unit.Company} · {access.Unit.Branch}\nAmbiente: {environment}\n{label}: {current.Length}.\nOs arquivos estão no ZIP anexo.",
            $"documentos-contador-{scope}.zip", output.ToArray()), ct);
        audit.Log(job.Id, JobKind + "_enviar");
        await db.SaveChangesAsync(ct);
        return job.Id;
    }

    private async Task<FiscalAccountantDocument[]> SelectAsync(FiscalAccountantInput input, CancellationToken ct)
    {
        var rows = Drafts.Where(row => row.Environment == input.Environment);
        if (input.Document is Guid id)
        {
            rows = rows.Where(row => row.Id == id);
            if (!await rows.AnyAsync(ct)) throw new MissingRecord();
        }
        else
        {
            var start = Midnight(input.From!.Value);
            var end = Midnight(input.To!.Value.AddDays(1));
            rows = rows.Where(row => row.Created >= start && row.Created < end);
        }
        var documents = await ReadAsync(rows, input.Format!, ct);
        if (documents.Length == 0) throw new InvalidData("Nenhum documento disponível com o ambiente, o formato e o recorte informados.");
        if (documents.Length > DocumentLimit) throw new InvalidData($"O envio comporta até {DocumentLimit} documentos. Reduza o período ou abra um documento da carteira.");
        return documents;
    }

    private async Task<FiscalAccountantDocument[]> ReadAsync(IQueryable<FiscalDraft> query, string format, CancellationToken ct)
    {
        if (format == Xml) query = query.Where(row => row.Kind == FiscalDocuments.Goods && Goods.Any(item => item.DraftId == row.Id)
            || row.Kind == FiscalDocuments.Services && Services.Any(item => item.DraftId == row.Id));
        var rows = await query.OrderBy(row => row.SequenceNumber).Take(DocumentLimit + 1)
            .Select(row => new FiscalAccountantDocument(row.Id, RecordCode.Format(row.SequenceNumber, FiscalDocuments.Prefix),
                row.Kind, row.Client, row.Created, row.Total, row.Version, null, null)).ToArrayAsync(ct);
        if (format != Xml || rows.Length == 0 || rows.Length > DocumentLimit) return rows;
        var goodsIds = rows.Where(row => row.Kind == FiscalDocuments.Goods).Select(row => row.Id).ToArray();
        var serviceIds = rows.Where(row => row.Kind == FiscalDocuments.Services).Select(row => row.Id).ToArray();
        var goods = await Goods.Where(row => goodsIds.Contains(row.DraftId)).Select(row => new Submission(row.DraftId, row.Id, row.Version, row.Updated)).ToArrayAsync(ct);
        var services = await Services.Where(row => serviceIds.Contains(row.DraftId)).Select(row => new Submission(row.DraftId, row.Id, row.Version, row.Updated)).ToArrayAsync(ct);
        var submitted = goods.Concat(services).OrderByDescending(row => row.Updated).ThenByDescending(row => row.Id).ToLookup(row => row.Document);
        return rows.Select(row =>
        {
            var invoice = submitted[row.Id].FirstOrDefault() ?? throw new ConcurrentEdit();
            return row with { Submission = invoice.Id, SubmissionVersion = invoice.Version };
        }).ToArray();
    }

    private void Require()
    {
        if (db.ProductSlug != "agua-e-gas") throw new MissingRecord();
        fiscal.Require();
    }

    private static FiscalAccountantInput Normalize(FiscalAccountantInput input)
    {
        var recipient = CompanyService.Text(input.Recipient, "E-mail do contador", 180);
        if (!DocumentShareTokens.IsEmail(recipient)) throw new InvalidData("Informe um e-mail válido para o contador.");
        if (input.Environment is not (FiscalDocuments.Sandbox or FiscalDocuments.Production)) throw new InvalidData("Selecione um ambiente fiscal.");
        if (input.Format is not (Pdf or Xml)) throw new InvalidData("Selecione o conteúdo do envio.");
        if (input.Document.HasValue) return input with { Recipient = recipient, From = null, To = null };
        if (input.From is not { Year: >= 2000 } start || input.To is not { Year: <= 2100 } end || start > end || end.DayNumber - start.DayNumber >= 93)
            throw new InvalidData("Informe um período de cadastro de até 93 dias.");
        return input with { Recipient = recipient };
    }

    private static DateTimeOffset Midnight(DateOnly date)
    {
        var local = date.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, SaoPaulo.GetUtcOffset(local)).ToUniversalTime();
    }

    private IDataProtector Store(Guid company, Guid branch) => protection.CreateProtector("Tonni.Agua.FiscalContador.v1", company.ToString("D"), branch.ToString("D"));
    private ITimeLimitedDataProtector Ticket(Guid company, Guid branch) => Store(company, branch).CreateProtector("previa").ToTimeLimitedDataProtector();
    private string Open(QueuedJob job) => Store(job.CompanyId, job.BranchId).Unprotect(JsonSerializer.Deserialize<string>(job.Payload) ?? throw new InvalidData("Envio indisponível."));
    private static Package Parse(string value) => JsonSerializer.Deserialize<Package>(value) ?? throw new InvalidData("Envio indisponível.");
    private static InvalidData PreviewRequired() => new("Gere uma nova prévia do envio ao contador.");
}
