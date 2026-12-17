using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateReportFilter(string Mode, DateOnly From, DateOnly To, string? Place, string? Equipment, string? Status);
public sealed record ClimateReportRow(Guid? OrderId, string? Number, string Title, string Client, string? Place, Guid? EquipmentId, string? Equipment,
    DateOnly Due, string Status, DateOnly? Performed, string? Result, string? Temperature, string? Reviewer = null);
public sealed record ClimateReportMonth(DateOnly Month, int Expected, int Completed, int LateCompleted, int Late, int Upcoming, int Archived);
public sealed record ClimateReportSummary(string Status, int Total);
public sealed record ClimateReportView(IReadOnlyList<ClimateReportRow> Rows, IReadOnlyList<ClimateReportSummary> Counts,
    IReadOnlyList<ClimateReportMonth> Months, int Total, int EquipmentCount);

public sealed class ClimateReport(TonniDb db, Access access, AccessService audit, Product product)
{
    public const int PageSize = 30;
    private const int MaxRows = 10000;
    public static readonly IReadOnlyList<string> PmocStates = ["Prevista", "Atrasada", "Executada no prazo", "Executada com atraso", "Arquivada"];
    public static readonly IReadOnlyList<string> OrderStates = ["Atrasada", "Hoje", "Próximos dias", "Concluída"];
    public static bool IsPmoc(string? mode) => mode != "carteira";

    public static ClimateReportFilter Filter(string? mode, DateOnly? from, DateOnly? to, string? place, string? equipment, string? status)
    {
        if (mode is not (null or "" or "pmoc" or "carteira")) throw new InvalidData("Selecione um relatório válido.");
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var pmoc = IsPmoc(mode);
        var first = from ?? (pmoc ? new DateOnly(today.Year, today.Month, 1) : today.AddDays(-30));
        if (first.Year is < 2000 or > 2100) throw new InvalidData("Selecione uma data inicial válida.");
        var last = to ?? (pmoc ? new DateOnly(first.Year, first.Month, 1).AddMonths(1).AddDays(-1) : first.AddDays(60));
        if (last.Year > 2100 || last < first || last.DayNumber - first.DayNumber > 365)
            throw new InvalidData("Selecione um intervalo de até 366 dias.");
        if (!string.IsNullOrEmpty(status) && !(pmoc ? PmocStates : OrderStates).Contains(status)) throw new InvalidData("Selecione uma situação válida.");
        return new(pmoc ? "pmoc" : "carteira", first, last, CompanyService.Text(place, "Local", 150, false),
            CompanyService.Text(equipment, "Equipamento", 150, false), status);
    }

    private IQueryable<T> Scope<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private sealed record OrderSource
    {
        public Guid Id { get; init; }
        public ushort Sequence { get; init; }
        public string Title { get; init; } = "";
        public string Client { get; init; } = "";
        public DateTimeOffset Due { get; init; }
        public DateTimeOffset? Closed { get; init; }
        public bool Archived { get; init; }
        public DateOnly? Planned { get; init; }
        public string? Snapshot { get; init; }
        public string? Place { get; init; }
        public DateTimeOffset? Execution { get; init; }
        public DateTimeOffset? RecordedExecution { get; init; }
        public string? Values { get; init; }
        public string? Reviewer { get; init; }
    }

    internal static IQueryable<Guid> PmocOrderIds(TonniDb db, Guid company, Guid branch) =>
        db.Orders.Where(order => order.CompanyId == company && order.BranchId == branch
            && (db.ClimateRoutineRuns.Any(row => row.CompanyId == company && row.BranchId == branch && row.OrderId == order.Id)
                || db.WorkEvents.Any(row => row.CompanyId == company && row.BranchId == branch && row.OrderId == order.Id
                    && row.Stage == "pmoc" && !row.Held)
                || db.ClimateOrderOpenings.Any(row => row.CompanyId == company && row.BranchId == branch && row.OrderId == order.Id
                    && row.Category == "Preventiva")
                || db.ClimateVisits.Any(row => row.CompanyId == company && row.BranchId == branch && row.OrderId == order.Id
                    && row.Kind == "Preventiva" && row.Cancelled == null)
                || db.ClimateRecordedVisits.Any(row => row.CompanyId == company && row.BranchId == branch && row.OrderId == order.Id
                    && row.Kind == "Preventiva"))).Select(order => order.Id);

