using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstWorkDayTotals(DateOnly Through, int WorkersWithPlannedDays, int PlannedDays, int AbsenceDays,
    int AbsenceDaysWithoutSchedule)
{
    public decimal? Rate => PlannedDays > 0 ? decimal.Round(100m * AbsenceDays / PlannedDays, 2) : null;
}

internal enum SstWorkDayStatus : byte { WithoutSchedule, Off, Planned, OutsidePeriod }

public sealed partial class SstWorkSchedules
{
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    internal static async Task<WorkDayPlan> ReadPlanAsync(TonniDb db, Access access, SstCertificateFilter filter,
        DateOnly firstDay, DateOnly through, CancellationToken ct)
    {
        IQueryable<T> Local<T>(IQueryable<T> set) where T : IBranchRecord =>
            set.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
        var plan = new WorkDayPlan(firstDay, through);
        if (through < firstDay) return plan;
        var groups = Local(db.SstGroupWorkers);
        var sites = SstEmployerScope.Sites(db, access, filter.Employer, filter.EmployerGroup, filter.Site);
        var periods = from schedule in Local(db.SstWorkSchedules.AsNoTracking())
                      join worker in Local(db.SstWorkers.AsNoTracking()) on schedule.WorkerId equals worker.Id
                      join site in sites on schedule.EstablishmentId equals site.Id
                      where schedule.Active && schedule.StartsOn <= through && schedule.EndsOn >= firstDay
                          && (filter.Worker == null || worker.Id == filter.Worker)
                          && (filter.Group == null || groups.Any(link => link.WorkerId == worker.Id && link.GroupId == filter.Group))
                      select new { Schedule = schedule, worker.AdmittedOn };
        var rows = await periods.Take(20001).ToArrayAsync(ct);
        if (rows.Length > 20000) throw new InvalidData("Reduza o período ou selecione um estabelecimento para apurar até 20.000 jornadas.");
        if (rows.Length == 0) return plan;
        var legs = await (from item in Local(db.SstWorkerTransferItems.AsNoTracking())
                          join transfer in Local(db.SstWorkerTransfers.AsNoTracking()) on item.TransferId equals transfer.Id
                          where periods.Any(row => row.Schedule.WorkerId == item.DestinationWorkerId || row.Schedule.WorkerId == item.SourceWorkerId)
                          select new { item.SourceWorkerId, item.DestinationWorkerId, transfer.Created }).ToArrayAsync(ct);
        var entries = legs.ToLookup(row => row.DestinationWorkerId, row => LocalDay(row.Created));
        var exits = legs.ToLookup(row => row.SourceWorkerId, row => LocalDay(row.Created));
        foreach (var (schedule, admission) in rows.Select(row => (row.Schedule, row.AdmittedOn)))
        {
            var begin = Math.Max(schedule.StartsOn.DayNumber, admission?.DayNumber ?? firstDay.DayNumber);
            var end = schedule.EndsOn.DayNumber;
            if (entries.Contains(schedule.WorkerId)) begin = Math.Max(begin, entries[schedule.WorkerId].Max().DayNumber);
            if (exits.Contains(schedule.WorkerId)) end = Math.Min(end, exits[schedule.WorkerId].Min().DayNumber - 1);
            plan.Add(schedule.WorkerId, begin, end, schedule.Weekdays, ReadExceptions(schedule.Exceptions));
        }
        return plan;
    }

    private static DateOnly LocalDay(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, SaoPaulo).DateTime);

    internal sealed class WorkDayPlan(DateOnly from, DateOnly through)
    {
        private readonly Dictionary<Guid, SstWorkDayStatus[]> calendars = [];
        private readonly HashSet<Guid> workersWithExpectedDays = [];
        private int planned;
        private int lost;
        private int outside;

        private SstWorkDayStatus[] Calendar(Guid worker)
        {
            if (!calendars.TryGetValue(worker, out var calendar))
                calendars.Add(worker, calendar = new SstWorkDayStatus[through.DayNumber - from.DayNumber + 1]);
            return calendar;
        }

        public SstWorkDayTotals Totals() => new(through, workersWithExpectedDays.Count, planned, lost, outside);

        public SstWorkDayStatus RecordAbsence(Guid worker, int day)
        {
            if (day < from.DayNumber || day > through.DayNumber) return SstWorkDayStatus.OutsidePeriod;
            var plannedDay = calendars.TryGetValue(worker, out var calendar) ? calendar[day - from.DayNumber] : SstWorkDayStatus.WithoutSchedule;
            if (plannedDay == SstWorkDayStatus.Planned) lost++;
            if (plannedDay == SstWorkDayStatus.WithoutSchedule) outside++;
            return plannedDay;
        }

        internal void Add(Guid worker, int beginning, int end, byte weekdays, ScheduleExceptions exceptions)
        {
            var first = Math.Max(from.DayNumber, beginning);
            var last = Math.Min(through.DayNumber, end);
            if (last < first) return;
            var calendar = Calendar(worker);
            var off = exceptions.Off.ToHashSet();
            var extra = exceptions.Extra.ToHashSet();
            for (var value = first; value <= last; value++)
            {
                var index = value - from.DayNumber;
                var date = DateOnly.FromDayNumber(value);
                var works = !off.Contains(date) && ((weekdays & (1 << (int)date.DayOfWeek)) != 0 || extra.Contains(date));
                if (works && calendar[index] != SstWorkDayStatus.Planned)
                {
                    planned++;
                    workersWithExpectedDays.Add(worker);
                }
                if (calendar[index] != SstWorkDayStatus.Planned) calendar[index] = works ? SstWorkDayStatus.Planned : SstWorkDayStatus.Off;
            }
        }
    }
}
