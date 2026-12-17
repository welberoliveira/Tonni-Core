using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed class SecurityOrderFacts
{
    public required WorkOrder Order { get; init; }
    public required string Status { get; init; }
    public required string Kind { get; init; }
    public Guid? AssetId { get; init; }
    public DateTimeOffset? Scheduled { get; init; }
    public DateTimeOffset? ScheduledEnd { get; init; }

    public static IQueryable<SecurityOrderFacts> Read(TonniDb db, IQueryable<WorkOrder> orders, Guid company, Guid branch)
    {
        var visits = db.SecurityVisits.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch);
        var occurrences = db.SecurityOccurrences.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch);
        var reopenings = db.SecurityReopenings.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch);
        return from order in orders
               join visit in visits on order.Id equals visit.OrderId into scheduled
               from visit in scheduled.DefaultIfEmpty()
               let occurrenceId = occurrences.Where(row => row.OrderId == order.Id).Select(row => (Guid?)row.Id).FirstOrDefault()
                   ?? reopenings.Where(row => row.OrderId == order.Id).Select(row => (Guid?)row.OccurrenceId).FirstOrDefault()
               select new SecurityOrderFacts
               {
                   Order = order,
                   Status = order.Archived ? "arquivada" : order.Closed != null ? "concluida"
                       : order.Step > 0 || order.SecurityExecutionStartedAt != null ? SecurityOrderExecution.InProgress : SecurityOrderExecution.Pending,
                   Kind = order.SecurityKind ?? (visit == null ? null : visit.Kind) ?? (occurrenceId.HasValue ? "Corretiva" : SecurityOrderReports.Unclassified),
                   AssetId = order.SecurityAssetId ?? (visit == null || visit.Cancelled != null ? null : visit.AssetId)
                       ?? occurrences.Where(row => row.Id == occurrenceId).Select(row => row.AssetId).FirstOrDefault(),
                   Scheduled = visit == null || visit.Cancelled != null ? null : visit.Starts,
                   ScheduledEnd = visit == null || visit.Cancelled != null ? null : visit.Ends
               };
    }
}