    private IQueryable<OrderSource> Orders()
    {
        var manager = access.Unit.Administrator;
        var actor = access.User.Id;
        var events = Scope(db.WorkEvents).AsNoTracking().Where(row => !row.Held);
        var executionApprovals = Scope(db.WorkApprovals).AsNoTracking().Where(row => row.Stage == "ordens" && row.Approved == true);
        return from order in Scope(db.Orders).AsNoTracking()
               join unit in Scope(db.ClientUnits) on order.ClientUnitId equals unit.Id
               join client in db.Clients on unit.ClientId equals client.Id
               join issued in Scope(db.ClimateOrderEquipment) on order.Id equals issued.OrderId into equipment
               from issued in equipment.DefaultIfEmpty()
               join run in Scope(db.ClimateRoutineRuns) on order.Id equals run.OrderId into planned
               from run in planned.DefaultIfEmpty()
               join visit in Scope(db.ClimateVisits).Where(row => row.Cancelled == null) on order.Id equals visit.OrderId into visits
               from visit in visits.DefaultIfEmpty()
               join record in Scope(db.ClimateRecordedVisits) on order.Id equals record.OrderId into records
               from record in records.DefaultIfEmpty()
               join opened in Scope(db.ClimateOrderOpenings) on order.Id equals opened.OrderId into openings
               from opening in openings.DefaultIfEmpty()
               where manager || order.AssignedId == actor
               select new OrderSource { Id = order.Id, Title = order.Title, Client = client.Name, Sequence = order.SequenceNumber,
                   Due = order.Due, Closed = order.Closed, Archived = order.Archived, Planned = run == null ? null : run.PlannedDay,
                   Snapshot = issued == null ? null : issued.Snapshot, Place = opening != null ? opening.Place : visit == null ? null : visit.Place,
                   RecordedExecution = record == null ? null : record.Performed,
                   Execution = events.Where(row => row.OrderId == order.Id && row.Stage == "ordens").OrderByDescending(row => row.ResultVersion)
                       .Select(row => (DateTimeOffset?)row.Created).FirstOrDefault(),
                   Values = events.Where(row => row.OrderId == order.Id && row.Stage == "ordens").OrderByDescending(row => row.ResultVersion)
                       .Select(row => row.Values).FirstOrDefault(),
                   Reviewer = executionApprovals.Where(review => review.OrderId == order.Id && review.Id == events
                       .Where(row => row.OrderId == order.Id && row.Stage == "ordens").OrderByDescending(row => row.ResultVersion)
                       .Select(row => (Guid?)row.OperationId).FirstOrDefault()).Select(review => review.Reviewer).FirstOrDefault() };
    }

