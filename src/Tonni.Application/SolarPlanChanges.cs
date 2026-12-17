using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarPlanUpgrade(Guid FromInvoice, int FromVersion, string PreviousPlan, string PreviousNumber,
    decimal PreviousMonthly, decimal NewMonthly, DateOnly CycleStart, DateOnly PayOn, DateOnly Through,
    int DaysRemaining, int CycleDays, decimal Amount);

internal static class SolarPlanChanges
{
    internal static IQueryable<SolarPlanInvoice> PaidPeriods(IQueryable<SolarPlanInvoice> invoices) =>
        invoices.Where(row => row.ConfirmedAt != null && row.AccessEndedAt == null && row.ReplacedAt == null);

    internal static IQueryable<SolarPlanInvoice> Current(IQueryable<SolarPlanInvoice> invoices, DateOnly day) =>
        PaidPeriods(invoices).Where(row => row.StartsOn <= day && row.EndsBefore > day)
            .OrderByDescending(row => row.StartsOn);

    internal static SolarPlanUpgrade? Quote(SolarPlanInvoice? current, SolarPlanOffer offer, DateOnly day, string prefix = "FS")
    {
        if (current?.StartsOn is not DateOnly start || current.EndsBefore is not DateOnly end) return null;

        var earlier = Read(current.UpgradeTerms);
        var monthly = earlier?.NewMonthly ?? current.Amount;
        var cycleStart = earlier?.CycleStart ?? start;
        var cycleDays = end.DayNumber - cycleStart.DayNumber;
        var remaining = end.DayNumber - day.DayNumber;
        if (offer.MonthlyPrice <= monthly || current.OfferCode == offer.Code || remaining <= 0 || remaining > cycleDays)
            return null;

        var amount = decimal.Round((offer.MonthlyPrice - monthly) * remaining / cycleDays, 2, MidpointRounding.AwayFromZero);
        return amount == 0 ? null : new(current.Id, current.Version, current.PlanName, RecordCode.Format(current.Number, prefix),
            monthly, offer.MonthlyPrice, cycleStart, day, end.AddDays(-1), remaining, cycleDays, amount);
    }

    internal static async Task<(DateOnly Starts, DateOnly EndsBefore)> ApplyAsync(IQueryable<SolarPlanInvoice> invoices,
        SolarPlanInvoice invoice, DateOnly paidOn, DateTimeOffset when, CancellationToken ct)
    {
        var today = SolarPlanPortal.Today(when);
        var terms = Read(invoice.UpgradeTerms);
        if (terms is null)
        {
            var starts = await SolarPlanPortal.NextPeriodAsync(invoices, today, ct);
            return (starts, starts.AddMonths(1));
        }

        if (paidOn != terms.PayOn || today > terms.Through)
            throw new InvalidData("O Pix da troca vale para a data da fatura e deve ser confirmado antes do fim do ciclo. Confira o recebimento antes de conciliar.");
        var previous = await Current(invoices, today).SingleOrDefaultAsync(row => row.Id == invoice.UpgradeFromId, ct);
        if (previous is null || previous.Version != terms.FromVersion || previous.EndsBefore != terms.Through.AddDays(1))
            throw new ConcurrentEdit("A vigência do plano anterior mudou. Confira o recebimento antes de conciliar.");

        previous.ReplacedAt = when;
        previous.Version++;
        return (paidOn, terms.Through.AddDays(1));
    }

    internal static SolarPlanUpgrade? Read(string? json) => json is null ? null : JsonSerializer.Deserialize<SolarPlanUpgrade>(json);
}
