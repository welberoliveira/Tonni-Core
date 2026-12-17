using System.Data;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarPixReceipt(string? TransactionId, string? EndToEndId, string? Key, decimal Amount,
    DateTimeOffset ReceivedAt, bool HasRefund);
public sealed record SolarPixReview(Guid CompanyId, Guid InvoiceId, string Number, string TransactionId, decimal InvoiceAmount,
    DateTimeOffset? CheckedAt, string Reason, int Version, bool Cancelled, bool Confirmed);
public sealed record SolarPixBatch(int Checked, int Confirmed, int Reviews);

public interface ISolarPixStatement
{
    Task<IReadOnlyList<SolarPixReceipt>> FindAsync(string transactionId, DateTimeOffset from, DateTimeOffset through, CancellationToken ct);
}

public sealed class SolarPlanPix(TonniDb db, IDataProtectionProvider protection, TimeProvider clock)
{
    public const string ReviewStatus = "Pix em conferência pelo faturamento";
    public const string AutomaticActor = "Conciliação Pix Efí";
    public static TimeSpan HistoryWindow { get; } = TimeSpan.FromDays(30);
    public static TimeSpan CheckInterval { get; } = TimeSpan.FromMinutes(10);
    private const int BatchSize = 20;

    public async Task<SolarPixBatch> ReconcileAsync(ISolarPixStatement statement, CancellationToken ct)
    {
        if (!SolarPlanPortal.Supports(db.ProductSlug)) throw new MissingRecord();

        var now = clock.GetUtcNow();
        var since = now - HistoryWindow;
        var checkBefore = now - CheckInterval;
        var invoices = await db.SolarPlanInvoices.IgnoreQueryFilters().AsNoTracking().Where(row =>
                row.PixTransactionId != null && row.ProtectedPixKey != null && row.ConfirmedAt == null && row.PixReview == null
                && row.RequestedAt >= since && row.RequestedAt < now && (row.PixCheckedAt == null || row.PixCheckedAt <= checkBefore))
            .OrderBy(row => row.PixCheckedAt).ThenBy(row => row.RequestedAt).ThenBy(row => row.Id).Take(BatchSize).ToArrayAsync(ct);

        var confirmed = 0;
        var reviews = 0;
        foreach (var invoice in invoices)
        {
            var receipts = await statement.FindAsync(invoice.PixTransactionId!, invoice.RequestedAt, now, ct);
            var matched = receipts.Where(receipt => receipt.TransactionId == invoice.PixTransactionId).Take(2).ToArray();
            if (matched.Length == 0)
            {
                await UpdateLastCheckAsync(invoice, now, ct);
                continue;
            }

            var receipt = matched[0];
            var reason = matched.Length > 1 ? "mais-de-um-recebimento" : Check(invoice, receipt, now);
            if (reason is null)
            {
                try
                {
                    await new SolarPlanAdministration(db, clock).ConfirmPixAsync(invoice.CompanyId, invoice.Id, invoice.Version, receipt, ct);
                    confirmed++;
                    db.ChangeTracker.Clear();
                    continue;
                }
                catch (Exception error) when (error is MissingRecord or ConcurrentEdit or InvalidData or DbUpdateConcurrencyException)
                {
                    db.ChangeTracker.Clear();
                    reason = "fatura-ou-vigencia-alterada";
                }
            }

            if (await FlagAsync(invoice, now, reason, ct)) reviews++;
        }
        return new(invoices.Length, confirmed, reviews);
    }

    internal static string NewTransactionId(string prefix = "FS") => prefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(12))[..23];
    internal static string PreviousTransactionId(Guid invoice) => "FS" + invoice.ToString("N")[..23].ToUpperInvariant();

    internal static string Reason(string? code) => code switch
    {
        "mais-de-um-recebimento" => "Mais de um recebimento com o identificador da fatura",
        "chave-diferente" => "Chave recebedora diferente ou ausente",
        "valor-diferente" => "Valor recebido diferente do valor da fatura",
        "data-diferente" => "Pagamento fora do período aceito",
        "devolucao" => "Recebimento com devolução associada",
        "identificador-invalido" => "Identificador bancário indisponível ou inválido",
        "fatura-cancelada" => "Recebimento vinculado a uma fatura cancelada",
        "chaveiro-indisponivel" => "O chaveiro do segmento não abriu os dados da fatura",
        _ => "Fatura, empresa ou vigência alterada"
    };

    private string? Check(SolarPlanInvoice invoice, SolarPixReceipt receipt, DateTimeOffset now)
    {
        if (invoice.CancelledAt.HasValue) return "fatura-cancelada";
        if (receipt.EndToEndId is not { Length: 32 } id || id[0] != 'E' || !id.All(char.IsAsciiLetterOrDigit))
            return "identificador-invalido";
        if (receipt.HasRefund) return "devolucao";
        if (receipt.Amount != invoice.Amount) return "valor-diferente";
        if (receipt.ReceivedAt < invoice.RequestedAt || receipt.ReceivedAt > now
            || SolarPlanPortal.Today(receipt.ReceivedAt) > invoice.DueOn) return "data-diferente";

        try
        {
            var key = SolarPlanPortal.PixKey(protection, invoice, db.ProductSlug).Unprotect(invoice.ProtectedPixKey!);
            return string.Equals(key, receipt.Key, StringComparison.OrdinalIgnoreCase) ? null : "chave-diferente";
        }
        catch (CryptographicException) { return "chaveiro-indisponivel"; }
    }

    private async Task UpdateLastCheckAsync(SolarPlanInvoice invoice, DateTimeOffset now, CancellationToken ct) =>
        _ = await Current(invoice).Where(row => row.PixCheckedAt == invoice.PixCheckedAt)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.PixCheckedAt, now), ct);

    private async Task<bool> FlagAsync(SolarPlanInvoice invoice, DateTimeOffset when, string reason, CancellationToken ct)
    {
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockCompanyAsync(db, invoice.CompanyId, ct)) return false;

        var changed = await Current(invoice).ExecuteUpdateAsync(set => set
            .SetProperty(row => row.PixCheckedAt, when).SetProperty(row => row.PixReview, reason)
            .SetProperty(row => row.Version, row => row.Version + 1), ct);
        if (changed == 0) return false;

        var branch = await db.Branches.IgnoreQueryFilters().Where(row => row.CompanyId == invoice.CompanyId && row.Headquarters)
            .Select(row => row.Id).SingleAsync(ct);
        db.Audit.Add(new Audit { CompanyId = invoice.CompanyId, BranchId = branch, EntityId = invoice.Id, ActorId = Guid.Empty,
            Action = SolarPlanPortal.AuditAction(db.ProductSlug, "pix_revisar"), Result = "encaminhado", Created = when });
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return true;
    }

    private IQueryable<SolarPlanInvoice> Current(SolarPlanInvoice invoice) => db.SolarPlanInvoices.IgnoreQueryFilters()
        .Where(row => row.CompanyId == invoice.CompanyId && row.Id == invoice.Id && row.Version == invoice.Version
            && row.PixReview == null && row.ConfirmedAt == null);
}
