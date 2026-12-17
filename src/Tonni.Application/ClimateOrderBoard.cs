using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateOrderBoardState(int Id, string Key, string Label);
public sealed record ClimateOrderBoardFilter(string? Search, Guid? Technician, DateOnly? From, DateOnly? To,
    int OpenPage = 1, int ScheduledPage = 1, int ActivePage = 1, int PartsPage = 1, int ClosedPage = 1)
{
    public int Page(int state) => state switch
    {
        ClimateOrderBoard.Open => OpenPage,
        ClimateOrderBoard.Scheduled => ScheduledPage,
        ClimateOrderBoard.Active => ActivePage,
        ClimateOrderBoard.Parts => PartsPage,
        _ => ClosedPage
    };
}
public sealed record ClimateOrderBoardItem
{
    public Guid Id { get; init; }
    public ushort Number { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public Guid ClientId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public DateTimeOffset Created { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public bool Archived { get; init; }
    public string Title { get; init; } = "";
    public string Client { get; init; } = "";
    public string? Technician { get; init; }
    public Guid? TechnicianId { get; init; }
    public DateTimeOffset Due { get; init; }
    public DateTimeOffset? Closed { get; init; }
    public int State { get; init; }
    public int PartsWaiting { get; init; }
    public Guid? AppointmentId { get; init; }
    public DateTimeOffset? Starts { get; init; }
    public DateOnly? PlannedOn { get; init; }
    public bool Joint { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ClimateOrderTiming? Timing { get; init; }
    public string Code => RecordCode.Format(Number, RecordCode.OrderPrefix);
    public string? AppointmentPath => AppointmentId is Guid id ? $"{(Joint ? ClimateServiceVisits.Path : "/agenda")}/{id:D}" : null;
}
public sealed record ClimateOrderBoardColumn(ClimateOrderBoardState State, int Count, int Page, int Pages,
    IReadOnlyList<ClimateOrderBoardItem> Orders);
public sealed record ClimateOrderBoardView(IReadOnlyList<ClimateOrderBoardColumn> Columns, int Total);

public sealed class ClimateOrderBoard(TonniDb db, Access access, WorkService work, Product product)
{
    public const string Path = "/ordens/quadro";
    public const string Title = "Quadro de ordens de serviço";
    public const int Open = 1;
    public const int Scheduled = 2;
    public const int Active = 3;
    public const int Parts = 4;
    public const int Closed = 5;
    public const int PageSize = 12;
    public static IReadOnlyList<ClimateOrderBoardState> States { get; } =
    [
        new(Open, "abertas", "Aberta"), new(Scheduled, "agendadas", "Agendada"), new(Active, "atendimento", "Em atendimento"),
        new(Parts, "pecas", "Aguardando peça"), new(Closed, "concluidas", "Concluída")
    ];

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public async Task<ClimateOrderBoardView> ReadAsync(ClimateOrderBoardFilter filter, CancellationToken ct)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        var orders = work.Visible().AsNoTracking().Where(row => !row.Archived);
        if (filter.Technician.HasValue) orders = orders.Where(row => row.AssignedId == filter.Technician);
        if (filter.From is { Year: < 2000 or > 2100 } || filter.To is { Year: < 2000 or > 2100 } || filter.From > filter.To)
            throw new InvalidData("Confira o período dos prazos da ordem.");
        if (filter.From is DateOnly from)
        {
            var start = WorkService.StartOfDueDay(from);
            orders = orders.Where(row => row.Due >= start);
        }
        if (filter.To is DateOnly to)
        {
            var end = WorkService.StartOfDueDay(to.AddDays(1));
            orders = orders.Where(row => row.Due < end);
        }

        var rows = Cards(orders);
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, RecordCode.OrderPrefix);
            var legacyPattern = RecordCode.LegacyIdPrefix(term, RecordCode.OrderPrefix) is { } fragment ? fragment + "%" : null;
            rows = rows.Where(row => row.Number == number || legacyPattern != null && EF.Functions.Like(row.Id.ToString().Replace("-", ""), legacyPattern)
                || row.Title.Contains(term) || row.Client.Contains(term));
        }

        var counts = await rows.GroupBy(row => row.State).Select(group => new { State = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.State, row => row.Count, ct);
        var columns = new List<ClimateOrderBoardColumn>(States.Count);
        foreach (var state in States)
        {
            var count = counts.GetValueOrDefault(state.Id);
            var pages = Math.Max(1, (count + PageSize - 1) / PageSize);
            var page = Math.Clamp(filter.Page(state.Id), 1, pages);
            var column = rows.Where(row => row.State == state.Id);
            var sorted = state.Id == Closed ? column.OrderByDescending(row => row.Closed).ThenByDescending(row => row.Number)
                : column.OrderBy(row => row.Due).ThenBy(row => row.Number);
            var items = count == 0 ? [] : await sorted.Skip((page - 1) * PageSize).Take(PageSize).ToArrayAsync(ct);
            columns.Add(new(state, count, page, pages, items));
        }
        return new(columns, counts.Values.Sum());
    }

    internal IQueryable<ClimateOrderBoardItem> Cards(IQueryable<WorkOrder> orders)
    {
        var now = DateTimeOffset.UtcNow;
        var appointments = Local(db.ClimateVisits).AsNoTracking().Where(row => row.Cancelled == null);
        var groups = Local(db.ClimateServiceVisits).AsNoTracking().Where(row => row.Cancelled == null);
        if (!access.Unit.Administrator)
        {
            var technician = access.User.Id;
            appointments = appointments.Where(row => row.TechnicianId == technician);
            groups = groups.Where(row => row.TechnicianId == technician);
        }
        var members = Local(db.ClimateServiceVisitOrders).AsNoTracking().Where(row => row.Released == null);
        var requirements = Local(db.ClimateOrderPartNeeds).AsNoTracking().Where(row => row.Closed == null);
        var executions = Local(db.WorkEvents).AsNoTracking().Where(row => row.Stage == "ordens");
        return from order in orders
               join unit in Local(db.ClientUnits).AsNoTracking() on order.ClientUnitId equals unit.Id
               join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
               join person in db.Accounts.AsNoTracking() on order.AssignedId equals person.Id into people
               from person in people.DefaultIfEmpty()
               join individual in appointments on order.Id equals individual.OrderId into individualAppointments
               from individual in individualAppointments.DefaultIfEmpty()
               join member in members on order.Id equals member.OrderId into visitMembers
               from member in visitMembers.DefaultIfEmpty()
               join joint in groups on member.VisitId equals joint.Id into groupedAppointments
               from joint in groupedAppointments.DefaultIfEmpty()
               let needs = requirements.Count(row => row.OrderId == order.Id)
               select new ClimateOrderBoardItem
               {
                   Id = order.Id, Number = order.SequenceNumber, Title = order.Title, Client = client.Name, TechnicianId = order.AssignedId,
                   ClientId = unit.Id, Created = order.Created, Archived = order.Archived,
                   Technician = person == null ? null : person.Name, Due = order.Due, Closed = order.Closed, PartsWaiting = needs,
                   AppointmentId = joint != null ? joint.Id : individual != null ? individual.Id : null,
                   Starts = joint != null ? joint.Starts : individual != null ? individual.Starts : null,
                   PlannedOn = joint != null ? joint.PlannedOn : null, Joint = joint != null,
                   Timing = order.ClimateTimingPriority == null ? null : new ClimateOrderTiming(order.ClimateTimingPriority!,
                       order.ClimateEvidenceVersion ?? 0, order.ClimateArrivalDue, order.ClimateArrivedAt, order.ClimateResolutionDue,
                       order.ClimateResolvedAt, order.Closed.HasValue || order.Archived, now),
                   State = order.Closed.HasValue ? Closed : needs > 0 ? Parts
                       : (order.ClimateArrivedAt.HasValue || joint != null && joint.Arrived.HasValue || executions.Any(row => row.OrderId == order.Id)) ? Active
                       : joint != null || individual != null ? Scheduled : Open
               };
    }
}
