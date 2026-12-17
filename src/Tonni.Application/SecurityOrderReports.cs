using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityOrderFilter(Guid Branch, DateOnly From, DateOnly To, string DateBasis, string? Status, string? Kind, Guid? Technician);
public sealed class SecurityOrderEquipment
{
    public Guid Id { get; init; }
    public Guid ClientId { get; init; }
    public Guid SiteId { get; init; }
    public required string Name { get; init; }
    public string? Serial { get; init; }
    public required string Site { get; init; }
    public ushort Sequence { get; init; }
    public bool Active { get; init; }

    public string Label => $"{RecordCode.Format(Sequence, "EQ")} · {Name} · {Site}" + (Active ? "" : " (arquivado)");
}
public sealed record SecurityOrderReportRow(Guid Id, ushort Sequence, string Title, Guid ClientId, string Client, Guid? TechnicianId,
    string? Technician, string Kind, Guid? AssetId, string? Asset, ushort? AssetSequence, string Status, DateTimeOffset Opened,
    DateTimeOffset? Started, int? PlannedMinutes = null, int? ExecutionMinutes = null, int? TravelMinutes = null,
    DateTimeOffset? Requested = null, DateTimeOffset? Scheduled = null, SecurityEquipmentReference[]? AdditionalEquipment = null,
    DateTimeOffset? ExecutionStartedAt = null)
{
    public string Number => RecordCode.Format(Sequence, RecordCode.OrderPrefix);
    public string Equipment
    {
        get
        {
            var names = AdditionalEquipment?.Select(reference => reference.Label) ?? [];
            if (AssetSequence is { } sequence) names = names.Prepend(RecordCode.Format(sequence, "EQ") + " · " + Asset);
            return names.Any() ? string.Join(" | ", names) : "Sem equipamento vinculado";
        }
    }
}
public sealed record SecurityOrderGroup(Guid? Id, string Name, int Total);
public sealed record SecurityOrderBreakdown(string Name, IReadOnlyList<SecurityOrderGroup> Groups);
public sealed record SecurityVisitTimingTotals(int MeasuredExecution, long ExecutionMinutes, int MeasuredTravel, long TravelMinutes);
public sealed record SecurityOrderReport(string Branch, IReadOnlyList<SecurityOrderReportRow> Rows, IReadOnlyDictionary<string, int> StatusCounts,
    IReadOnlyList<SecurityOrderBreakdown> Breakdown, SecurityVisitTimingTotals Timing);

public sealed class SecurityOrderReports(TonniDb db, Access access, AccessService audit, SecurityAnalytics analytics, Product product)
{
    public const string Unclassified = "Sem classificação";
    public static IReadOnlyList<string> Kinds { get; } = ["Instalação", "Corretiva", "Preventiva", "Preditiva", "Garantia", "Outro"];
    public static IReadOnlyDictionary<string, string> DateBases { get; } = new Dictionary<string, string>
    {
        ["abertura"] = "Data de abertura", ["solicitacao"] = "Data da solicitação",
        ["agendamento"] = "Data agendada com o cliente", ["execucao"] = "Primeiro checklist registrado"
    };
    public static IReadOnlyDictionary<string, string> Statuses { get; } = new Dictionary<string, string>
    {
        ["pendente"] = "Pendente", ["execucao"] = "Em execução", ["concluida"] = "Concluída", ["arquivada"] = "Arquivada"
    };

    internal static IQueryable<SecurityOrderEquipment> EquipmentInBranch(TonniDb db, Guid company, Guid branch) =>
        from asset in db.SecurityAssets.AsNoTracking()
        join site in db.SecuritySites.AsNoTracking() on new { asset.CompanyId, asset.BranchId, Id = asset.SiteId }
            equals new { site.CompanyId, site.BranchId, site.Id }
        join system in db.SecuritySystems.AsNoTracking() on new { asset.CompanyId, asset.BranchId, Id = asset.SystemId }
            equals new { system.CompanyId, system.BranchId, system.Id }
        where asset.CompanyId == company && asset.BranchId == branch
        orderby asset.Name, site.Name, asset.SequenceNumber
        select new SecurityOrderEquipment
        {
            Id = asset.Id, ClientId = site.ClientUnitId, SiteId = site.Id, Name = asset.Name,
            Serial = asset.Serial, Site = site.Name, Sequence = asset.SequenceNumber,
            Active = asset.Active && site.Active && system.Active
        };

    internal static IQueryable<SecurityOrderEquipment> AvailableEquipment(TonniDb db, Guid company, Guid branch, Guid? retained = null,
        Guid? client = null, Guid? assetId = null) => EquipmentInBranch(db, company, branch)
            .Where(row => (row.Active || row.Id == retained) && (!client.HasValue || row.ClientId == client) && (!assetId.HasValue || row.Id == assetId));

