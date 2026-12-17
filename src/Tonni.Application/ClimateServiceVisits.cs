using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateServiceVisitInput(Guid Operation, Guid Client, Guid Place, Guid? Technician, DateOnly Day,
    TimeOnly? Time, int? Minutes, Guid[]? Orders, Guid[]? Equipment, string? Note, int Version = 0);
public sealed record ClimateServiceVisitFinish(int Version, string? Signer, string? Conclusion, string? Signature);
public sealed record ClimateServiceVisitFilter(string? State = null, string? Search = null, int Page = 1, int Size = 30);
public sealed record ClimateServiceVisitCounter(string Key, string Label, int Count);
public sealed record ClimateServiceVisitList(IReadOnlyList<ClimateServiceVisitHeader> Rows, IReadOnlyList<ClimateServiceVisitCounter> Counters,
    int Page, int Size, int Total);
public sealed record ClimateServiceVisitHeader
{
    public Guid Id { get; init; }
    public ushort Sequence { get; init; }
    public Guid ClientId { get; init; }
    public required string Client { get; init; }
    public Guid PlaceId { get; init; }
    public required string Place { get; init; }
    public Guid? TechnicianId { get; init; }
    public string? Technician { get; init; }
    public DateOnly Day { get; init; }
    public DateTimeOffset? Starts { get; init; }
    public DateTimeOffset? Ends { get; init; }
    public DateTimeOffset? Arrived { get; init; }
    public DateTimeOffset? Closed { get; init; }
    public DateTimeOffset? Cancelled { get; init; }
    public required string Note { get; init; }
    public bool Automatic { get; init; }
    public string? Signer { get; init; }
    public string? Conclusion { get; init; }
    public int Version { get; init; }
    public int EquipmentCount { get; init; }
    public string Code => RecordCode.Format(Sequence, ClimateServiceVisits.Prefix);
    public string State => Cancelled.HasValue ? "Cancelada" : Closed.HasValue ? "Concluída" : Arrived.HasValue ? "Em atendimento"
        : Starts.HasValue ? "Agendada" : "Planejada";
}
public sealed record ClimateServiceVisitMember(Guid OrderId, ushort Number, string Title, Guid EquipmentId, string Equipment,
    bool Executed, bool Archived, DateOnly Due)
{
    public string Code => RecordCode.Format(Number, RecordCode.OrderPrefix);
    public bool CanOpenOrder { get; init; }
}
public sealed record ClimateServiceVisitDetail(ClimateServiceVisitHeader Visit, IReadOnlyList<ClimateServiceVisitMember> Members,
    bool MayArrive, bool MayClose);
public sealed record ClimateServiceVisitOption(Guid Id, Guid Client, Guid Place, string Label);
public sealed record ClimateServiceVisitOptions(IReadOnlyList<ClimateChoice> Clients, IReadOnlyList<ClimateServiceVisitOption> Places,
    IReadOnlyList<RecordedVisitOption> Equipment, IReadOnlyList<ClimateServiceVisitOption> Orders, IReadOnlyList<ClimateChoice> Technicians);