    public async Task<ClimateReportView> ReadAsync(ClimateReportFilter filter, int? page, bool export, CancellationToken ct)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        access.Require(Permission.Reports);
        var pmoc = IsPmoc(filter.Mode);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var first = WorkService.StartOfDueDay(filter.From);
        var last = WorkService.StartOfDueDay(filter.To.AddDays(1));
        var query = Orders();
        if (pmoc)
        {
            var eligible = PmocOrderIds(db, access.CompanyId, access.BranchId);
            query = query.Where(row => eligible.Contains(row.Id)
                && (row.Planned.HasValue ? row.Planned >= filter.From && row.Planned <= filter.To : row.Due >= first && row.Due < last));
        }
        else query = query.Where(row => !row.Archived && row.Due >= first && row.Due < last);
        var source = await query.Take(MaxRows + 1).ToListAsync(ct);
        EnsureLimit(source.Count);
        var rows = new List<ClimateReportRow>(source.Count);
        foreach (var order in source)
        {
            var asset = order.Snapshot is null ? null : JsonSerializer.Deserialize<ClimateEquipmentSnapshot>(order.Snapshot);
            if (!Match(filter, asset?.Place ?? order.Place, asset?.Code, asset?.Model)) continue;
            var due = pmoc && order.Planned.HasValue ? order.Planned.Value : WorkService.DueDay(order.Due);
            DateOnly? executed = order.Execution.HasValue ? ClimateAgenda.LocalDay(order.RecordedExecution ?? order.Execution.Value) : null;
            var result = WorkService.Parse(order.Values ?? "{}");
            var status = pmoc ? PmocStatus(due, executed, today, order.Archived) :
                order.Closed.HasValue ? "Concluída" : due < today ? "Atrasada" : due == today ? "Hoje" : "Próximos dias";
            rows.Add(new(order.Id, RecordCode.Format(order.Sequence, RecordCode.OrderPrefix), order.Title, order.Client, asset?.Place ?? order.Place,
                asset?.EquipmentId, asset is null ? null : $"{asset.Code} · {asset.Model}", due, status, executed,
                result.GetValueOrDefault("servico"), result.GetValueOrDefault("temperatura"), pmoc ? order.Reviewer : null));
        }
        if (pmoc) await ForecastAsync(rows, filter, today, ct);
        var visible = (string.IsNullOrEmpty(filter.Status) ? rows : rows.Where(row => row.Status == filter.Status))
            .OrderBy(row => row.Due).ThenBy(row => row.Client).ThenBy(row => row.Title).ThenBy(row => row.OrderId).ToArray();
        var states = pmoc ? PmocStates : OrderStates;
        var counts = states.Select(state => new ClimateReportSummary(state, visible.Count(row => row.Status == state))).ToArray();
        var months = pmoc ? visible.GroupBy(row => new DateOnly(row.Due.Year, row.Due.Month, 1)).Select(month => new ClimateReportMonth(month.Key, month.Count(),
            month.Count(row => row.Status == "Executada no prazo"), month.Count(row => row.Status == "Executada com atraso"),
            month.Count(row => row.Status == "Atrasada"), month.Count(row => row.Status == "Prevista"), month.Count(row => row.Status == "Arquivada"))).ToArray() : [];
        if (export)
        {
            audit.Log(access.BranchId, "clima.exportar." + filter.Mode);
            await db.SaveChangesAsync(ct);
        }
        return new(page.HasValue ? visible.Skip((Math.Clamp(page.Value, 1, 10000) - 1) * PageSize).Take(PageSize).ToArray() : visible,
            counts, months, visible.Length, visible.Where(row => row.EquipmentId.HasValue).Select(row => row.EquipmentId).Distinct().Count());
    }

    private async Task ForecastAsync(List<ClimateReportRow> rows, ClimateReportFilter filter, DateOnly today, CancellationToken ct)
    {
        var manager = access.Unit.Administrator;
        var actor = access.User.Id;
        var routines = await (from routine in Scope(db.ClimateRoutines).AsNoTracking()
            join asset in Scope(db.ClimateEquipment) on routine.EquipmentId equals asset.Id
            join catalog in Scope(db.Catalog) on asset.Id equals catalog.Id
            join room in Scope(db.ClimateRooms) on asset.RoomId equals room.Id
            join local in Scope(db.ClimatePlaces) on room.PlaceId equals local.Id
            join unit in Scope(db.ClientUnits) on local.ClientUnitId equals unit.Id
            join client in db.Clients on unit.ClientId equals client.Id
            join contract in Scope(db.ClimateContracts) on routine.ContractId equals contract.Id into contracts
            from contract in contracts.DefaultIfEmpty()
            where routine.Active && routine.NextDay <= filter.To && (manager || routine.TechnicianId == actor)
                && (!routine.UsageIntervalHours.HasValue || routine.MeterDue)
                && (contract == null || contract.Active && contract.EndsOn >= filter.From)
            select new { routine.Name, routine.NextDay, routine.Months, routine.AnchorDay, routine.CalendarDays, routine.UsageIntervalHours, EquipmentId = asset.Id, Client = client.Name, Place = local.Name,
                Code = catalog.Code, Model = catalog.Name, ContractEnds = contract == null ? (DateOnly?)null : contract.EndsOn })
            .Take(MaxRows + 1).ToListAsync(ct);
        EnsureLimit(routines.Count);
        foreach (var routine in routines)
        {
            if (!Match(filter, routine.Place, routine.Code, routine.Model)) continue;
            var end = routine.ContractEnds is DateOnly expires && expires < filter.To ? expires : filter.To;
            foreach (var due in ForecastDates(routine.NextDay, end, filter.From, routine.Months, routine.AnchorDay,
                routine.CalendarDays, routine.UsageIntervalHours.HasValue))
            {
                if (due < filter.From) continue;
                rows.Add(new(null, null, routine.Name, routine.Client, routine.Place, routine.EquipmentId, $"{routine.Code} · {routine.Model}", due,
                    PmocStatus(due, null, today, false), null, null, null));
                EnsureLimit(rows.Count);
            }
        }
    }

    private static IEnumerable<DateOnly> ForecastDates(DateOnly next, DateOnly end, DateOnly start, int months, int anchor, int? days, bool usesMeter)
    {
        if (usesMeter)
        {
            if (next >= start && next <= end) yield return next;
            yield break;
        }
        var monthGap = (start.Year - next.Year) * 12 + start.Month - next.Month;
        var jump = Math.Max(0, monthGap) / months * months;
        var first = days is int period ? next.AddDays(Math.Max(0, start.DayNumber - next.DayNumber) / period * period)
            : jump == 0 ? next : ClimatePlans.CycleAfter(next, jump, anchor);
        for (var due = first; due <= end; due = days is int cadence ? due.AddDays(cadence) : ClimatePlans.CycleAfter(due, months, anchor))
            yield return due;
    }

    private static string PmocStatus(DateOnly due, DateOnly? executed, DateOnly today, bool archived) => executed is DateOnly completed
        ? completed > due ? "Executada com atraso" : "Executada no prazo" : archived ? "Arquivada" : due < today ? "Atrasada" : "Prevista";

    private static bool Match(ClimateReportFilter filter, string? place, string? code, string? model)
    {
        var pt = CultureInfo.GetCultureInfo("pt-BR").CompareInfo;
        bool Contains(string? field, string? term) => string.IsNullOrWhiteSpace(term) || (field is not null
            && pt.IndexOf(field, term, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);
        return Contains(place, filter.Place) && (Contains(code, filter.Equipment) || Contains(model, filter.Equipment));
    }

    private static void EnsureLimit(int count)
    {
        if (count > MaxRows) throw new InvalidData("O relatório ultrapassa 10.000 registros. Reduza o período e consulte novamente.");
    }
}
