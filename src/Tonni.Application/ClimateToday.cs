using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateTodayOrder
{
    public Guid Id { get; init; }
    public ushort Sequence { get; init; }
    public required string Title { get; init; }
    public required string Client { get; init; }
    public DateTimeOffset Due { get; init; }
    public DateTimeOffset? Starts { get; init; }
    public Guid? AppointmentId { get; init; }
    public bool SharedAppointment { get; init; }
    public bool Executed { get; init; }
    public bool Closed { get; init; }

    public string Code => RecordCode.Format(Sequence, RecordCode.OrderPrefix);
    public DateOnly Day => WorkService.DueDay(Due);
    public string Status => Closed ? "Concluída" : Executed ? "Execução registrada" : "A executar";
    public string? AppointmentPath => AppointmentId is Guid id
        ? $"{(SharedAppointment ? ClimateServiceVisits.Path : "/agenda")}/{id:D}" : null;
}

public sealed record ClimateTodayOrders(IReadOnlyList<ClimateTodayOrder> Rows, int Total, int Page, int Pages);
public sealed record ClimateTodayAlarm(Guid Id, string Name, string Sensor, string Room, decimal? Temperature, string Unit,
    DateTimeOffset Triggered);
public sealed record ClimateTodayRoutine(Guid Id, string Name, string Equipment, DateOnly Day);

public sealed record ClimateTodayView(DateOnly Day, ClimateTodayOrders Today, ClimateTodayOrders Pending,
    IReadOnlyList<ClimateTodayAlarm> Alarms, int AlarmCount, IReadOnlyList<ClimateTodayRoutine> Routines, int RoutineCount,
    bool ShowFirstSteps);

public sealed class ClimateToday(TonniDb db, Product product, Access access, WorkService work, ClimatePlans plans,
    ClimateMonitoring monitoring, TimeProvider? clock = null)
{
    public const string Path = "/hoje";
    public const string Title = "Hoje";
    public const int OrderPageSize = 12;
    private const int AttentionLimit = 6;

    public async Task<ClimateTodayView> ReadAsync(int todayPage, int pendingPage, CancellationToken ct)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (todayPage is < 1 or > 10000 || pendingPage is < 1 or > 10000)
            throw new InvalidData("Informe uma página válida para as ordens.");

        var day = ClimateAgenda.LocalDay((clock ?? TimeProvider.System).GetUtcNow());
        var start = WorkService.StartOfDueDay(day);
        var end = WorkService.StartOfDueDay(day.AddDays(1));
        var orders = work.Visible().AsNoTracking().Where(row => !row.Archived);
        var executions = Scope(db.WorkEvents).AsNoTracking().Where(row => row.Stage == "ordens" && !row.Held);
        var todaysOrders = orders.Where(row => row.Due >= start && row.Due < end);
        var pendingOrders = orders.Where(row => row.Due < start && row.Closed == null
            && !executions.Any(entry => entry.OrderId == row.Id));
        var appointments = Scope(db.ClimateVisits).AsNoTracking().Where(row => row.Cancelled == null);
        var members = Scope(db.ClimateServiceVisitOrders).AsNoTracking().Where(row => row.Released == null);
        var groups = Scope(db.ClimateServiceVisits).AsNoTracking().Where(row => row.Cancelled == null);
        if (!access.Unit.Administrator)
        {
            var technician = access.User.Id;
            appointments = appointments.Where(row => row.TechnicianId == technician);
            groups = groups.Where(row => row.TechnicianId == technician);
        }

        IQueryable<ClimateTodayOrder> Summaries(IQueryable<WorkOrder> selection) =>
            from order in selection
            join unit in Scope(db.ClientUnits).AsNoTracking() on order.ClientUnitId equals unit.Id
            join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
            join appointment in appointments on order.Id equals appointment.OrderId into appointmentsForOrder
            from appointment in appointmentsForOrder.DefaultIfEmpty()
            join link in members on order.Id equals link.OrderId into groupMemberships
            from link in groupMemberships.DefaultIfEmpty()
            join groupVisit in groups on link.VisitId equals groupVisit.Id into visits
            from groupVisit in visits.DefaultIfEmpty()
            select new ClimateTodayOrder
            {
                Id = order.Id, Sequence = order.SequenceNumber, Title = order.Title, Client = client.Name, Due = order.Due,
                Starts = groupVisit != null ? groupVisit.Starts : appointment != null ? appointment.Starts : null,
                AppointmentId = groupVisit != null ? groupVisit.Id : appointment != null ? appointment.Id : null,
                SharedAppointment = groupVisit != null, Closed = order.Closed != null,
                Executed = executions.Any(entry => entry.OrderId == order.Id)
            };

        var today = await PageAsync(todaysOrders, Summaries(todaysOrders)
            .OrderBy(row => row.Starts == null).ThenBy(row => row.Starts).ThenBy(row => row.Sequence), todayPage, ct);
        var pending = await PageAsync(pendingOrders, Summaries(pendingOrders)
            .OrderBy(row => row.Due).ThenBy(row => row.Sequence), pendingPage, ct);
        var alarms = monitoring.ActiveOperationalAlarms();
        var alarmCount = await alarms.CountAsync(ct);
        var latestAlarms = await alarms.OrderByDescending(row => row.Alarm.Triggered).ThenByDescending(row => row.Alarm.Id).Take(AttentionLimit)
            .Select(row => new ClimateTodayAlarm(row.Alarm.Id, row.Alarm.RuleName, row.Sensor, row.Room,
                row.Alarm.Temperature, row.Alarm.Unit, row.Alarm.Triggered)).ToArrayAsync(ct);
        var routines = plans.OverdueRoutines(day);
        var routineCount = await routines.CountAsync(ct);
        var nextRoutines = await routines.OrderBy(row => row.NextDay).ThenBy(row => row.Id).Take(AttentionLimit)
            .Select(row => new ClimateTodayRoutine(row.Id, row.Name, row.Equipment, row.NextDay)).ToArrayAsync(ct);
        var firstSteps = access.Unit.Administrator && ClimatePermissions.CanManageClients(access.Unit)
            && !await Scope(db.ClientUnits).AnyAsync(row => row.Active, ct);
        return new(day, today, pending, latestAlarms, alarmCount, nextRoutines, routineCount, firstSteps);
    }

    private IQueryable<T> Scope<T>(IQueryable<T> query) where T : class, IBranchRecord =>
        query.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private static async Task<ClimateTodayOrders> PageAsync(IQueryable<WorkOrder> source, IQueryable<ClimateTodayOrder> summaries,
        int requested, CancellationToken ct)
    {
        var count = await source.CountAsync(ct);
        var pages = Math.Max(1, (count + OrderPageSize - 1) / OrderPageSize);
        var page = Math.Min(requested, pages);
        var rows = count == 0 ? [] : await summaries.Skip((page - 1) * OrderPageSize).Take(OrderPageSize).ToArrayAsync(ct);
        return new(rows, count, page, pages);
    }
}
