using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopChargeFilter(string? Origin, bool ByIssueDate);
public sealed record WorkshopChargeTotals(int Count, decimal Amount, decimal Balance);

public sealed partial class WorkshopReceivables
{
    public const string WithBalance = "Em aberto";
    public const string WorkshopOrder = "ordem";
    public const string ManualCharge = "avulsa";
    public bool IsWorkshop => product.Slug == "extintores";

    private sealed class ScheduleRow
    {
        public required WorkshopReceivable Title { get; init; }
        public int? PartNumber { get; init; }
        public DateOnly DueOn { get; init; }
        public decimal Amount { get; init; }
        public decimal Received { get; init; }
        public decimal ClosedPrincipalCharges { get; init; }
    }

    private IQueryable<ScheduleRow> Schedule(string? search, string? status, DateOnly? from, DateOnly? to, bool byPart,
        string? category, Guid? client, WorkshopChargeFilter? workshop, DateOnly today)
    {
        if (!string.IsNullOrWhiteSpace(status) && !Statuses.Contains(status) && !((IsWorkshop || IsWater || IsRental) && status == WithBalance) || to < from)
            throw new InvalidData("Confira a situação e o período da cobrança.");
        var rows = FilteredTitles(search, category);
        if (client.HasValue) rows = rows.Where(row => row.ClientUnitId == client);
        if (workshop is not null)
        {
            if (!IsWorkshop) throw new InvalidData("Este filtro está disponível em Extintores.");
            rows = workshop.Origin switch
            {
                null or "" => rows,
                WorkshopOrder => rows.Where(row => row.OrderId != null),
                ManualCharge => rows.Where(row => row.OrderId == null),
                _ => throw new InvalidData("Selecione uma origem de cobrança válida.")
            };
        }
        var rental = IsRental;
        var schedule = byPart
            ? from part in Parts join title in rows on part.ReceivableId equals title.Id
              select new ScheduleRow { Title = title, PartNumber = part.Number, DueOn = part.DueOn, Amount = part.Amount, Received = part.Received,
                  ClosedPrincipalCharges = rental ? part.ClosedPrincipalCharges : 0 }
            : rows.Select(title => new ScheduleRow { Title = title, DueOn = title.DueOn, Amount = title.Amount, Received = title.Received,
                ClosedPrincipalCharges = rental ? title.ClosedPrincipalCharges : 0 });
        if (workshop?.ByIssueDate == true)
        {
            if (from.HasValue) schedule = schedule.Where(row => row.Title.IssuedOn >= from);
            if (to.HasValue) schedule = schedule.Where(row => row.Title.IssuedOn <= to);
        }
        else
        {
            if (from.HasValue) schedule = schedule.Where(row => row.DueOn >= from);
            if (to.HasValue) schedule = schedule.Where(row => row.DueOn <= to);
        }
        return status switch
        {
            Open => schedule.Where(row => row.Title.CancelledAt == null && row.DueOn >= today && row.Received == 0),
            WithBalance => schedule.Where(row => row.Title.CancelledAt == null && (row.Received < row.Amount || row.ClosedPrincipalCharges > 0)),
            WorkshopPayables.Partial => schedule.Where(row => row.Title.CancelledAt == null && row.DueOn >= today && row.Received > 0
                && (row.Received < row.Amount || row.ClosedPrincipalCharges > 0)),
            WorkshopPayables.Overdue => schedule.Where(row => row.Title.CancelledAt == null && row.DueOn < today
                && (row.Received < row.Amount || row.ClosedPrincipalCharges > 0)),
            WorkshopPayables.Settled => schedule.Where(row => row.Title.CancelledAt == null && row.Received >= row.Amount && row.ClosedPrincipalCharges == 0),
            WorkshopPayables.Cancelled => schedule.Where(row => row.Title.CancelledAt != null),
            _ => schedule
        };
    }

    internal IQueryable<WaterOpenPart> WaterOpenParts(string? search, DateOnly? from, DateOnly? to)
    {
        if (!IsWater) throw new MissingRecord();
        Require();
        return Schedule(search, WithBalance, from, to, true, null, null, null, WorkshopPayables.Today)
            .Select(row => new WaterOpenPart
            {
                Id = row.Title.Id, Number = row.Title.SequenceNumber, Part = row.PartNumber, Counterparty = row.Title.ClientName,
                Description = row.Title.Description, Due = row.DueOn, Amount = row.Amount, Settled = row.Received
            });
    }

    internal async Task<WorkshopChargeTotals> WorkshopTotalsAsync(string? search, string? status, DateOnly? from, DateOnly? to,
        WorkshopChargeFilter filter, CancellationToken ct)
    {
        Require();
        var schedule = Schedule(search, status, from, to, true, null, null, filter, WorkshopPayables.Today);
        return await schedule.GroupBy(_ => 1).Select(group => new WorkshopChargeTotals(group.Count(),
            group.Sum(row => row.Amount), group.Sum(row => row.Title.CancelledAt == null ? row.Amount - row.Received : 0)))
            .SingleOrDefaultAsync(ct) ?? new(0, 0, 0);
    }
}
