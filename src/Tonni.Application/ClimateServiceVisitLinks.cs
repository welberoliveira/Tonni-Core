using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ClimateServiceVisits
{
    private static IQueryable<ClimateServiceVisitOrder> Links(TonniDb db, WorkOrder order) =>
        Scope(db.ClimateServiceVisitOrders, order.CompanyId, order.BranchId).Where(row => row.OrderId == order.Id);

    private static IQueryable<ClimateServiceVisit> ActiveForOrder(TonniDb db, WorkOrder order) =>
        from link in Links(db, order).AsNoTracking() where link.Released == null
        join visit in Scope(db.ClimateServiceVisits, order.CompanyId, order.BranchId).AsNoTracking() on link.VisitId equals visit.Id
        where visit.Cancelled == null select visit;

    internal static Task<bool> IsLinkedAsync(TonniDb db, WorkOrder order, bool historical, CancellationToken ct) =>
        Links(db, order).AnyAsync(row => historical || row.Released == null, ct);

    internal static async Task RequireArrivalAsync(TonniDb db, WorkOrder order, CancellationToken ct)
    {
        if (await ActiveForOrder(db, order).AnyAsync(row => row.Arrived == null, ct))
            throw new InvalidData("Registre a chegada na visita conjunta antes de executar esta ordem.");
    }

    internal static async Task<ClimateVisitSummary?> ForOrderAsync(TonniDb db, WorkOrder order, CancellationToken ct)
    {
        var row = await (from visit in ActiveForOrder(db, order)
                         join place in Scope(db.ClimatePlaces, order.CompanyId, order.BranchId) on visit.PlaceId equals place.Id
                         select new { visit.Id, visit.PlannedOn, visit.Starts, visit.Ends, place.Name }).SingleOrDefaultAsync(ct);
        if (row is null) return null;
        var start = row.Starts ?? ClimateAgenda.At(row.PlannedOn, TimeOnly.MinValue);
        return new(row.Id, start, row.Ends ?? start, "Visita conjunta", row.Name, null, true, row.Starts.HasValue);
    }

    internal static async Task CheckTimeAsync(TonniDb db, Guid company, Guid branch, Guid technician, DateTimeOffset begins,
        DateTimeOffset ends, Guid? ignore, CancellationToken ct)
    {
        if (await Scope(db.ClimateServiceVisits, company, branch).AnyAsync(row => row.Id != ignore && row.Cancelled == null
            && row.TechnicianId == technician && row.Starts < ends && row.Ends > begins, ct))
            throw new ConcurrentEdit("O profissional já tem uma visita conjunta nesse horário.");
    }

    internal const int PreventiveVisitWindowDays = 7;

    internal static async Task AttachRoutineAsync(TonniDb db, ClimateRoutine routine, Guid order, Guid client, Guid? visitId, CancellationToken ct)
    {
        var equipment = await ClimateAssets.OrderEquipmentAsync(db, routine.CompanyId, routine.BranchId, order, ct) ?? throw new MissingRecord();
        var siteMode = await Scope(db.ClimatePlaces, routine.CompanyId, routine.BranchId).AsNoTracking()
            .Where(row => row.Id == equipment.PlaceId).Select(row => row.PreventiveMode).SingleAsync(ct);
        var mode = siteMode ?? await ClimateCompanyIdentity.ReadPreventiveModeAsync(db, routine.CompanyId, ct);
        if (mode == ClimatePreventiveModes.PerEquipment) return;
        var visit = await DbScope.OpenClimateServiceVisitAsync(db, routine, client, equipment.PlaceId,
            PreventiveVisitWindowDays, visitId, ct);
        AddLink(db, routine.CompanyId, routine.BranchId, visit, order);
    }

    private static void AddLink(TonniDb db, Guid company, Guid branch, Guid visit, Guid order) =>
        db.ClimateServiceVisitOrders.Add(new() { CompanyId = company, BranchId = branch, VisitId = visit, OrderId = order });
}
