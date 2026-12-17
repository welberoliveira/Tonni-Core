using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ClimateCosts
{
    public async Task<Guid> ReleaseCommissionAsync(Guid id, int version, DateOnly due, CancellationToken ct)
    {
        Require(true);
        await LockAsync(ct);
        var cost = await Local(db.ClimateCostEntries).SingleOrDefaultAsync(row => row.Id == id && row.CommissionRuleId != null, ct)
            ?? throw new MissingRecord();
        var state = await CommissionPaymentAsync(cost, ct);
        if (state.Expense is Guid existing) return existing;
        if (cost.Version != version) throw new ConcurrentEdit();
        if (!state.CanRelease) throw new InvalidData("O repasse exige uma comissão ativa e a quitação da cobrança de origem.");
        if (due < cost.OccurredOn || due.Year > 2100) throw new InvalidData("Informe um vencimento a partir da data da comissão.");
        var sourceCenter = state.SourceBill is Guid source
            ? await Local(db.ClimateBills).AsNoTracking().Where(row => row.Id == source)
                .Select(row => new { row.CostCenterId, row.CostCenterName }).SingleOrDefaultAsync(ct) : null;
        var expense = new ClimateBill { CompanyId = cost.CompanyId, BranchId = cost.BranchId, OrderId = cost.OrderId,
            CostCenterId = cost.CostCenterId ?? sourceCenter?.CostCenterId,
            CostCenterName = cost.CostCenterId.HasValue ? cost.Center : sourceCenter?.CostCenterName ?? "",
            CommissionCostId = id, ClientName = "Sem cliente", Kind = ClimateBilling.Expense, Category = Commission,
            Description = cost.Description + " · " + cost.Beneficiary, Amount = cost.Amount, IssuedOn = Today, DueOn = due };
        db.ClimateBills.Add(expense);
        cost.Version++;
        audit.Log(expense.Id, "clima.comissao_repasse");
        await db.SaveChangesAsync(ct);
        return expense.Id;
    }

    internal async Task EnsureCommissionPayableAsync(Guid id, CancellationToken ct)
    {
        if (!await MayPayCommissionAsync(id, ct))
            throw new InvalidData("O repasse exige uma comissão ativa e a quitação da cobrança de origem.");
    }

    internal async Task<bool> MayPayCommissionAsync(Guid id, CancellationToken ct)
    {
        var cost = await Local(db.ClimateCostEntries).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && row.CommissionRuleId != null, ct)
            ?? throw new MissingRecord();
        return !cost.Archived.HasValue && (await CommissionPaymentAsync(cost, ct)).SourceCleared;
    }

    private async Task<ClimateCommissionPayment> CommissionPaymentAsync(ClimateCostEntry cost, CancellationToken ct)
    {
        var state = await CommissionStates(Local(db.ClimateCostEntries).AsNoTracking().Where(row => row.Id == cost.Id))
            .SingleAsync(ct);
        return new(state.SourceBill, state.Expense, CommissionStatuses[state.Status],
            state.SourceCleared && state.Expense is null && state.Cost.Archived is null, state.SourceCleared);
    }

    private IQueryable<CommissionState> CommissionStates(IQueryable<ClimateCostEntry> costs)
    {
        var bills = Local(db.ClimateBills).AsNoTracking();
        var closings = Local(db.ClimateClosingOrders).AsNoTracking().Where(row => row.Active);
        return from cost in costs
               let sourceId = cost.CommissionSourceBillId
                   ?? closings.Where(row => (Guid?)row.OrderId == cost.OrderId).Select(row => (Guid?)row.BillId).FirstOrDefault()
                   ?? bills.Where(row => cost.OrderId.HasValue && row.OrderId == cost.OrderId && row.EventId.HasValue)
                       .OrderByDescending(row => row.SequenceNumber).Select(row => (Guid?)row.Id).FirstOrDefault()
               join source in bills on sourceId equals (Guid?)source.Id into charges
               from source in charges.DefaultIfEmpty()
               join expense in bills on (Guid?)cost.Id equals expense.CommissionCostId into expenses
               from expense in expenses.DefaultIfEmpty()
               let cleared = cost.CommissionBasis == 0 || source != null && source.Cancelled == null && source.Amount == source.Settled
               select new CommissionState
               {
                   Cost = cost, SourceBill = source == null ? null : source.Id, Expense = expense == null ? null : expense.Id,
                   SourceCleared = cleared, Transferred = expense == null ? 0 : expense.Settled,
                   Status = cost.Archived.HasValue ? CommissionArchived : expense != null && expense.Cancelled != null ? CommissionCancelled
                       : expense != null && expense.Amount == expense.Settled ? CommissionPaid
                       : !cleared ? CommissionWaiting : expense == null ? CommissionAvailable : expense.Settled > 0 ? CommissionPartial : CommissionOpen
               };
    }

    private sealed class CommissionState
    {
        public required ClimateCostEntry Cost { get; init; }
        public Guid? SourceBill { get; init; }
        public Guid? Expense { get; init; }
        public bool SourceCleared { get; init; }
        public decimal Transferred { get; init; }
        public required string Status { get; init; }
    }
}
