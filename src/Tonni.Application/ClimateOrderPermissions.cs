using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateOrderAssignment(Guid? Technician, int Version);

public sealed partial class WorkService
{
    private void RequireWorkPermission(string action)
    {
        if (product.Slug == "climatizacao") ClimatePermissions.RequireOrder(access.Unit, action);
        else access.Require(Permission.Operations);
    }

    public async Task AssignClimateOrderAsync(Guid id, ClimateOrderAssignment assignment, CancellationToken ct)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        RequireWorkPermission(ClimatePermissions.OrdersAssign);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();

        var order = await Visible().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (order.Version != assignment.Version) throw new ConcurrentEdit();
        if (order.Closed.HasValue || order.Archived) throw new InvalidData("Atribua técnicos apenas a ordens abertas e ativas.");
        if (order.AssignedId == assignment.Technician) return;
        if (await HasPendingApprovalAsync(id, ct)) throw new InvalidData("Decida a aprovação pendente antes de atribuir a ordem.");
        await RequireClimateOrderOutsideAgendaAsync(order, ct);
        await ValidateAssignmentAsync(assignment.Technician, ct);

        order.AssignedId = assignment.Technician;
        order.Version++;
        security.Log(id, "clima.ordem_atribuir");
        await SaveOperationAsync(ct);
    }

    private async Task RequireClimateOrderOutsideAgendaAsync(WorkOrder order, CancellationToken ct)
    {
        if (await ClimateServiceVisits.IsLinkedAsync(db, order, false, ct) ||
            await db.ClimateVisits.AnyAsync(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
                && row.OrderId == order.Id && row.Cancelled == null, ct))
            throw new InvalidData("O cliente, o responsável e o prazo desta ordem estão vinculados à agenda técnica.");
    }
}