public sealed partial class ClimateServiceVisits(TonniDb db, Access access, AccessService audit, Product product,
    WorkService work, ClimatePlans plans, ClimateAgenda agenda, ClimateVisitRegistration registration, FileVerification verification,
    TimeProvider? clock = null)
{
    public const string Path = "/agenda/visitas";
    public const string Prefix = "VT";
    public const string OpenState = "abertas";
    public const string ClosedState = "concluidas";
    public const string CancelledState = "canceladas";
    public const int DefaultSize = 30;
    private const int SelectionLimit = 100;
    public static IReadOnlyList<int> Sizes { get; } = [10, 25, 30, 50, 100];
    public static IReadOnlyDictionary<string, string> States { get; } = new Dictionary<string, string>
    {
        [""] = "Todas", [OpenState] = "Abertas", [ClosedState] = "Concluídas", [CancelledState] = "Canceladas"
    };

    public bool Manage => access.Unit.Administrator;
    public bool MayEdit => ClimatePermissions.CanManageAgenda(access.Unit) && ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersEdit);
    public bool MayPlan => MayEdit || ClimatePermissions.CanManageAgenda(access.Unit) && ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersCreate);
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private DateTimeOffset Now => (clock ?? TimeProvider.System).GetUtcNow();

    private void Require(bool manager = false)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        ClimatePermissions.RequireAgenda(access.Unit);
        if (manager && !MayPlan) throw new AccessDenied();
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord => Scope(rows, Company, Branch);
    private static IQueryable<T> Scope<T>(IQueryable<T> rows, Guid company, Guid branch) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == company && row.BranchId == branch);

    private IQueryable<ClimateServiceVisit> Visible()
    {
        Require();
        var manager = Manage;
        var user = access.User.Id;
        return Local(db.ClimateServiceVisits).Where(row => manager || row.TechnicianId == user);
    }

    private IQueryable<ClimateServiceVisitHeader> Headers()
    {
        var links = Local(db.ClimateServiceVisitOrders);
        var equipment = Local(db.ClimateOrderEquipment);
        return from visit in Visible().AsNoTracking()
               join unit in Local(db.ClientUnits) on visit.ClientUnitId equals unit.Id
               join client in db.Clients on unit.ClientId equals client.Id
               join place in Local(db.ClimatePlaces) on visit.PlaceId equals place.Id
               join user in db.Accounts on visit.TechnicianId equals (Guid?)user.Id into technicians
               from technician in technicians.DefaultIfEmpty()
               select new ClimateServiceVisitHeader
               {
                   Id = visit.Id, Sequence = visit.SequenceNumber, ClientId = unit.Id, Client = client.Name, PlaceId = place.Id, Place = place.Name,
                   TechnicianId = visit.TechnicianId, Technician = technician == null ? null : technician.Name,
                   Day = visit.PlannedOn, Starts = visit.Starts, Ends = visit.Ends, Arrived = visit.Arrived, Closed = visit.Closed,
                   Cancelled = visit.Cancelled, Note = visit.Note, Automatic = visit.Automatic, Signer = visit.Signer, Conclusion = visit.Conclusion,
                   Version = visit.Version, EquipmentCount =
                       (from link in links join asset in equipment on link.OrderId equals asset.OrderId
                        where link.VisitId == visit.Id && (link.Released == null || visit.Cancelled != null && link.Released == visit.Cancelled)
                        select asset.EquipmentId).Distinct().Count()
               };
    }

    public async Task<ClimateServiceVisitList> ListAsync(ClimateServiceVisitFilter filter, CancellationToken ct)
    {
        var state = filter.State ?? "";
        if (!States.ContainsKey(state) || filter.Page is < 1 or > 10000 || !Sizes.Contains(filter.Size))
            throw new InvalidData("Confira a situação e a paginação das visitas.");
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        var rows = Headers();
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, Prefix);
            rows = rows.Where(row => row.Sequence == number || row.Client.Contains(term) || row.Place.Contains(term));
        }
        var all = await rows.CountAsync(ct);
        var opened = await rows.CountAsync(row => row.Closed == null && row.Cancelled == null, ct);
        var closed = await rows.CountAsync(row => row.Closed != null, ct);
        var cancelled = all - opened - closed;
        var filtered = state switch
        {
            OpenState => rows.Where(row => row.Closed == null && row.Cancelled == null),
            ClosedState => rows.Where(row => row.Closed != null),
            CancelledState => rows.Where(row => row.Cancelled != null),
            _ => rows
        };
        var visible = await filtered.OrderByDescending(row => row.Day).ThenByDescending(row => row.Sequence)
            .Skip((filter.Page - 1) * filter.Size).Take(filter.Size).ToArrayAsync(ct);
        return new(visible, [new("", States[""], all), new(OpenState, States[OpenState], opened),
            new(ClosedState, States[ClosedState], closed), new(CancelledState, States[CancelledState], cancelled)],
            filter.Page, filter.Size, state == OpenState ? opened : state == ClosedState ? closed : state == CancelledState ? cancelled : all);
    }

    public async Task<ClimateServiceVisitDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        var visit = await HeaderAsync(id, ct);
        var items = await MembersAsync(id, visit.Cancelled, ct);
        var mayReadOrder = ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersRead);
        var mayAct = visit.TechnicianId.HasValue && visit.Closed is null && visit.Cancelled is null
            && ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersEdit);
        return new(visit, items.Select(item => new ClimateServiceVisitMember(item.OrderId, item.Number, item.Title,
            item.EquipmentId, item.Equipment, item.Execution is not null, item.Archived, WorkService.DueDay(item.Due))
            { CanOpenOrder = mayReadOrder && (Manage || item.AssignedId == access.User.Id) }).ToArray(),
            mayAct && visit.Arrived is null, mayAct && visit.Arrived is not null && items.Length > 0 &&
            items.All(item => item.Execution is not null));
    }

    private async Task<ClimateServiceVisitHeader> HeaderAsync(Guid id, CancellationToken ct) =>
        await Headers().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private sealed record MemberResult(Guid OrderId, ushort Number, string Title, bool Archived, DateTimeOffset Due, Guid? AssignedId,
        Guid EquipmentId, string Equipment, string? Execution);

    private Task<MemberResult[]> MembersAsync(Guid visit, DateTimeOffset? cancelled, CancellationToken ct)
    {
        var events = Local(db.WorkEvents).AsNoTracking().Where(row => row.Stage == "ordens" && !row.Held);
        return (from link in Local(db.ClimateServiceVisitOrders).AsNoTracking()
                join order in Local(db.Orders).AsNoTracking() on link.OrderId equals order.Id
                join snapshot in Local(db.ClimateOrderEquipment).AsNoTracking() on order.Id equals snapshot.OrderId
                join equipment in Local(db.Catalog).AsNoTracking() on snapshot.EquipmentId equals equipment.Id
                where link.VisitId == visit && (link.Released == null || cancelled != null && link.Released == cancelled)
                orderby equipment.Code, order.SequenceNumber
                select new MemberResult(order.Id, order.SequenceNumber, order.Title, order.Archived, order.Due, order.AssignedId, equipment.Id, equipment.Code + " · " + equipment.Name,
                    events.Where(item => item.OrderId == order.Id).OrderByDescending(item => item.ResultVersion).Select(item => item.Values).FirstOrDefault()))
            .ToArrayAsync(ct);
    }

    public async Task<ClimateServiceVisitOptions> OptionsAsync(Guid? visit, CancellationToken ct)
    {
        Require(true);
        var links = Local(db.ClimateServiceVisitOrders).Where(row => row.Released == null);
        var rows = await (from order in Local(db.Orders).AsNoTracking()
                          join equipment in Local(db.ClimateOrderEquipment).AsNoTracking() on order.Id equals equipment.OrderId
                          join item in Local(db.Catalog).AsNoTracking() on equipment.EquipmentId equals item.Id
                          where order.Closed == null && !order.Archived
                              && !links.Any(row => row.OrderId == order.Id && row.VisitId != visit)
                              && !Local(db.ClimateVisits).Any(row => row.OrderId == order.Id && row.Cancelled == null)
                              && !Local(db.ClimateRecordedVisits).Any(row => row.OrderId == order.Id)
                          orderby order.SequenceNumber
                          select new { order.Id, order.ClientUnitId, order.SequenceNumber, order.Title, item.Code,
                              Place = EF.Property<string?>(equipment, "PlaceKey") }).ToArrayAsync(ct);
        var orders = rows.Where(row => Guid.TryParse(row.Place, out _)).Select(row => new ClimateServiceVisitOption(row.Id,
            row.ClientUnitId, Guid.Parse(row.Place!), $"{RecordCode.Format(row.SequenceNumber, RecordCode.OrderPrefix)} · {row.Title} · {row.Code}")).ToArray();
        var places = await Local(db.ClimatePlaces).AsNoTracking().Where(row => row.Active)
            .OrderBy(row => row.Name).Select(row => new ClimateServiceVisitOption(row.Id, row.ClientUnitId, row.Id, row.Name)).ToArrayAsync(ct);
        return new(await agenda.ClientsAsync(ct), places, await registration.OptionsAsync(ct), orders, await plans.TechniciansAsync(ct));
    }

    private async Task LockAsync(CancellationToken ct, bool manager = false)
    {
        Require(manager);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private static string Stamp(DateTimeOffset value) =>
        $"{ClimateAgenda.LocalDay(value):dd/MM/yyyy} {ClimateAgenda.LocalTime(value):HH:mm}";

    private static string AssetCode(ushort number) => RecordCode.Format(number, RecordCode.OrderPrefix);
}
