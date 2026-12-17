using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateMaintenanceFilter(string? Search = null, Guid? Client = null, Guid? Place = null, Guid? Equipment = null,
    string? Origin = null, string? Status = null, DateOnly? Start = null, DateOnly? End = null, bool OldestFirst = false,
    int Page = 1, int Size = ClimateAftercare.PageSize);
public sealed record ClimateMaintenanceCounter(string Key, string Label, int Count);
public sealed record ClimateMaintenanceResult(IReadOnlyList<ClimateExecution> Rows, IReadOnlyList<ClimateMaintenanceCounter> Counters,
    int Page, int Size, bool More);
public sealed record ClimateMaintenanceOptions(IReadOnlyList<ClimateChoice> Clients, IReadOnlyList<ClimateChoice> Places,
    IReadOnlyList<ClimateChoice> Equipment);

public sealed partial class ClimateAftercare
{
    public const string AwaitingReview = "revisao";
    public const string AwaitingApproval = "aguardando";
    public const string NotPerformed = "nao-realizadas";
    public const string Approved = "aprovadas";
    public const string Refused = "recusadas";
    public const string Confirmed = "confirmadas";
    public const string Repairs = "consertos";

    public const string OrderSource = "ordem";
    public const string RecordedSource = "registro";
    public const string ExternalSource = "externa";
    public const string ClientSource = "cliente";
    public const string SheetSource = "folha";
    public const string ScheduleSource = "agenda";

    public static IReadOnlyDictionary<string, string> MaintenanceStatuses { get; } = new Dictionary<string, string>
    {
        [""] = "Todas", [AwaitingReview] = "Em revisão", [AwaitingApproval] = "Aguardando aprovação",
        [NotPerformed] = "Não realizadas", [Approved] = "Aprovadas", [Refused] = "Recusadas",
        [Confirmed] = "Confirmadas sem aprovação", [Repairs] = "Consertos"
    };
    public static IReadOnlyDictionary<string, string> MaintenanceOrigins { get; } = new Dictionary<string, string>
    {
        [OrderSource] = "Execução na ordem", [RecordedSource] = "Visita registrada", [ExternalSource] = "Equipe externa",
        [SheetSource] = "Folha preenchida", [ClientSource] = "Solicitação do cliente por QR", [ScheduleSource] = "Agenda"
    };
    public static IReadOnlyList<int> MaintenanceSizes { get; } = [10, 25, 30, 50, 100];

    public async Task<ClimateMaintenanceResult> MaintenanceAsync(ClimateMaintenanceFilter filter, CancellationToken ct)
    {
        Require();
        var status = filter.Status ?? "";
        var origin = filter.Origin ?? "";
        if (!MaintenanceStatuses.ContainsKey(status) || origin.Length > 0 && !MaintenanceOrigins.ContainsKey(origin) ||
            !MaintenanceSizes.Contains(filter.Size) || filter.Page is < 1 or > 10000 ||
            filter.Start is { Year: < 1001 or > 9997 } || filter.End is { Year: < 1001 or > 9997 } || filter.Start > filter.End)
            throw new InvalidData("Confira os filtros de manutenção.");

        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        var local = filter.Place?.ToString("D");
        var rows = Executions(maintenance: true);
        if (filter.Client.HasValue) rows = rows.Where(row => row.ClientId == filter.Client);
        if (local is not null) rows = rows.Where(row => row.PlaceKey == local);
        if (filter.Equipment.HasValue) rows = rows.Where(row => row.EquipmentId == filter.Equipment);
        if (origin.Length > 0) rows = rows.Where(row => row.Origin == origin);
        if (filter.Start is { } start)
        {
            var limit = ClimateAgenda.At(start, TimeOnly.MinValue);
            rows = rows.Where(row => row.Performed >= limit);
        }
        if (filter.End is { } end)
        {
            var limit = ClimateAgenda.At(end.AddDays(1), TimeOnly.MinValue);
            rows = rows.Where(row => row.Performed < limit);
        }
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, RecordCode.OrderPrefix);
            rows = rows.Where(row => row.Sequence == number || row.Title.Contains(term) || row.Client.Contains(term)
                || row.Location != null && row.Location.Contains(term)
                || row.EquipmentCode != null && row.EquipmentCode.Contains(term)
                || row.Technician.Contains(term) || row.Routine != null && row.Routine.Contains(term)
                || row.Service != null && row.Service.Contains(term));
        }

        var groups = await rows.GroupBy(row => new { row.Status, row.Repair })
            .Select(group => new { group.Key.Status, group.Key.Repair, Count = group.Count() }).ToArrayAsync(ct);
        var counters = MaintenanceStatuses.Select(item => new ClimateMaintenanceCounter(item.Key, item.Value,
            groups.Where(group => item.Key == "" || item.Key == Repairs && group.Repair || group.Status == item.Key)
                .Sum(group => group.Count))).ToArray();
        rows = status switch
        {
            "" => rows,
            Repairs => rows.Where(row => row.Repair),
            _ => rows.Where(row => row.Status == status)
        };
        var ordered = filter.OldestFirst
            ? rows.OrderBy(row => row.Performed).ThenBy(row => row.Sequence)
            : rows.OrderByDescending(row => row.Performed).ThenByDescending(row => row.Sequence);
        var selected = await ordered.Skip((filter.Page - 1) * filter.Size).Take(filter.Size + 1).ToListAsync(ct);
        return new(selected.Take(filter.Size).Select(row => Execution(row)).ToArray(), counters,
            filter.Page, filter.Size, selected.Count > filter.Size);
    }

    public async Task<ClimateMaintenanceOptions> MaintenanceOptionsAsync(CancellationToken ct)
    {
        Require();
        var rows = Executions(maintenance: true);
        var clients = await rows.Select(row => new { row.ClientId, row.Client }).Distinct().OrderBy(row => row.Client)
            .Select(row => new ClimateChoice(row.ClientId, row.Client, null, null)).ToArrayAsync(ct);
        var locations = await rows.Where(row => row.PlaceKey != null && row.Location != null)
            .Select(row => new { row.PlaceKey, row.Location, row.Client }).Distinct().OrderBy(row => row.Client).ThenBy(row => row.Location)
            .ToArrayAsync(ct);
        var equipment = await rows.Where(row => row.EquipmentId.HasValue && row.EquipmentCode != null)
            .Select(row => new { row.EquipmentId, row.EquipmentCode }).Distinct().OrderBy(row => row.EquipmentCode)
            .Select(row => new ClimateChoice(row.EquipmentId!.Value, row.EquipmentCode!, null, null)).ToArrayAsync(ct);
        var places = locations.Where(row => Guid.TryParse(row.PlaceKey, out _)).DistinctBy(row => row.PlaceKey)
            .Select(row => new ClimateChoice(Guid.Parse(row.PlaceKey!), $"{row.Client} · {row.Location}")).ToArray();
        return new(clients, places, equipment);
    }
}
