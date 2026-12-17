using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateCommissionFilter(DateOnly? From, DateOnly? To, Guid? Technician, Guid? Client,
    string? Status, int Page, int? Size = null);
public sealed record ClimateCommissionTotals(decimal Pending, decimal Paid, decimal Cancelled);
public sealed record ClimateCommissionPage(DateOnly From, DateOnly To, int Page, int Size, int Total, int Overall,
    ClimateCommissionTotals Totals, IReadOnlyDictionary<string, int> Counts, IReadOnlyList<ClimateCommissionRow> Rows);

public sealed partial class ClimateCosts
{
    private const string CommissionArchived = "arquivada";
    private const string CommissionCancelled = "repasse-cancelado";
    private const string CommissionPaid = "repassada";
    private const string CommissionWaiting = "aguardando-recebimento";
    private const string CommissionAvailable = "disponivel";
    private const string CommissionPartial = "repasse-parcial";
    private const string CommissionOpen = "repasse-em-aberto";
    public static IReadOnlyList<int> CommissionPageSizes { get; } = [10, 25, 30, 50, 100];
    public static IReadOnlyDictionary<string, string> CommissionStatuses { get; } = new Dictionary<string, string>
    {
        [CommissionWaiting] = "Aguardando recebimento", [CommissionAvailable] = "Disponível para repasse",
        [CommissionOpen] = "Repasse em aberto", [CommissionPartial] = "Repasse parcial", [CommissionPaid] = "Repassada",
        [CommissionCancelled] = "Repasse cancelado", [CommissionArchived] = "Arquivada"
    };

    public async Task<IReadOnlyList<ClimateChoice>> CommissionRecipientsAsync(CancellationToken ct)
    {
        Require();
        return await CommissionRules().OrderBy(row => row.Name).ThenBy(row => row.Technician)
            .Select(row => new ClimateChoice(row.Technician, row.Name)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<ClimateChoice>> CommissionClientsAsync(CancellationToken ct)
    {
        Require();
        return await (from unit in Local(db.ClientUnits).AsNoTracking()
                      join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                      where client.CompanyId == access.CompanyId
                      orderby client.Name, unit.Id
                      select new ClimateChoice(unit.Id, client.Name)).ToArrayAsync(ct);
    }

    public Task<IReadOnlyList<ClimateCommissionRow>> CommissionsAsync(DateOnly? from, DateOnly? to, Guid? technician,
        Guid? client, int page, CancellationToken ct)
    {
        Require();
        var period = Filter(from, to, Commission, null, null, null, false);
        return ReadCommissionsAsync(CommissionEntries(period, technician, client), Math.Clamp(page, 1, 10000), PageSize,
            PageSize + 1, ct);
    }

    public async Task<ClimateCommissionPage> CommissionLedgerAsync(ClimateCommissionFilter input, CancellationToken ct)
    {
        Require();
        var period = Filter(input.From, input.To, Commission, null, null, null, false);
        var size = input.Size ?? 30;
        if (!CommissionPageSizes.Contains(size)) throw new InvalidData("Selecione uma quantidade válida de itens por página.");
        var status = string.IsNullOrWhiteSpace(input.Status) ? null : input.Status;
        if (status is not null && !CommissionStatuses.ContainsKey(status)) throw new InvalidData("Selecione uma situação válida.");

        var records = CommissionEntries(period, input.Technician, input.Client);
        var summary = await records.GroupBy(row => row.State.Status).Select(group => new
        {
            Status = group.Key, Count = group.Count(), Paid = group.Sum(row => row.State.Transferred),
            Remaining = group.Sum(row => row.State.Cost.Amount - row.State.Transferred)
        }).ToArrayAsync(ct);
        var counts = summary.ToDictionary(row => row.Status, row => row.Count);
        var overall = summary.Sum(row => row.Count);
        var total = status is null ? overall : counts.GetValueOrDefault(status);
        if (status is not null) records = records.Where(row => row.State.Status == status);
        var page = Math.Clamp(input.Page, 1, 10000);
        var rows = await ReadCommissionsAsync(records, page, size, size, ct);
        var totals = new ClimateCommissionTotals(
            summary.Where(row => row.Status is CommissionWaiting or CommissionAvailable or CommissionOpen or CommissionPartial)
                .Sum(row => row.Remaining),
            summary.Sum(row => row.Paid),
            summary.Where(row => row.Status is CommissionCancelled or CommissionArchived).Sum(row => row.Remaining));
        return new(period.From, period.To, page, size, total, overall, totals, counts, rows);
    }

    private IQueryable<CommissionEntry> CommissionEntries(ClimateCostFilter period, Guid? technician, Guid? client)
    {
        var costs = Local(db.ClimateCostEntries).AsNoTracking().Where(cost => cost.CommissionRuleId.HasValue && cost.OrderId.HasValue &&
            cost.OccurredOn >= period.From && cost.OccurredOn <= period.To);
        return from state in CommissionStates(costs)
               join rule in Local(db.ClimateCommissionRules).AsNoTracking() on state.Cost.CommissionRuleId equals (Guid?)rule.Id
               join order in Local(db.Orders).AsNoTracking() on state.Cost.OrderId equals (Guid?)order.Id
               join unit in Local(db.ClientUnits).AsNoTracking() on order.ClientUnitId equals unit.Id
               join customer in db.Clients.AsNoTracking() on unit.ClientId equals customer.Id
               where customer.CompanyId == access.CompanyId && (!technician.HasValue || rule.TechnicianId == technician)
                   && (!client.HasValue || order.ClientUnitId == client)
               select new CommissionEntry { State = state, Order = order.Id, Sequence = order.SequenceNumber, Client = customer.Name };
    }

    private async Task<IReadOnlyList<ClimateCommissionRow>> ReadCommissionsAsync(IQueryable<CommissionEntry> records, int page,
        int size, int take, CancellationToken ct)
    {
        var window = await records.OrderByDescending(row => row.State.Cost.OccurredOn)
            .ThenByDescending(row => row.State.Cost.SequenceNumber).ThenBy(row => row.State.Cost.Id)
            .Skip((page - 1) * size).Take(take).ToArrayAsync(ct);
        var rows = window.Select(row =>
        {
            var cost = row.State.Cost;
            return new ClimateCommissionRow(cost.Id, RecordCode.Format(cost.SequenceNumber, Prefix), row.Order,
                RecordCode.Format(row.Sequence, RecordCode.OrderPrefix), cost.OccurredOn, cost.Beneficiary, row.Client,
                cost.CommissionMode!, cost.CommissionRate!.Value, cost.CommissionBasis!.Value, cost.Amount,
                CommissionStatuses[row.State.Status]);
        }).ToArray();
        audit.Log(access.BranchId, "clima.comissao_consultar");
        await db.SaveChangesAsync(ct);
        return rows;
    }

    private sealed class CommissionEntry
    {
        public required CommissionState State { get; init; }
        public Guid Order { get; init; }
        public ushort Sequence { get; init; }
        public required string Client { get; init; }
    }
}