    public async Task<IReadOnlyList<SecurityOrderEquipment>> EquipmentOptionsAsync(Guid? retained, CancellationToken ct, Guid[]? extra = null)
    {
        if (product.Slug != "seguranca") throw new MissingRecord();
        access.Require(Permission.Operations);
        var existing = extra ?? [];
        return await EquipmentInBranch(db, access.CompanyId, access.BranchId).Where(row => row.Active || row.Id == retained || existing.Contains(row.Id))
            .ToArrayAsync(ct);
    }

    private AllowedUnit Branch(Guid id) => analytics.ReportBranches().FirstOrDefault(unit => unit.BranchId == id) ?? throw new AccessDenied();

    private IQueryable<WorkOrder> Orders(Guid branch) => db.Orders.AsNoTracking().Where(row => row.CompanyId == access.CompanyId
        && row.BranchId == branch && (access.Unit.Administrator || row.AssignedId == access.User.Id));

    public async Task<IReadOnlyList<SecurityOption>> TechniciansAsync(Guid branch, CancellationToken ct)
    {
        Branch(branch);
        var people = from order in Orders(branch)
                     join account in db.Accounts.AsNoTracking() on order.AssignedId equals account.Id
                     select new { account.Id, account.Name };
        return await people.Distinct().OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new SecurityOption(row.Id, row.Name, null)).ToArrayAsync(ct);
    }

    public SecurityOrderFilter Filters(Guid? branch, DateOnly? from, DateOnly? to, string? dateBasis, string? status, string? kind, Guid? technician)
    {
        var end = to ?? SecurityScheduling.LocalDate(DateTimeOffset.UtcNow);
        if (end.Year < 2000) throw new InvalidData("Informe um período a partir de 2000.");
        return new(branch ?? access.BranchId, from ?? end.AddDays(-29), end, dateBasis ?? "abertura", status, kind, technician);
    }

    public async Task<SecurityOrderReport> ReadAsync(SecurityOrderFilter filter, bool export, CancellationToken ct)
    {
        var branch = Branch(filter.Branch);
        var (start, end) = SecurityAnalytics.Range(filter.From, filter.To);
        if (!DateBases.ContainsKey(filter.DateBasis)) throw new InvalidData("Selecione a referência da data.");
        if (!string.IsNullOrEmpty(filter.Status) && !Statuses.ContainsKey(filter.Status)) throw new InvalidData("Selecione uma situação válida.");
        if (!string.IsNullOrEmpty(filter.Kind) && filter.Kind != Unclassified && !Kinds.Contains(filter.Kind))
            throw new InvalidData("Selecione um tipo de ordem válido.");

        var orders = Orders(branch.BranchId);
        if (filter.DateBasis == "abertura") orders = orders.Where(row => row.Created >= start && row.Created < end);
        if (filter.DateBasis == "solicitacao") orders = orders.Where(row => row.SecurityRequestedAt >= start && row.SecurityRequestedAt < end);
        if (filter.Technician is Guid technician) orders = orders.Where(row => row.AssignedId == technician);
        var facts = SecurityOrderFacts.Read(db, orders, access.CompanyId, branch.BranchId);
        var events = db.WorkEvents.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == branch.BranchId
            && row.Stage == SecurityVisitTiming.Stage && !row.Held);
        var results = from fact in facts
                      let order = fact.Order
                      join local in db.ClientUnits.AsNoTracking() on order.ClientUnitId equals local.Id
                      join client in db.Clients.AsNoTracking() on local.ClientId equals client.Id
                      join account in db.Accounts.AsNoTracking() on order.AssignedId equals account.Id into people
                      from account in people.DefaultIfEmpty()
                      let began = events.Where(row => row.OrderId == order.Id).Min(row => (DateTimeOffset?)row.Created)
                      where (filter.DateBasis != "execucao" || began >= start && began < end)
                          && (filter.DateBasis != "agendamento" || fact.Scheduled >= start && fact.Scheduled < end)
                          && (string.IsNullOrEmpty(filter.Status) || fact.Status == filter.Status)
                          && (string.IsNullOrEmpty(filter.Kind) || fact.Kind == filter.Kind)
                      join asset in db.SecurityAssets.AsNoTracking() on fact.AssetId equals asset.Id into equipment
                      from asset in equipment.DefaultIfEmpty()
                      orderby order.Created descending, order.SequenceNumber descending
                      select new
                      {
                          Row = new SecurityOrderReportRow(order.Id, order.SequenceNumber, order.Title, client.Id, client.Name,
                              order.AssignedId, account == null ? null : account.Name, fact.Kind, fact.AssetId, asset == null ? null : asset.Name,
                              asset == null ? null : asset.SequenceNumber, fact.Status, order.Created, began, order.SecurityEstimatedMinutes,
                              null, null, order.SecurityRequestedAt, fact.Scheduled, null, order.SecurityExecutionStartedAt),
                          Timings = events.Where(row => row.OrderId == order.Id).OrderByDescending(row => row.ResultVersion)
                              .ThenByDescending(row => row.Id).Select(row => row.Values).FirstOrDefault(),
                          PlannedEnd = fact.ScheduledEnd
                      };

        var projected = await results.ToArrayAsync(ct);
        var assets = await ReadAdditionalEquipmentAsync(branch.BranchId, projected.Select(row => row.Row.Id), ct);
        var rows = projected.Select(row =>
        {
            var (execution, travel) = SecurityVisitTiming.Read(row.Timings);
            int? plannedMinutes = row.Row.Scheduled is { } startTime && row.PlannedEnd is { } endTime
                ? (int)(endTime - startTime).TotalMinutes : row.Row.PlannedMinutes;
            return row.Row with { PlannedMinutes = plannedMinutes, ExecutionMinutes = execution, TravelMinutes = travel,
                AdditionalEquipment = assets[row.Row.Id].Where(asset => asset.Id != row.Row.AssetId).ToArray() };
        }).ToArray();
        var counts = rows.ToLookup(row => row.Status);
        audit.Log(branch.BranchId, export ? "seguranca.relatorio_ordens_exportar" : "seguranca.relatorio_ordens_consultar", branch: branch.BranchId);
        await db.SaveChangesAsync(ct);
        return new(branch.Branch, rows, Statuses.Keys.ToDictionary(key => key, key => counts[key].Count()),
        [
            new("Por técnico", Group(rows, row => (row.TechnicianId, row.Technician ?? "Sem técnico atribuído"))),
            new("Por cliente", Group(rows, row => (row.ClientId, row.Client))),
            new("Por tipo de ordem", Group(rows, row => (null, row.Kind))),
            new("Por equipamento", EquipmentGroups(rows))
        ], new(rows.Count(row => row.ExecutionMinutes.HasValue), rows.Sum(row => (long)(row.ExecutionMinutes ?? 0)),
            rows.Count(row => row.TravelMinutes.HasValue), rows.Sum(row => (long)(row.TravelMinutes ?? 0))));
    }

    private async Task<ILookup<Guid, SecurityEquipmentReference>> ReadAdditionalEquipmentAsync(Guid branch, IEnumerable<Guid> orders, CancellationToken ct)
    {
        var links = new List<SecurityOrderAsset>();
        foreach (var group in orders.Chunk(500))
            links.AddRange(await WorkService.ActiveAdditionalAssets(db, access.CompanyId, branch).AsNoTracking()
                .Where(row => group.Contains(row.OrderId)).OrderBy(row => row.SequenceNumber).ToArrayAsync(ct));
        return links.ToLookup(row => row.OrderId, WorkService.AdditionalReference);
    }

    private static SecurityOrderGroup[] EquipmentGroups(IReadOnlyList<SecurityOrderReportRow> rows) => rows.SelectMany(Equipments)
        .GroupBy(item => item.Id).Select(group => new SecurityOrderGroup(group.Key,
            group.OrderBy(item => item.Label, StringComparer.Ordinal).First().Label, group.Count()))
        .OrderByDescending(group => group.Total).ThenBy(group => group.Name).ThenBy(group => group.Id).ToArray();

    private static IEnumerable<(Guid? Id, string Label)> Equipments(SecurityOrderReportRow row)
    {
        if (row.AssetId is Guid id && row.AssetSequence is ushort sequence)
            yield return (id, RecordCode.Format(sequence, "EQ") + " · " + row.Asset);
        else if (row.AdditionalEquipment is not { Length: > 0 })
            yield return (null, "Sem equipamento vinculado");
        foreach (var asset in row.AdditionalEquipment ?? []) yield return (asset.Id, asset.Label);
    }

    private static SecurityOrderGroup[] Group(IReadOnlyList<SecurityOrderReportRow> rows,
        Func<SecurityOrderReportRow, (Guid? Id, string Name)> key) => rows.GroupBy(key)
        .Select(group => new SecurityOrderGroup(group.Key.Id, group.Key.Name, group.Count()))
        .OrderByDescending(group => group.Total).ThenBy(group => group.Name).ThenBy(group => group.Id).ToArray();
}
