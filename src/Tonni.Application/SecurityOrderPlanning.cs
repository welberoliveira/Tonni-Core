using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityOrderPlanningInput(DateTime? RequestedAt = null, int? EstimatedMinutes = null, string? InternalNotes = null,
    SecurityOrderAppointmentInput? Appointment = null, bool CancelAppointment = false);
public sealed record SecurityOrderAppointmentInput(DateTime Starts, Guid SiteId, Guid? SystemId = null, Guid? ChecklistId = null);
public sealed record SecurityOrderAppointment(Guid Id, Guid SiteId, Guid? SystemId, Guid? ChecklistId, DateTimeOffset Starts, DateTimeOffset Ends,
    DateTimeOffset? Cancelled);

public sealed partial class WorkService
{
    private IQueryable<SecurityVisit> SecurityVisitsFor(Guid order) => db.SecurityVisits
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.OrderId == order);

    private async Task ApplySecurityPlanningAsync(WorkOrder order, SecurityOrderPlanningInput input, SecurityVisit? existing, CancellationToken ct)
    {
        if (product.Slug != "seguranca") throw new InvalidData("O planejamento pertence à Segurança Eletrônica.");
        if (existing is { DirectOrder: false }) throw new InvalidData("Altere a visita na agenda de origem.");
        if (input.Appointment is not null && input.CancelAppointment) throw new InvalidData("Escolha agendar ou cancelar a visita.");
        DateTimeOffset? requested = input.RequestedAt is DateTime date
            ? SecurityScheduling.FromLocalDateTime(date, "a solicitação") : null;
        var notes = CompanyService.Text(input.InternalNotes, "Observações internas", 2000, false);
        if (input.EstimatedMinutes is < 15 or > 480) throw new InvalidData("A duração deve ficar entre 15 e 480 minutos.");
        var active = existing is { Cancelled: null };
        if (input.Appointment is { } appointment)
        {
            access.RequireAdmin();
            if (input.EstimatedMinutes is not int minutes) throw new InvalidData("Informe a duração prevista para agendar.");
            var start = SecurityScheduling.FromLocalDateTime(appointment.Starts, "o agendamento");
            var end = start.AddMinutes(minutes);
            if (end > order.Due) throw new InvalidData("A visita deve terminar até o prazo da ordem.");
            if (requested > start) throw new InvalidData("A solicitação deve ocorrer antes ou no início da visita.");
            await BindDirectVisitAsync(order, existing, appointment, start, end, ct);
        }
        else if (active && input.CancelAppointment)
        {
            access.RequireAdmin();
            await EnsureVisitCanChangeAsync(order, ct);
            existing!.Cancelled = DateTimeOffset.UtcNow;
            existing.Version++;
            security.Log(order.Id, "seguranca.ordem_desagendar", detail: $"Início previsto: {existing.Starts:O}");
        }
        else if (active && (input.EstimatedMinutes != (int)(existing!.Ends - existing.Starts).TotalMinutes
            || requested > existing.Starts || existing.Ends > order.Due))
            throw new InvalidData("Confira a solicitação, a duração e o prazo com o agendamento atual.");

        order.SecurityRequestedAt = requested;
        order.SecurityEstimatedMinutes = input.EstimatedMinutes;
        order.SecurityInternalNotes = notes.Length == 0 ? null : notes;
    }

    private async Task BindDirectVisitAsync(WorkOrder order, SecurityVisit? existing, SecurityOrderAppointmentInput appointment,
        DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
    {
        if (order.AssignedId is not Guid technician) throw new InvalidData("Defina o responsável para agendar a visita.");
        var visit = existing ?? new SecurityVisit { CompanyId = order.CompanyId, BranchId = order.BranchId, OrderId = order.Id, DirectOrder = true };
        var site = await db.SecuritySites.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == order.CompanyId &&
            row.BranchId == order.BranchId && row.Id == appointment.SiteId && row.ClientUnitId == order.ClientUnitId && row.Active, ct)
            ?? throw new InvalidData("Selecione uma unidade monitorada ativa do cliente da ordem.");
        var asset = order.SecurityAssetId is Guid equipment ? await db.SecurityAssets.AsNoTracking().SingleOrDefaultAsync(row =>
            row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.SiteId == site.Id && row.Id == equipment && row.Active, ct)
            ?? throw new InvalidData("Escolha a unidade do equipamento vinculado à ordem.") : null;
        var systemId = appointment.SystemId ?? asset?.SystemId;
        if (asset is not null && asset.SystemId != systemId) throw new InvalidData("Selecione o sistema do equipamento da ordem.");
        var system = systemId is Guid linked ? await db.SecuritySystems.AsNoTracking().SingleOrDefaultAsync(row =>
            row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.SiteId == site.Id && row.Id == linked && row.Active, ct)
            ?? throw new InvalidData("Selecione um sistema ativo da unidade informada.") : null;
        var previousTemplate = visit.ChecklistRevisionId is Guid revision
            ? await db.SecurityChecklistRevisions.AsNoTracking().Where(row => row.CompanyId == order.CompanyId
                && row.BranchId == order.BranchId && row.Id == revision).Select(row => (Guid?)row.ChecklistId).SingleOrDefaultAsync(ct) : null;
        var kind = order.SecurityKind ?? SecurityOrderReports.Unclassified;
        if (existing is { Cancelled: null } && (visit.SiteId, visit.SystemId, visit.AssetId, visit.TechnicianId, visit.Kind, visit.Starts, visit.Ends, previousTemplate)
            == (site.Id, systemId, asset?.Id, technician, kind, start, end, appointment.ChecklistId)) return;

        await EnsureVisitCanChangeAsync(order, ct);
        await ValidateAssignmentAsync(technician, ct);
        if (await DbScope.SecurityVisitOverlapsAsync(db, order.CompanyId, order.BranchId, technician, visit.Id, start, end, ct))
            throw new ConcurrentEdit("O responsável já está agendado neste horário.");
        if (appointment.ChecklistId is Guid template)
        {
            if (system is null) throw new InvalidData("Selecione o sistema relacionado ao checklist.");
            if (visit.SystemId != systemId || previousTemplate != appointment.ChecklistId)
                visit.ChecklistRevisionId = (await SecurityChecklists.SnapshotAsync(db, access, template, system.Kind, ct)).Id;
        }
        else visit.ChecklistRevisionId = null;

        var previousStart = existing?.Starts;
        visit.SiteId = site.Id;
        visit.SystemId = systemId;
        visit.AssetId = asset?.Id;
        visit.TechnicianId = technician;
        visit.Kind = kind;
        visit.Starts = start;
        visit.Ends = end;
        visit.Cancelled = null;
        if (existing is null) db.SecurityVisits.Add(visit);
        else visit.Version++;
        security.Log(order.Id, existing is null ? "seguranca.ordem_agendar" : "seguranca.ordem_reagendar",
            detail: $"Início anterior: {previousStart:O} · Janela registrada: {start:O} a {end:O}");
    }

    private async Task EnsureVisitCanChangeAsync(WorkOrder order, CancellationToken ct)
    {
        if (await SecurityChecklistConfirmedAsync(order, ct))
            throw new InvalidData("O agendamento fica registrado depois da confirmação do checklist.");
    }

    private Task<bool> SecurityChecklistConfirmedAsync(WorkOrder order, CancellationToken ct) =>
        db.WorkEvents.AsNoTracking().AnyAsync(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.OrderId == order.Id && row.Stage == "checklists" && !row.Held, ct);
}
