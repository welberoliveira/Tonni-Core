using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class SolarPlanPortal
{
    public async Task<bool> MayUseExtinguisherOperationsAsync(CancellationToken ct)
    {
        if (!IsExtinguisher) throw new MissingRecord();
        if (access.Current is null) return true;
        var today = Today(clock.GetUtcNow());
        var accessState = await Invoices.AsNoTracking().Where(row => row.ConfirmedAt != null)
            .MaxAsync(row => (int?)(row.StartsOn <= today && row.EndsBefore > today && row.AccessEndedAt == null && row.ReplacedAt == null ? 1 : 0), ct);
        return accessState is null or 1;
    }

    public Task<bool> WithdrawExtinguisherCancellationAsync(Guid id, int version, CancellationToken ct) =>
        IsExtinguisher ? WithdrawCancellationAsync(id, version, ct) : throw new MissingRecord();

    public Task<bool> WithdrawCancellationAsync(Guid id, int version, CancellationToken ct)
    {
        if (!SchedulesCancellation) throw new MissingRecord();
        return WriteAsync(async () =>
        {
            var invoice = await Invoices.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
            if (invoice.RenewalCancelledAt is not DateTimeOffset scheduled) return false;
            var today = Today(clock.GetUtcNow());
            if (invoice.Version != version || !CurrentCancelledPeriod(invoice, today))
                throw new ConcurrentEdit("O cancelamento pode ser retirado durante uma vigência paga. Confira a assinatura atual.");
            var periods = await SolarPlanChanges.PaidPeriods(Invoices).Where(row => row.EndsBefore > today && row.RenewalCancelledAt == scheduled)
                .ToArrayAsync(ct);
            foreach (var period in periods)
            {
                period.RenewalCancelledAt = null;
                period.Version++;
                audit.Log(period.Id, AuditAction(db.ProductSlug, "retirar_cancelamento"));
            }
            return true;
        }, ct);
    }

    private async Task SchedulePaidPeriodCancellationAsync(SolarPlanInvoice current, DateTimeOffset now, DateOnly today, CancellationToken ct)
    {
        var pending = await Invoices.Where(row => row.ConfirmedAt == null && row.CancelledAt == null).ToArrayAsync(ct);
        if (pending.Any(row => row.PixReview != null))
            throw new ConcurrentEdit("Há um pagamento em conferência. Fale com o faturamento antes de cancelar a assinatura.");

        var upcoming = await SolarPlanChanges.PaidPeriods(Invoices).Where(row => row.StartsOn > today).ToArrayAsync(ct);
        foreach (var period in upcoming.Prepend(current))
        {
            period.RenewalCancelledAt = now;
            period.Version++;
            audit.Log(period.Id, AuditAction(db.ProductSlug, "cancelar"));
        }
        foreach (var invoice in pending)
        {
            invoice.CancelledAt = now;
            invoice.Version++;
            audit.Log(invoice.Id, AuditAction(db.ProductSlug, "fatura_cancelar"));
        }
    }

    private static bool CurrentCancelledPeriod(SolarPlanInvoice row, DateOnly today) => row.RenewalCancelledAt.HasValue
        && row.ConfirmedAt.HasValue && row.AccessEndedAt is null && row.ReplacedAt is null && row.StartsOn <= today && row.EndsBefore > today;

    private async Task RevalidateSubscriptionManagerAsync(CancellationToken ct)
    {
        var member = await (from row in db.Memberships.AsNoTracking()
                            join branch in db.Branches.AsNoTracking() on row.BranchId equals branch.Id
                            where row.CompanyId == access.CompanyId && branch.CompanyId == row.CompanyId && row.BranchId == access.BranchId
                                && row.AccountId == access.User.Id && row.Active && branch.Headquarters && branch.Active
                            select new { row.Role, row.Permissions }).SingleOrDefaultAsync(ct);
        if (member is null || member.Role != Roles.Administrator || !member.Permissions.Contains(Permission.Finance))
            throw new AccessDenied();
    }
}
