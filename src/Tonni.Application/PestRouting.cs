using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestRouteInput(Guid Operation, DateOnly? Day, Guid? Team, Guid? Vehicle, string? Sequence, int Version = 0);
public sealed record PestRouteRow(PestRoute Record)
{
    public string Code => RecordCode.Format(Record.Number, PestRouting.RoutePrefix);
}
public sealed record PestRoutePage(IReadOnlyList<PestRouteRow> Rows, bool HasNext);
public sealed record PestRouteStopView(PestRouteStop Stop, ushort VisitNumber, string VisitStatus)
{
    public string VisitCode => RecordCode.Format(VisitNumber, PestVisits.Prefix);
}
public sealed record PestRouteDetail(PestRouteRow Item, IReadOnlyList<PestRouteStopView> Stops, IReadOnlyList<PestHistory> History);
public sealed record PestRoutePreview(string Team, string? Vehicle, IReadOnlyList<PestRouteStopView> Stops);
public sealed record PestRoutePosition(Guid RouteId, ushort Number, int Position, string Status)
{
    public string Code => RecordCode.Format(Number, PestRouting.RoutePrefix);
}
public sealed record PestRouteChange(int Version, string? Reason);

public sealed partial class PestRouting
{
    public const string RoutePrefix = "RT";
    public const string Planned = "Programado";
    public const string Done = "Concluído";
    public const string Cancelled = "Cancelado";
    private const int StopLimit = 30;
    public static IReadOnlyList<string> RouteStates { get; } = [Planned, Done, Cancelled];
    private IQueryable<PestRoute> Routes => Local(db.PestRoutes);
    private IQueryable<PestRouteStop> Stops => Local(db.PestRouteStops);
    private IQueryable<PestRoute> Visible => Routes.Where(route => MayManage || Stops.Any(stop => stop.RouteId == route.Id &&
        Local(db.PestVisits).Any(visit => visit.Id == stop.VisitId && visit.TechnicianId == access.User.Id)));

