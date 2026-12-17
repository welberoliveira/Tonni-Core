using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed class ClimateMonthlyBills(TonniDb db, AccessService access, ClimateBilling billing, Product product)
{
    public const string Kind = "clima.gerar_mensalidade";
    internal sealed record ScheduledMonth(DateOnly Due, decimal Amount, Guid? RenewalId);

    internal static async Task<ScheduledMonth?> NextAsync(TonniDb db, ClimateContract contract, CancellationToken ct)
    {
        if (!contract.Active) return null;
        var renewals = await Terms(db, contract).OrderBy(row => row.StartsOn)
            .Select(row => new { row.Id, row.StartsOn, row.EndsOn, row.MonthlyValue }).ToArrayAsync(ct);
        if (contract.MonthlyValue is not > 0 && renewals.All(row => row.MonthlyValue is not > 0)) return null;
        var last = await db.ClimateBills.AsNoTracking().Where(row => row.CompanyId == contract.CompanyId && row.BranchId == contract.BranchId
            && row.ContractId == contract.Id && row.Competence.HasValue).OrderByDescending(row => row.Competence)
            .Select(row => row.Competence).FirstOrDefaultAsync(ct);
        if (last is { Year: 9999, Month: 12 }) return null;
        var minimum = last?.AddMonths(1) ?? contract.StartsOn;
        var anchor = contract.BillingDay ?? contract.StartsOn.Day;
        var originalEnd = renewals.Length == 0 ? contract.EndsOn : renewals[0].StartsOn.AddDays(-1);
        var initial = Find(contract.StartsOn, originalEnd, contract.MonthlyValue, null);
        if (initial is not null) return initial;
        foreach (var renewal in renewals)
        {
            var next = Find(renewal.StartsOn, renewal.EndsOn, renewal.MonthlyValue, renewal.Id);
            if (next is not null) return next;
        }
        return null;

        ScheduledMonth? Find(DateOnly start, DateOnly end, decimal? amount, Guid? renewalId)
        {
            if (amount is null or <= 0) return null;
            start = start > minimum ? start : minimum;
            if (start > end) return null;
            var month = new DateOnly(start.Year, start.Month, 1);
            DateOnly On(DateOnly value) => value.AddDays(Math.Min(anchor, DateTime.DaysInMonth(value.Year, value.Month)) - 1);
            var due = On(month);
            if (due < start)
            {
                if (month is { Year: 9999, Month: 12 }) return null;
                due = On(month.AddMonths(1));
            }
            return due <= end ? new(due, amount.Value, renewalId) : null;
        }
    }

    internal static Task<bool> HasPositiveAmountAsync(TonniDb db, ClimateContract contract, CancellationToken ct) =>
        contract.MonthlyValue is > 0 ? Task.FromResult(true) : Terms(db, contract).AnyAsync(row => row.MonthlyValue > 0, ct);

    private static IQueryable<ClimateContractRenewal> Terms(TonniDb db, ClimateContract contract) =>
        db.ClimateContractRenewals.AsNoTracking().Where(row => row.CompanyId == contract.CompanyId && row.BranchId == contract.BranchId
            && row.ContractId == contract.Id);

    internal static async Task ScheduleAsync(TonniDb db, ClimateContract contract, CancellationToken ct)
    {
        contract.BillingJobId = null;
        if (!contract.BillingOwnerId.HasValue || await NextAsync(db, contract, ct) is not { Due: var due }) return;
        var now = DateTimeOffset.UtcNow;
        var queued = new QueuedJob { CompanyId = contract.CompanyId, BranchId = contract.BranchId, Kind = Kind,
            Payload = JsonSerializer.Serialize(new { contract = contract.Id, due }),
            Available = due <= ClimateAgenda.LocalDay(now) ? now : ClimateAgenda.At(due, TimeOnly.MinValue) };
        db.Jobs.Add(queued);
        contract.BillingJobId = queued.Id;
    }

    public async Task<Guid?> ProcessAsync(QueuedJob job, CancellationToken ct)
    {
        if (product.Slug != "climatizacao" || job.Kind != Kind) throw new AccessDenied();
        using var payload = JsonDocument.Parse(job.Payload);
        var id = payload.RootElement.GetProperty("contract").GetGuid();
        var due = DateOnly.ParseExact(payload.RootElement.GetProperty("due").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) throw new AccessDenied();
        var contract = await db.ClimateContracts.IgnoreQueryFilters().SingleOrDefaultAsync(row => row.Id == id && row.CompanyId == job.CompanyId
            && row.BranchId == job.BranchId && row.Active && row.BillingJobId == job.Id, ct);
        if (contract?.BillingOwnerId is not Guid owner || due > ClimateBilling.Today) return null;
        await access.ResolveBranchAutomationAsync(owner, job.CompanyId, job.BranchId, ct, requireFinance: true);
        return await billing.GenerateMonthAsync(contract, due, true, ct);
    }
}
