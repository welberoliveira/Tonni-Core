using System.Data;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed class ClimateMonitoringInvoices(TonniDb db, IDataProtectionProvider protection, TimeProvider clock,
    ClimateMonitoringBillingSettings settings)
{
    public const string Open = "Em aberto";
    public const string Paid = "Paga";
    public const string Expired = "Vencida";
    public const string Review = "Em conferência";
    private const int BatchSize = 25;
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan CheckHistory = TimeSpan.FromDays(45);

    private IQueryable<T> Scoped<T>(IQueryable<T> rows, Guid company, Guid branch) where T : class, IBranchRecord =>
        rows.IgnoreQueryFilters().Where(row => row.CompanyId == company && row.BranchId == branch);

    public async Task<int> GenerateDueAsync(CancellationToken ct, Guid? subscription = null)
    {
        RequireProduct();
        if (string.IsNullOrWhiteSpace(settings.PixKey)) return 0;
        if (settings.PixKeyType is not { } keyType || !ReceivablePix.KeyTypes.ContainsKey(keyType))
            throw new InvalidData("Configure o tipo da chave Pix do Tonni.");
        var key = ReceivablePix.FormatKey(keyType, settings.PixKey);
        var receiver = ReceivablePix.Text(settings.Receiver, "Recebedor Tonni", 25);
        var city = ReceivablePix.Text(settings.City, "Cidade do recebedor", 15);
        var now = clock.GetUtcNow();
        var period = PeriodAt(now);
        var contracts = db.ClimateMonitoringSubscriptions.IgnoreQueryFilters().AsNoTracking();
        var invoices = db.ClimateMonitoringInvoices.IgnoreQueryFilters().AsNoTracking();
        var due = await contracts.Where(row => (!subscription.HasValue || row.Id == subscription) && row.AcceptedAt != null
                && row.EndedAt == null && row.FirstPeriod <= period
                && !invoices.Any(item => item.CompanyId == row.CompanyId && item.BranchId == row.BranchId
                    && item.SubscriptionId == row.Id && item.Period == period))
            .OrderBy(row => row.CompanyId).ThenBy(row => row.BranchId).ThenBy(row => row.Id)
            .Select(row => new { row.Id, row.CompanyId, row.BranchId }).ToArrayAsync(ct);
        var count = 0;
        foreach (var candidate in due)
        {
            await using var transaction = await BeginAsync(ct);
            if (!await DbScope.LockActiveBranchAsync(db, candidate.CompanyId, candidate.BranchId, ct)) continue;
            var row = await Scoped(db.ClimateMonitoringSubscriptions, candidate.CompanyId, candidate.BranchId).AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == candidate.Id && item.AcceptedAt != null && item.EndedAt == null
                    && item.FirstPeriod <= period, ct);
            if (row is null || await Scoped(db.ClimateMonitoringInvoices, row.CompanyId, row.BranchId)
                .AnyAsync(item => item.SubscriptionId == row.Id && item.Period == period, ct)) continue;
            if (!await Scoped(db.ClientUnits, row.CompanyId, row.BranchId).AnyAsync(item => item.Id == row.ClientUnitId && item.Active, ct)
                || !await Scoped(db.ClimateCustomerAccesses, row.CompanyId, row.BranchId).AnyAsync(item => item.Id == row.PayerAccessId
                    && item.ClientUnitId == row.ClientUnitId && item.PlaceId == null && item.RevokedAt == null && item.ActivatedAt != null, ct)) continue;
            var selected = Scoped(db.ClimateMonitoringSubscriptionPoints, row.CompanyId, row.BranchId).Where(item => item.SubscriptionId == row.Id);
            var live = ClimateMonitoringBilling.MonitoringPoints(db, row.CompanyId, row.BranchId, row.ClientUnitId);
            if (await live.CountAsync(item => selected.Any(point => point.SensorId == item.Id), ct) != row.PointCount) continue;
            var invoice = new ClimateMonitoringInvoice
            {
                CompanyId = row.CompanyId, BranchId = row.BranchId, SubscriptionId = row.Id, Period = period,
                DueOn = period.AddMonths(1).AddDays(-1), IssuedAt = now, Amount = row.MonthlyAmount, Receiver = receiver, City = city,
                TransactionId = "CM" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12))[..23]
            };
            invoice.ProtectedKey = Protector(protection, invoice).Protect(key);
            db.ClimateMonitoringInvoices.Add(invoice);
            Record(invoice, "clima.monitoramento_fatura_emitir", now);
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            count++;
        }
        return count;
    }

    public async Task<int> ReconcileAsync(ISolarPixStatement statement, CancellationToken ct, Guid? subscription = null)
    {
        RequireProduct();
        var now = clock.GetUtcNow();
        var after = now - CheckHistory;
        var checkBefore = now - CheckInterval;
        var candidates = await db.ClimateMonitoringInvoices.IgnoreQueryFilters().AsNoTracking().Where(row =>
                (!subscription.HasValue || row.SubscriptionId == subscription) && row.PaidAt == null && row.Review == null
                && row.IssuedAt >= after && row.IssuedAt < now
                && (row.CheckedAt == null || row.CheckedAt < checkBefore))
            .OrderBy(row => row.CheckedAt).ThenBy(row => row.IssuedAt).ThenBy(row => row.Id).Take(BatchSize).ToArrayAsync(ct);
        var paid = 0;
        foreach (var candidate in candidates)
        {
            var received = (await statement.FindAsync(candidate.TransactionId, candidate.IssuedAt, now, ct))
                .Where(row => row.TransactionId == candidate.TransactionId).Take(2).ToArray();
            await using var transaction = await BeginAsync(ct);
            if (!await DbScope.LockActiveBranchAsync(db, candidate.CompanyId, candidate.BranchId, ct)) continue;
            var invoice = await Scoped(db.ClimateMonitoringInvoices, candidate.CompanyId, candidate.BranchId)
                .SingleOrDefaultAsync(row => row.Id == candidate.Id && row.PaidAt == null && row.Review == null, ct);
            if (invoice is null) continue;
            invoice.CheckedAt = now;
            if (received.Length != 0)
            {
                var receipt = received[0];
                var review = received.Length > 1 ? "Há mais de um recebimento para esta fatura." : Check(invoice, receipt, now);
                if (review is null && await db.ClimateMonitoringInvoices.IgnoreQueryFilters()
                    .AnyAsync(row => row.Id != invoice.Id && row.BankReceipt == receipt.EndToEndId, ct))
                    review = "O identificador bancário já foi usado.";
                if (review is null)
                {
                    invoice.PaidAt = receipt.ReceivedAt;
                    invoice.BankReceipt = receipt.EndToEndId;
                    Record(invoice, "clima.monitoramento_fatura_pagar", now);
                    paid++;
                }
                else
                {
                    invoice.Review = review;
                    Record(invoice, "clima.monitoramento_fatura_conferir", now);
                }
            }
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        return paid;
    }

    internal static DateOnly PeriodAt(DateTimeOffset instant)
    {
        var day = ClimateAgenda.LocalDay(instant);
        return new DateOnly(day.Year, day.Month, 1);
    }

    internal static ClimateMonitoringInvoiceView View(ClimateMonitoringInvoice invoice, DateTimeOffset now) =>
        new(invoice.Id, invoice.Period, invoice.DueOn, invoice.Amount, invoice.Receiver,
            invoice.PaidAt.HasValue ? Paid : invoice.Review is not null ? Review : ClimateAgenda.LocalDay(now) > invoice.DueOn ? Expired : Open,
            invoice.PaidAt);

    internal static string Payload(IDataProtectionProvider provider, ClimateMonitoringInvoice invoice)
    {
        try { return ReceivablePix.Payload(Protector(provider, invoice).Unprotect(invoice.ProtectedKey), invoice.Receiver,
            invoice.City, invoice.Amount, invoice.TransactionId); }
        catch (CryptographicException) { throw new ExternalUnavailable("O código Pix está temporariamente indisponível."); }
    }

    private string? Check(ClimateMonitoringInvoice invoice, SolarPixReceipt receipt, DateTimeOffset now)
    {
        if (receipt.EndToEndId is not { Length: 32 } reference || reference[0] != 'E' || !reference.All(char.IsAsciiLetterOrDigit))
            return "O extrato veio sem um identificador bancário válido.";
        if (receipt.HasRefund) return "O extrato indica uma devolução.";
        if (receipt.Amount != invoice.Amount) return "O valor recebido difere do valor da fatura.";
        if (receipt.ReceivedAt < invoice.IssuedAt || receipt.ReceivedAt > now || ClimateAgenda.LocalDay(receipt.ReceivedAt) > invoice.DueOn)
            return "O pagamento está fora do período da fatura.";
        try
        {
            var key = Protector(protection, invoice).Unprotect(invoice.ProtectedKey);
            return string.Equals(key, receipt.Key, StringComparison.OrdinalIgnoreCase) ? null : "A chave do extrato difere da chave do recebedor.";
        }
        catch (CryptographicException) { return "O chaveiro não abriu a chave Pix da fatura."; }
    }

    private static IDataProtector Protector(IDataProtectionProvider provider, ClimateMonitoringInvoice invoice) =>
        provider.CreateProtector("Tonni.Climatizacao.CobrancaMonitoramento.Pix.v1", invoice.CompanyId.ToString("D"), invoice.Id.ToString("D"));

    private void Record(ClimateMonitoringInvoice invoice, string action, DateTimeOffset now) => db.Audit.Add(new Audit
    {
        CompanyId = invoice.CompanyId, BranchId = invoice.BranchId, EntityId = invoice.Id, ActorId = Guid.Empty,
        Action = action, Result = "processado", Created = now
    });

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> BeginAsync(CancellationToken ct) =>
        db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;

    private void RequireProduct()
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
    }
}
