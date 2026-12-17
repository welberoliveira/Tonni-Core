using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record NfeInvalidationInput(Guid Operation, int Year, int Series, int FirstNumber, int LastNumber, string? Reason, string? Fingerprint = null);
public sealed record NfeInvalidationPreview(NfeInvalidationInput Input, string Issuer, string Cnpj, string Fingerprint);
public sealed record NfeInvalidationRow(Guid Id, ushort Sequence, int Year, int Series, int FirstNumber, int LastNumber, string Cnpj,
    string Reason, string Status, string Message, string? Protocol, DateTimeOffset Created, DateTimeOffset Updated, int Version,
    bool HasRequest, bool HasResponse)
{
    public string Code => RecordCode.Format(Sequence, "IU");
}
public sealed record NfeInvalidationPage(IReadOnlyList<NfeInvalidationRow> Rows, int Page, bool More);
public sealed record NfeInvalidationOutcome(string Status, string Message, string? Protocol = null, byte[]? Response = null);
public sealed record NfeInvalidationJob(Guid Request);

public sealed class NfeInvalidations(TonniDb db, Access access, AccessService audit, FiscalDocuments fiscal, NfeTransport transport)
{
    public const string Path = "/fiscal/inutilizacoes";
    public const string Title = "Inutilizações de NF-e";
    public const string JobKind = "oficina.nfe_inutilizacao";
    public const string Pending = "Envio na fila";
    public const string Sending = "Enviando à SEFAZ";
    public const string Uncertain = "Aguardando confirmação";
    public const string Confirmed = "Inutilizada em homologação";
    public const string Recovered = "Protocolo recuperado";
    public const string Rejected = "Rejeitada pela SEFAZ";
    public const string Blocked = "Envio bloqueado";
    public const string Conflict = "Faixa já utilizada";
    private const int PageSize = 25;
    public static int CurrentYear => ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).Year;
    public static IReadOnlyList<string> Statuses { get; } = [Pending, Sending, Uncertain, Confirmed, Recovered, Rejected, Blocked, Conflict];

    public static bool CanRetry(string status, DateTimeOffset updated) =>
        status == Uncertain || status == Sending && updated < DateTimeOffset.UtcNow.AddMinutes(-2);

    private IQueryable<NfeInvalidation> Local => db.NfeInvalidations.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private void Require()
    {
        if (!fiscal.IsWorkshop) throw new MissingRecord();
        fiscal.Require();
    }

    public async Task<FiscalIssuerView> IssuerAsync(CancellationToken ct)
    {
        Require();
        return await fiscal.IssuerAsync(ct);
    }

    public bool Configured => transport.Material(access.CompanyId, access.BranchId).InvalidationConfigured;

    public async Task<NfeInvalidationPage> ListAsync(int? year, string? status, int page, CancellationToken ct)
    {
        Require();
        if (year is < 2006 || year > CurrentYear || !string.IsNullOrEmpty(status) && !Statuses.Contains(status))
            throw new InvalidData("Confira o ano e a situação da inutilização.");
        var rows = Local.AsNoTracking();
        if (year.HasValue) rows = rows.Where(row => row.Year == year);
        if (!string.IsNullOrEmpty(status)) rows = rows.Where(row => row.Status == status);
        page = Math.Clamp(page, 1, 10000);
        var results = await Records(rows.OrderByDescending(row => row.SequenceNumber).Skip((page - 1) * PageSize).Take(PageSize + 1)).ToArrayAsync(ct);
        return new(results.Take(PageSize).ToArray(), page, results.Length > PageSize);
    }

    public async Task<NfeInvalidationRow> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Records(Local.AsNoTracking().Where(item => item.Id == id)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        audit.Log(id, JobKind + "_consultar");
        await db.SaveChangesAsync(ct);
        return row;
    }

    private static IQueryable<NfeInvalidationRow> Records(IQueryable<NfeInvalidation> rows) => rows.Select(row =>
        new NfeInvalidationRow(row.Id, row.SequenceNumber, row.Year, row.Series, row.FirstNumber, row.LastNumber, row.Cnpj,
            row.Reason, row.Status, row.Message, row.Protocol, row.Created, row.Updated, row.Version, row.RequestXml != null, row.ResponseXml != null));

    public async Task<NfeInvalidationPreview> PreviewAsync(NfeInvalidationInput input, CancellationToken ct)
    {
        Require();
        var preview = await PrepareAsync(input, ct);
        await CheckRangeAsync(preview, ct);
        return preview;
    }

    public async Task<Guid> QueueAsync(NfeInvalidationInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var existing = await Local.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Operation, ct);
        if (existing is not null)
        {
            var fingerprint = Fingerprint(input with { Reason = CompanyService.Text(input.Reason, "Justificativa", 255), Fingerprint = null }, existing.Cnpj);
            return existing.Fingerprint == input.Fingerprint && existing.Fingerprint == fingerprint ? existing.Id : throw new ConcurrentEdit();
        }
        var preview = await PrepareAsync(input, ct);
        if (input.Fingerprint != preview.Fingerprint) throw new ConcurrentEdit("Refaça a conferência antes de confirmar o envio.");
        if (!Configured) throw new InvalidData("Configure o certificado e os esquemas de inutilização de Homologação da filial.");
        await CheckRangeAsync(preview, ct);
        var row = new NfeInvalidation { Id = input.Operation, CompanyId = access.CompanyId, BranchId = access.BranchId, ActorId = access.User.Id,
            Cnpj = preview.Cnpj, Year = input.Year, Series = input.Series, FirstNumber = input.FirstNumber, LastNumber = input.LastNumber,
            Reason = preview.Input.Reason!, Fingerprint = preview.Fingerprint, Created = DateTimeOffset.UtcNow };
        db.NfeInvalidations.Add(row);
        Enqueue(row);
        audit.Log(row.Id, JobKind + "_enfileirar");
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException error) when (error.InnerException is MySqlException { Number: 1062 }) { throw new ConcurrentEdit(); }
        return row.Id;
    }

    public async Task RetryAsync(Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Local.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version || !CanRetry(row.Status, row.Updated)) throw new ConcurrentEdit();
        var issuer = await fiscal.IssuerAsync(ct);
        if (issuer.Cnpj != row.Cnpj || !ValidIssuer(issuer) || !Configured)
            throw new InvalidData("A fila precisa da mesma filial emissora e da configuração de Homologação.");
        row.ActorId = access.User.Id;
        row.Version++;
        Enqueue(row);
        audit.Log(row.Id, JobKind + "_reenfileirar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<(byte[] Content, string Name)> XmlAsync(Guid id, bool response, CancellationToken ct)
    {
        Require();
        var row = await Local.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var data = response ? row.ResponseXml : row.RequestXml;
        if (data is not { Length: > 0 }) throw new MissingRecord();
        audit.Log(id, JobKind + (response ? "_baixar_retorno" : "_baixar_pedido"));
        await db.SaveChangesAsync(ct);
        return (data, RecordCode.Format(row.SequenceNumber, "IU") + (response ? "-retorno.xml" : "-pedido.xml"));
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task<NfeInvalidationPreview> PrepareAsync(NfeInvalidationInput input, CancellationToken ct)
    {
        var reason = CompanyService.Text(input.Reason, "Justificativa", 255);
        if (input.Operation == Guid.Empty || input.Year < 2006 || input.Year > Math.Min(CurrentYear, 2099)
            || input.Series is < 0 or > 999 || input.FirstNumber is < 1 or > 999999999
            || input.LastNumber > 999999999 || input.LastNumber < input.FirstNumber || input.LastNumber - input.FirstNumber >= 10000
            || reason.Length < 15 || reason.Any(char.IsControl))
            throw new InvalidData("Confira o ano, a série, uma faixa de até 10.000 números e uma justificativa de 15 a 255 caracteres em uma linha.");
        var issuer = await fiscal.IssuerAsync(ct);
        if (!ValidIssuer(issuer)) throw new InvalidData("Configure o CNPJ e o município da filial emissora de Minas Gerais.");
        var normalized = input with { Reason = reason, Fingerprint = null };
        return new(normalized, issuer.Name, issuer.Cnpj, Fingerprint(normalized, issuer.Cnpj));
    }

    private static string Fingerprint(NfeInvalidationInput input, string cnpj) => AccessService.Hash(JsonSerializer.Serialize(new { input, cnpj }));
    private static bool ValidIssuer(FiscalIssuerView issuer) => issuer.Version > 0 && issuer.Cnpj is { Length: 14 }
        && issuer.Cnpj.All(char.IsAsciiDigit) && issuer.Municipality.StartsWith("31", StringComparison.Ordinal);

    private async Task CheckRangeAsync(NfeInvalidationPreview preview, CancellationToken ct)
    {
        var input = preview.Input;
        if (await Reserved(Local, preview.Cnpj, input.Series).AnyAsync(row => row.FirstNumber <= input.LastNumber && row.LastNumber >= input.FirstNumber, ct))
            throw new ConcurrentEdit("A faixa inclui números reservados por outra solicitação nesta filial.");

        var prefix = preview.Cnpj + "55" + input.Series.ToString("D3", CultureInfo.InvariantCulture);
        var keys = db.NfeSubmissions.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
            && row.Status != Nfe.Blocked && row.Status != Nfe.Rejected && row.AccessKey.Length == 44 && row.AccessKey.Substring(6, 19) == prefix)
            .Select(row => row.AccessKey);
        await foreach (var key in keys.AsAsyncEnumerable().WithCancellation(ct))
        {
            var number = int.Parse(key.AsSpan(25, 9), NumberStyles.None, CultureInfo.InvariantCulture);
            if (number >= input.FirstNumber && number <= input.LastNumber)
                throw new ConcurrentEdit("A faixa inclui números de NF-e emitidas ou ainda em processamento nesta filial.");
        }
    }

    private static IQueryable<NfeInvalidation> Reserved(IQueryable<NfeInvalidation> rows, string cnpj, int series) =>
        rows.Where(row => row.Cnpj == cnpj && row.Series == series && row.Status != Rejected && row.Status != Blocked);

    internal static async Task EnsureInvoiceNumberAvailableAsync(TonniDb db, Access access, string key, CancellationToken ct)
    {
        if (db.ProductSlug != "extintores") return;
        var cnpj = key.Substring(6, 14);
        var series = int.Parse(key.AsSpan(22, 3), NumberStyles.None, CultureInfo.InvariantCulture);
        var number = int.Parse(key.AsSpan(25, 9), NumberStyles.None, CultureInfo.InvariantCulture);
        var scope = db.NfeInvalidations.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
        if (await Reserved(scope, cnpj, series).AnyAsync(row => row.FirstNumber <= number && row.LastNumber >= number, ct))
            throw new ConcurrentEdit("O número da NF-e pertence a uma faixa reservada para inutilização.");
    }

    private void Enqueue(NfeInvalidation row)
    {
        var job = new QueuedJob { CompanyId = row.CompanyId, BranchId = row.BranchId, Kind = JobKind,
            Payload = JsonSerializer.Serialize(new NfeInvalidationJob(row.Id)), Available = DateTimeOffset.UtcNow };
        db.Jobs.Add(job);
        row.JobId = job.Id;
        row.Status = Pending;
        row.Message = "Pedido na fila de Homologação de Minas Gerais.";
        row.Updated = job.Available;
    }

    public static async Task<NfeInvalidation?> ClaimAsync(TonniDb db, QueuedJob job, CancellationToken ct)
    {
        var payload = JsonSerializer.Deserialize<NfeInvalidationJob>(job.Payload);
        var row = payload is null ? null : await db.NfeInvalidations.IgnoreQueryFilters().SingleOrDefaultAsync(item =>
            item.CompanyId == job.CompanyId && item.BranchId == job.BranchId && item.Id == payload.Request && item.JobId == job.Id, ct);
        if (row is null || row.Status != Pending)
        {
            job.Done = DateTimeOffset.UtcNow;
            job.Payload = "{}";
            await db.SaveChangesAsync(ct);
            return null;
        }
        var actor = await FiscalDocuments.ResolveWorkerAsync(db, row.CompanyId, row.BranchId, row.ActorId, ct);
        if (actor is null || !await db.FiscalIssuers.IgnoreQueryFilters().AnyAsync(item => item.CompanyId == row.CompanyId
            && item.BranchId == row.BranchId && item.Cnpj == row.Cnpj && item.Municipality.StartsWith("31"), ct))
        {
            await FinishAsync(db, job, row, new(row.RequestXml is null ? Blocked : Uncertain,
                "A autorização do responsável ou a filial emissora mudou antes do processamento."), ct);
            return null;
        }
        row.Status = Sending;
        row.Message = "Aguardando o retorno da SEFAZ.";
        row.Updated = DateTimeOffset.UtcNow;
        row.Version++;
        job.Attempts++;
        job.Failed = row.Updated;
        job.LastError = "InutilizacaoAguardandoConfirmacao";
        await db.SaveChangesAsync(ct);
        return row;
    }

    public static async Task FinishAsync(TonniDb db, QueuedJob job, NfeInvalidation row, NfeInvalidationOutcome result, CancellationToken ct)
    {
        row.Status = result.Status;
        row.Message = result.Message;
        row.Protocol = result.Protocol;
        if (result.Response != null) row.ResponseXml = result.Response;
        row.Version++;
        row.Updated = DateTimeOffset.UtcNow;
        job.Done = row.Updated;
        job.Failed = null;
        job.LastError = null;
        job.Payload = "{}";
        db.Audit.Add(new Audit { CompanyId = row.CompanyId, BranchId = row.BranchId, EntityId = row.Id, ActorId = row.ActorId,
            Action = JobKind + "_retorno", Result = row.Status, Detail = row.Protocol, Created = row.Updated });
        await db.SaveChangesAsync(ct);
    }
}