    public async Task<PestRoutePage> RouteListAsync(DateOnly? day, Guid? team, string? status, string? search, int page, CancellationToken ct)
    {
        Require();
        if (day is { Year: < 2000 or > 2100 }) throw new InvalidData("Informe uma data válida.");
        if (!string.IsNullOrEmpty(status) && !RouteStates.Contains(status)) throw new InvalidData("Selecione uma situação válida.");
        var rows = Visible.AsNoTracking();
        if (day.HasValue) rows = rows.Where(row => row.Day == day);
        if (team.HasValue) rows = rows.Where(row => row.TeamId == team);
        if (!string.IsNullOrEmpty(status)) rows = rows.Where(row => row.Status == status);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var sequence = RecordCode.Parse(term, RoutePrefix);
            rows = rows.Where(row => row.Number == sequence || row.Team.Contains(term) || row.Vehicle.Contains(term));
        }
        var result = await rows.OrderByDescending(row => row.Day).ThenByDescending(row => row.Number)
            .Skip(Offset(page)).Take(PageSize + 1).ToArrayAsync(ct);
        return new(result.Take(PageSize).Select(row => new PestRouteRow(row)).ToArray(), result.Length > PageSize);
    }

    public async Task<PestRouteDetail> RouteAsync(Guid id, CancellationToken ct)
    {
        Require();
        var route = await Visible.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var rows = await (from stop in Stops.AsNoTracking()
                          join visit in Local(db.PestVisits).AsNoTracking() on stop.VisitId equals visit.Id
                          where stop.RouteId == id && (MayManage || visit.TechnicianId == access.User.Id)
                          orderby stop.Position
                          select new PestRouteStopView(stop, visit.Number,
                              visit.Cancelled != null ? PestVisits.Cancelled : visit.Completed != null ? PestVisits.Completed : PestVisits.Scheduled)).ToArrayAsync(ct);
        var history = MayManage ? await HistoryAsync(id, "dedet.roteiro_", ct) : [];
        return new(new(route), rows, history);
    }

    public async Task<PestRouteStopView[]> VisitsForDayAsync(DateOnly date, Guid? route, CancellationToken ct)
    {
        Require(true);
        if (date.Year is < 2000 or > 2100) throw new InvalidData("Informe uma data válida.");
        var first = ClimateAgenda.At(date, TimeOnly.MinValue);
        var last = ClimateAgenda.At(date.AddDays(1), TimeOnly.MinValue);
        var rows = await VisitOptions().Where(row => row.Visit.Starts >= first && row.Visit.Starts < last && row.Visit.Cancelled == null
                && row.Visit.Completed == null && !Stops.Any(stop => stop.VisitId == row.Visit.Id && stop.RouteId != route
                    && Routes.Any(plan => plan.Id == stop.RouteId && plan.Status == Planned)))
            .OrderBy(row => row.Visit.Starts).ThenBy(row => row.Visit.Number).Take(200).ToArrayAsync(ct);
        return rows.Select((row, index) => Stop(row, index + 1)).ToArray();
    }

    public async Task<PestRoutePreview> PreviewAsync(Guid? id, PestRouteInput input, CancellationToken ct)
    {
        Require(true);
        if (id.HasValue)
        {
            var route = await RequireEditableRouteAsync(id.Value, input.Version, ct);
            if (route.Day != input.Day) throw new InvalidData("A data do roteiro é definida na programação.");
        }
        return await PrepareAsync(id, input, ct);
    }

    public async Task<Guid> SaveRouteAsync(Guid? id, PestRouteInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        if (!id.HasValue && input.Operation == Guid.Empty) throw new InvalidData("Identifique o envio do roteiro.");
        if (!id.HasValue && await Routes.Where(item => item.OperationId == input.Operation).Select(item => (Guid?)item.Id).SingleOrDefaultAsync(ct)
            is Guid previous) return previous;
        var row = id.HasValue ? await RequireEditableRouteAsync(id.Value, input.Version, ct) : null;
        if (row is not null && row.Day != input.Day) throw new InvalidData("A data do roteiro é definida na programação.");
        var plan = await PrepareAsync(id, input, ct);
        if (row is null)
        {
            row = new PestRoute { CompanyId = Company, BranchId = Branch, OperationId = input.Operation,
                Day = input.Day!.Value, Number = await NextAsync(Routes.Select(item => (int?)item.Number), ct), Status = Planned };
            db.PestRoutes.Add(row);
        }
        else
        {
            var old = await (from stop in Stops join visit in Local(db.PestVisits) on stop.VisitId equals visit.Id
                             where stop.RouteId == row.Id orderby stop.Position select new { stop, visit.Number }).ToArrayAsync(ct);
            audit.Log(row.Id, "dedet.roteiro_sequencia", detail: string.Join(" · ", old.Select(item => RecordCode.Format(item.Number, PestVisits.Prefix))));
            db.PestRouteStops.RemoveRange(old.Select(item => item.stop));
            await db.SaveChangesAsync(ct);
            row.Version++;
        }
        row.TeamId = input.Team!.Value;
        row.VehicleId = input.Vehicle;
        row.Team = plan.Team;
        row.Vehicle = plan.Vehicle ?? "";
        foreach (var item in plan.Stops)
        {
            item.Stop.RouteId = row.Id;
            db.PestRouteStops.Add(item.Stop);
        }
        await SaveAsync(row.Id, id.HasValue ? "dedet.roteiro_editar" : "dedet.roteiro_programar",
            string.Join(" · ", plan.Stops.Select(item => item.VisitCode)), ct);
        return row.Id;
    }

    public async Task ChangeRouteAsync(Guid id, bool cancel, PestRouteChange input, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Routes.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Status != Planned) throw new InvalidData("Selecione um roteiro programado.");
        if (!cancel && await RouteVisits(id).AnyAsync(visit => visit.Completed == null, ct))
            throw new InvalidData("Registre o resultado de todas as visitas antes de concluir o roteiro.");
        row.Status = cancel ? Cancelled : Done;
        row.Reason = CompanyService.Text(input.Reason, "Motivo do cancelamento", 400, cancel);
        row.Version++;
        await SaveAsync(id, cancel ? "dedet.roteiro_cancelar" : "dedet.roteiro_concluir", null, ct);
    }

    private async Task<PestRoute> RequireEditableRouteAsync(Guid id, int version, CancellationToken ct)
    {
        var row = await Routes.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Status != Planned || await RouteVisits(id).AnyAsync(visit => visit.Completed != null, ct))
            throw new InvalidData("A sequência só pode ser editada em roteiros programados e antes da primeira visita realizada.");
        return row;
    }

    private IQueryable<PestVisit> RouteVisits(Guid id) =>
        from stop in Stops
        join visit in Local(db.PestVisits) on stop.VisitId equals visit.Id
        where stop.RouteId == id
        select visit;

    private sealed record VisitOption
    {
        public required PestVisit Visit { get; init; }
        public string Technician { get; init; } = "";
    }

    private IQueryable<VisitOption> VisitOptions() =>
        from visit in Local(db.PestVisits).AsNoTracking()
        join person in db.Accounts on visit.TechnicianId equals person.Id
        select new VisitOption { Visit = visit, Technician = person.Name };

    private static PestRouteStopView Stop(VisitOption option, int position)
    {
        var visit = option.Visit;
        return new(new PestRouteStop { CompanyId = visit.CompanyId, BranchId = visit.BranchId, Position = position,
            VisitId = visit.Id, OrderId = visit.OrderId, Client = visit.Client, Site = visit.Site, Technician = option.Technician,
            Starts = visit.Starts, Ends = visit.Ends }, visit.Number, PestVisits.Scheduled);
    }

    private async Task<PestRoutePreview> PrepareAsync(Guid? id, PestRouteInput input, CancellationToken ct)
    {
        if (input.Day is not { Year: >= 2000 and <= 2100 } date || date < PestMonitoring.Today || input.Team is not Guid teamId)
            throw new InvalidData("Selecione uma equipe e uma data a partir de hoje.");
        var team = await AvailableAsync(teamId, Team, ct);
        var vehicle = input.Vehicle is Guid vehicleId ? await AvailableAsync(vehicleId, Vehicle, ct) : null;
        if (await Routes.AnyAsync(row => row.Id != id && row.Day == date && row.Status == Planned
            && (row.TeamId == teamId || input.Vehicle.HasValue && row.VehicleId == input.Vehicle), ct))
            throw new ConcurrentEdit("A equipe ou o veículo já está programado para esta data.");
        var technicians = (await TechniciansAsync(ct)).Select(row => row.Id).ToHashSet();
        var crew = (await Memberships.Where(row => row.ResourceId == teamId).Select(row => row.AccountId).ToArrayAsync(ct)).ToHashSet();
        crew.Add(team.ResponsibleId);
        if (!crew.IsSubsetOf(technicians) || vehicle is not null && !technicians.Contains(vehicle.ResponsibleId))
            throw new InvalidData("Revise os responsáveis e membros habilitados dos recursos selecionados.");
        var text = CompanyService.Text(input.Sequence, "Sequência", 400);
        var numbers = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(line => RecordCode.Parse(line, PestVisits.Prefix)).ToArray();
        if (numbers.Length is < 1 or > StopLimit || numbers.Any(number => !number.HasValue) || numbers.Distinct().Count() != numbers.Length)
            throw new InvalidData("Informe de 1 a 30 protocolos de visitas distintos, um por linha.");
        var options = await VisitOptions().Where(row => numbers.Contains(row.Visit.Number)).ToDictionaryAsync(row => row.Visit.Number, ct);
        var stops = new List<PestRouteStopView>(numbers.Length);
        foreach (var number in numbers)
        {
            if (!options.TryGetValue(number!.Value, out var option) || option.Visit.Cancelled.HasValue || option.Visit.Completed.HasValue
                || ClimateAgenda.LocalDay(option.Visit.Starts) != date || !crew.Contains(option.Visit.TechnicianId))
                throw new InvalidData("Inclua somente visitas agendadas nesta data para os técnicos da equipe.");
            if (stops.LastOrDefault() is { } previous && previous.Stop.Ends > option.Visit.Starts)
                throw new InvalidData("Ordene as visitas pelo horário agendado e confira sobreposições.");
            stops.Add(Stop(option, stops.Count + 1));
        }
        var selected = stops.Select(row => row.Stop.VisitId).ToArray();
        if (await Stops.AnyAsync(stop => stop.RouteId != id && selected.Contains(stop.VisitId)
            && Routes.Any(row => row.Id == stop.RouteId && row.Status == Planned), ct))
            throw new ConcurrentEdit("Uma das visitas já está em outro roteiro programado.");
        return new(team.Identification, vehicle?.Identification, stops);
    }

    private async Task<PestFieldResource> AvailableAsync(Guid id, string kind, CancellationToken ct) =>
        await Resources.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id && item.Kind == kind && item.Active && item.Available, ct)
        ?? throw new InvalidData("Escolha uma equipe e um veículo disponíveis da filial.");

    internal static Task<PestRoutePosition?> VisitPositionAsync(TonniDb db, PestVisit visit, bool includeCompleted, CancellationToken ct) =>
        (from stop in Scope(db.PestRouteStops, visit.CompanyId, visit.BranchId).AsNoTracking()
         join route in Scope(db.PestRoutes, visit.CompanyId, visit.BranchId) on stop.RouteId equals route.Id
         where stop.VisitId == visit.Id && (route.Status == Planned || includeCompleted && route.Status == Done) && stop.Starts == visit.Starts
         orderby route.Number descending
         select new PestRoutePosition(route.Id, route.Number, stop.Position, route.Status)).FirstOrDefaultAsync(ct);

    public async Task<PestRoutePosition?> ForVisitAsync(PestVisit visit, CancellationToken ct)
    {
        Require();
        if (visit.CompanyId != Company || visit.BranchId != Branch || !visits.MayOpenVisit(visit)) throw new MissingRecord();
        return await VisitPositionAsync(db, visit, true, ct);
    }
}
