using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed class ClimateAutomation(TonniDb db, AccessService access, ClimatePlans plans, Product product)
{
    public const string Kind = "clima.gerar_ordem";

    internal static void Schedule(TonniDb db, ClimateRoutine routine, DateOnly? contractEnd)
    {
        routine.AutomationJobId = null;
        if (!routine.Active || !routine.AutomationOwnerId.HasValue || routine.UsageIntervalHours.HasValue && !routine.MeterDue
            || contractEnd.HasValue && routine.NextDay > contractEnd.Value) return;

        var now = DateTimeOffset.UtcNow;
        var scheduled = new QueuedJob { CompanyId = routine.CompanyId, BranchId = routine.BranchId, Kind = Kind,
            Payload = JsonSerializer.Serialize(new { routine = routine.Id, day = routine.NextDay }),
            Available = routine.NextDay <= ClimateAgenda.LocalDay(now) ? now : ClimateAgenda.At(routine.NextDay, TimeOnly.MinValue) };
        routine.AutomationJobId = scheduled.Id;
        db.Jobs.Add(scheduled);
    }

    public async Task<Guid?> ProcessAsync(QueuedJob job, CancellationToken ct)
    {
        if (product.Slug != "climatizacao" || job.Kind != Kind) throw new AccessDenied();
        using var payload = JsonDocument.Parse(job.Payload);
        var values = payload.RootElement;
        var id = values.GetProperty("routine").GetGuid();
        var day = DateOnly.ParseExact(values.GetProperty("day").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct)) throw new AccessDenied();
        var routine = await db.ClimateRoutines.IgnoreQueryFilters().SingleOrDefaultAsync(row => row.Id == id && row.CompanyId == job.CompanyId
            && row.BranchId == job.BranchId && row.Active && row.AutomationJobId == job.Id, ct);
        if (routine?.AutomationOwnerId is not Guid owner)
            return await db.ClimateRoutineRuns.IgnoreQueryFilters().AsNoTracking()
                .Where(row => row.CompanyId == job.CompanyId && row.BranchId == job.BranchId && row.Id == job.Id
                    && row.RoutineId == id && row.PlannedDay == day && row.Automatic)
                .Select(row => (Guid?)row.OrderId).SingleOrDefaultAsync(ct);
        if (routine.NextDay != day || day > ClimateAgenda.LocalDay(DateTimeOffset.UtcNow)) return null;

        await access.ResolveBranchAutomationAsync(owner, job.CompanyId, job.BranchId, ct);
        var order = await plans.GenerateCycleAsync(routine, job.Id, true, ct);
        await GenerateUpcomingForVisitAsync(job, order, owner, ct);
        return order;
    }

    private async Task GenerateUpcomingForVisitAsync(QueuedJob primaryJob, Guid order, Guid owner, CancellationToken ct)
    {
        var visit = await (from link in db.ClimateServiceVisitOrders.AsNoTracking()
                           join item in db.ClimateServiceVisits.AsNoTracking() on link.VisitId equals item.Id
                           where link.CompanyId == primaryJob.CompanyId && link.BranchId == primaryJob.BranchId
                               && link.OrderId == order && link.Released == null
                           select item).SingleOrDefaultAsync(ct);
        if (visit is null) return;
        var through = visit.PlannedOn.AddDays(ClimateServiceVisits.PreventiveVisitWindowDays);
        var included = from link in db.ClimateServiceVisitOrders.AsNoTracking()
                       join run in db.ClimateRoutineRuns.AsNoTracking() on link.OrderId equals run.OrderId
                       where link.CompanyId == visit.CompanyId && link.BranchId == visit.BranchId
                           && link.VisitId == visit.Id && link.Released == null
                       select run.RoutineId;
        var candidates = await (from routine in db.ClimateRoutines.AsNoTracking()
                                join equipment in db.ClimateEquipment.AsNoTracking() on routine.EquipmentId equals equipment.Id
                                join room in db.ClimateRooms.AsNoTracking() on equipment.RoomId equals room.Id
                                join queued in db.Jobs.AsNoTracking() on routine.AutomationJobId equals queued.Id
                                where routine.CompanyId == visit.CompanyId && routine.BranchId == visit.BranchId
                                    && routine.Active && routine.AutomationOwnerId != null && routine.TechnicianId == visit.TechnicianId
                                    && routine.UsageIntervalHours == null && routine.NextDay >= visit.PlannedOn && routine.NextDay <= through
                                    && room.PlaceId == visit.PlaceId && room.Active && !included.Contains(routine.Id)
                                    && queued.CompanyId == visit.CompanyId && queued.BranchId == visit.BranchId && queued.Kind == Kind
                                    && queued.Done == null && queued.Failed == null && queued.Attempts == 0
                                orderby routine.NextDay, routine.Id
                                select routine.Id).ToArrayAsync(ct);
        if (candidates.Length == 0) return;

        const string savepoint = "antes_ordem_preventiva_agrupada";
        var transaction = db.Database.CurrentTransaction ?? throw new InvalidOperationException("A geração exige uma transação.");
        var trackedJob = db.Entry(primaryJob).State != EntityState.Detached;
        foreach (var id in candidates)
        {
            var routine = await db.ClimateRoutines.SingleAsync(item => item.Id == id && item.CompanyId == visit.CompanyId
                && item.BranchId == visit.BranchId, ct);
            await transaction.CreateSavepointAsync(savepoint, ct);
            try
            {
                await access.ResolveBranchAutomationAsync(routine.AutomationOwnerId!.Value, visit.CompanyId, visit.BranchId, ct);
                await plans.GenerateCycleAsync(routine, routine.AutomationJobId!.Value, true, ct, visit.Id);
            }
            catch (Exception error) when (error is AccessDenied or InvalidData or MissingRecord)
            {
                await transaction.RollbackToSavepointAsync(savepoint, ct);
                db.ChangeTracker.Clear();
                if (trackedJob) db.Jobs.Attach(primaryJob);
            }
            await transaction.ReleaseSavepointAsync(savepoint, ct);
        }
        await access.ResolveBranchAutomationAsync(owner, primaryJob.CompanyId, primaryJob.BranchId, ct);
    }
}
