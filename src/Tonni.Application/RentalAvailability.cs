using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalAvailabilityInput(Guid? Branch, string? Equipment, DateOnly? From, DateOnly? Until, int Quantity = 1, int Page = 1);
public sealed record RentalAvailabilityDay(DateOnly Date, int Available);
public sealed record RentalAvailabilityBlock(string Status, DateOnly Starts, DateOnly? Ends, Guid? Order, string? OrderCode, Guid? Maintenance,
    Guid? Booking = null, DateOnly? HoldUntil = null);
public sealed record RentalAvailabilityItem(Guid Id, string Code, string Name, IReadOnlyList<RentalAvailabilityBlock> Blocks);
public sealed record RentalAvailabilityView(Guid Branch, string BranchName, DateOnly From, DateOnly Until, int Requested, int Units, int Available,
    IReadOnlyList<RentalAvailabilityDay> Days, IReadOnlyList<RentalAvailabilityItem> Items, int Page, bool More);

public sealed class RentalAvailability(TonniDb db, Access access, Product product)
{
    public const string Title = "Disponibilidade e calendário";
    public const int PageSize = 30;
    public static DateOnly Today => DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)).Date);

    public IReadOnlyList<AllowedUnit> Branches()
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        return access.Units.Where(unit => unit.CompanyId == access.CompanyId && unit.Active && unit.Can(Permission.Operations)).ToArray();
    }

    public async Task<RentalAvailabilityView> ReadAsync(RentalAvailabilityInput input, CancellationToken ct)
    {
        var branch = Branches().SingleOrDefault(item => item.BranchId == (input.Branch ?? access.BranchId)) ?? throw new AccessDenied();
        var today = Today;
        var start = input.From ?? today;
        if (start.Year is < 2000 or > 2100) throw new InvalidData("Informe uma data inicial entre 2000 e 2100.");
        var end = input.Until ?? start.AddDays(7);
        if (end.Year is < 2000 or > 2100 || start >= end || end.DayNumber - start.DayNumber > 93)
            throw new InvalidData("Informe um período de 1 a 93 dias. A data de devolução precisa ser posterior ao início.");
        if (input.Quantity is < 1 or > 65535) throw new InvalidData("Informe uma quantidade entre 1 e 65.535 equipamentos.");
        var term = CompanyService.Text(input.Equipment, "Equipamento", 150, false);
        var assets = db.Catalog.AsNoTracking().Where(row => row.CompanyId == branch.CompanyId && row.BranchId == branch.BranchId && row.Active);
        if (term.Length != 0) assets = assets.Where(row => row.Code.Contains(term) || row.Name.Contains(term)
            || db.RentalAssetProfiles.Any(profile => profile.CompanyId == row.CompanyId && profile.BranchId == row.BranchId
                && profile.Id == row.Id && (profile.ManagedCategory == null ? profile.Category : profile.ManagedCategory.Name).Contains(term)));
        var inventory = await assets.OrderBy(row => row.Name).ThenBy(row => row.Code)
            .Select(row => new { row.Id, row.Code, row.Name }).ToListAsync(ct);
        var reservations = await (from booking in ReservationsDuring(db, branch.CompanyId, branch.BranchId, today, start, end)
                                  join asset in assets on booking.Asset equals asset.Code
                                  join order in db.Orders.AsNoTracking() on booking.OrderId equals order.Id
                                  join source in RentalBookings.Within(db, branch.CompanyId, branch.BranchId).AsNoTracking()
                                      on booking.OrderId equals source.OrderId into sources
                                  from source in sources.DefaultIfEmpty()
                                  select new { asset.Id, booking.Starts, booking.Ends, booking.Overdue, booking.OrderId, order.SequenceNumber, order.AssignedId,
                                      Booking = source == null ? (Guid?)null : source.Id })
            .ToListAsync(ct);
        var maintenance = await (from visit in MaintenanceDuring(db, branch.CompanyId, branch.BranchId, start, end)
                                 join asset in assets on visit.AssetId equals asset.Id
                                 select new { visit.Id, visit.AssetId, visit.Starts, visit.ReleasedOn }).ToListAsync(ct);
        var holds = await (from hold in HoldsDuring(db, branch.CompanyId, branch.BranchId, today, start, end)
                           join asset in assets on hold.Code equals asset.Code
                           select new { Asset = asset.Id, hold.Booking.Id, hold.Booking.OwnerId, hold.Booking.Starts, hold.Booking.Ends, hold.Booking.ValidUntil })
            .ToListAsync(ct);
        var conflicts = reservations.Select(row =>
        {
            var mayView = branch.Administrator || row.AssignedId == access.User.Id;
            return (Asset: row.Id, Block: new RentalAvailabilityBlock(row.Overdue ? "Prazo vencido · liberação pendente" : "Reservado", row.Starts,
                row.Overdue ? null : row.Ends, mayView ? row.OrderId : null,
                mayView ? RecordCode.Format(row.SequenceNumber, RecordCode.OrderPrefix) : null, null, mayView ? row.Booking : null));
        }).Concat(maintenance.Select(row => (Asset: row.AssetId, Block: new RentalAvailabilityBlock(row.ReleasedOn.HasValue ? "Manutenção concluída"
            : row.Starts > today ? "Manutenção agendada" : "Em manutenção",
            row.Starts, row.ReleasedOn, null, null, row.Id))))
            .Concat(holds.Select(row => (Asset: row.Asset, Block: new RentalAvailabilityBlock("Bloqueio provisório", row.Starts, row.Ends, null, null, null,
                branch.Administrator || row.OwnerId == access.User.Id ? row.Id : null, row.ValidUntil))))
            .ToLookup(row => row.Asset, row => row.Block);

        var days = Enumerable.Range(0, end.DayNumber - start.DayNumber).Select(start.AddDays).Select(day =>
            new RentalAvailabilityDay(day, inventory.Count(item => !conflicts[item.Id].Any(block => block.Starts <= day && (block.Ends is null || block.Ends > day))))).ToArray();
        var page = Math.Clamp(input.Page, 1, 2200);
        var rows = inventory.Skip((page - 1) * PageSize).Take(PageSize + 1)
            .Select(row => new RentalAvailabilityItem(row.Id, row.Code, row.Name, conflicts[row.Id].OrderBy(block => block.Starts).ToArray())).ToArray();
        return new(branch.BranchId, branch.Branch, start, end, input.Quantity, inventory.Count,
            inventory.Count(row => !conflicts.Contains(row.Id)), days, rows.Take(PageSize).ToArray(), page, rows.Length > PageSize);
    }

    internal sealed class ReservationWindow
    {
        public Guid OrderId { get; init; }
        public string Asset { get; init; } = "";
        public DateOnly Starts { get; init; }
        public DateOnly Ends { get; init; }
        public bool Overdue { get; init; }
    }

    internal static IQueryable<ReservationWindow> ReservationsDuring(TonniDb db, Guid company, Guid branch, DateOnly today, DateOnly from, DateOnly? until) =>
        db.Reservations.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && row.Active
            && (until == null || row.Starts < until))
            .Select(row => new ReservationWindow { OrderId = row.OrderId, Asset = row.Asset, Starts = row.Starts, Ends = row.Ends,
                Overdue = row.Ends <= today && db.WorkEvents.Any(entry => entry.CompanyId == company && entry.BranchId == branch
                    && entry.OrderId == row.OrderId && !entry.Held && entry.Stage == "saidas") })
            .Where(row => row.Ends > from || row.Overdue);

    internal static IQueryable<RentalMaintenance> MaintenanceDuring(TonniDb db, Guid company, Guid branch, DateOnly from, DateOnly until) =>
        db.RentalMaintenance.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && !row.Cancelled
            && row.Starts < until && (row.ReleasedOn == null || row.ReleasedOn > from && row.ReleasedOn > row.Starts));

    internal sealed class HoldWindow
    {
        public RentalBooking Booking { get; init; } = null!;
        public string Code { get; init; } = "";
    }

    internal static IQueryable<HoldWindow> HoldsDuring(TonniDb db, Guid company, Guid branch, DateOnly today, DateOnly start, DateOnly end) =>
        from booking in db.RentalBookings.AsNoTracking()
        join item in db.RentalBookingItems.AsNoTracking() on booking.Id equals item.BookingId
        where booking.CompanyId == company && booking.BranchId == branch && item.CompanyId == company && item.BranchId == branch
            && booking.HeldSince != null && booking.Confirmed == null && booking.Cancelled == null && booking.ValidUntil >= today
            && booking.Starts < end && booking.Ends > start
        select new HoldWindow { Booking = booking, Code = item.Code };

    internal static async Task CheckReservationAsync(TonniDb db, WorkOrder order, string asset, DateOnly start, DateOnly until, CancellationToken ct,
        Guid? ownBooking = null, bool ignoreOwnOrder = false)
    {
        if (await ReservationsDuring(db, order.CompanyId, order.BranchId, Today, start, until).AnyAsync(row => row.Asset == asset
            && (!ignoreOwnOrder || row.OrderId != order.Id), ct))
            throw new ConcurrentEdit("O equipamento já tem uma reserva concorrente ou está com devolução em atraso.");
        if (await HoldsDuring(db, order.CompanyId, order.BranchId, Today, start, until).AnyAsync(row => row.Code == asset
            && row.Booking.Id != ownBooking && row.Booking.OrderId != order.Id, ct))
            throw new ConcurrentEdit("O equipamento tem um bloqueio provisório no período.");
        await CheckMaintenanceAsync(db, order, asset, start, until, ct);
    }

    internal static async Task CheckMaintenanceAsync(TonniDb db, WorkOrder order, string asset, DateOnly start, DateOnly until, CancellationToken ct)
    {
        if (await (from visit in MaintenanceDuring(db, order.CompanyId, order.BranchId, start, until)
                   join item in db.Catalog.AsNoTracking() on visit.AssetId equals item.Id
                   where item.Code == asset select visit.Id).AnyAsync(ct))
            throw new ConcurrentEdit("O equipamento está bloqueado para manutenção no período.");
    }
}
