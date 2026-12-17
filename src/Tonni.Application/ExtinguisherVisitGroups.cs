using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ExtinguisherVisitGroupInput(Guid Operation, string Title, DateOnly StartsOn, DateOnly EndsOn, Guid TechnicianId, int Version = 0);

public sealed record ExtinguisherVisitGroupRow
{
    public required Guid Id { get; init; }
    public required ushort SequenceNumber { get; init; }
    public required string Title { get; init; }
    public required DateOnly StartsOn { get; init; }
    public required DateOnly EndsOn { get; init; }
    public required Guid TechnicianId { get; init; }
    public required string Technician { get; init; }
    public required int Version { get; init; }
    public bool Archived { get; init; }
    public int Visits { get; init; }
    public int Confirmed { get; init; }
    public int Completed { get; init; }
    public string Code => RecordCode.Format(SequenceNumber, ExtinguisherSchedule.GroupPrefix);
    public string Status => Archived ? "Arquivado" : Visits == 0 ? "Sem visitas ativas" : Completed == Visits ? "Concluído"
        : Confirmed == Visits ? "Confirmado" : Confirmed > 0 ? "Confirmação parcial" : "A confirmar";
}

public sealed record ExtinguisherVisitGroupPage(IReadOnlyList<ExtinguisherVisitGroupRow> Items, bool HasMore);
public sealed record ExtinguisherVisitChoices(IReadOnlyList<ExtinguisherAppointmentRow> Items, bool HasMore);
public sealed record ExtinguisherVisitGroupDetail(ExtinguisherVisitGroupRow Group, IReadOnlyList<ExtinguisherAppointmentRow> Visits);

public sealed partial class ExtinguisherSchedule
{
    public const string GroupPath = "/agenda/grupos";
    public const string GroupPrefix = "AG";
    public const int GroupPageSize = 25;
    private const int MaxGroupVisits = 100;
    private IQueryable<ExtinguisherVisitGroup> GroupRecords => db.ExtinguisherVisitGroups.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<ExtinguisherVisitState> VisitStates => db.ExtinguisherVisitStates.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    private IQueryable<ExtinguisherVisitGroupRow> GroupRows()
    {
        var administrator = access.Unit.Administrator;
        var actor = access.User.Id;
        return from item in GroupRecords.AsNoTracking()
               join account in db.Accounts on item.TechnicianId equals account.Id
               where administrator || item.TechnicianId == actor
               select new ExtinguisherVisitGroupRow
               {
                   Id = item.Id, SequenceNumber = item.SequenceNumber, Title = item.Title, StartsOn = item.StartsOn, EndsOn = item.EndsOn,
                   TechnicianId = item.TechnicianId, Technician = account.Name, Archived = item.ArchivedAt != null, Version = item.Version
               };
    }

    public async Task<ExtinguisherVisitGroupPage> ListGroupsAsync(DateOnly from, DateOnly to, string? search, Guid? technician, bool archived,
        int page, CancellationToken ct)
    {
        Require();
        if (from.Year < 1000 || from > to) throw new InvalidData("Confira o período da consulta.");
        var query = GroupRows().Where(row => row.Archived == archived && row.StartsOn <= to && row.EndsOn >= from);
        if (technician is Guid selected) query = query.Where(row => row.TechnicianId == selected);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var sequence = RecordCode.Parse(term, GroupPrefix);
            query = query.Where(row => row.Title.Contains(term) || sequence.HasValue && row.SequenceNumber == sequence);
        }
        var groups = await query.OrderByDescending(row => row.StartsOn).ThenByDescending(row => row.SequenceNumber)
            .Skip(PageOffset(page)).Take(GroupPageSize + 1).ToListAsync(ct);
        if (groups.Count == 0) return new([], false);
        var ids = groups.Take(GroupPageSize).Select(item => (Guid?)item.Id).ToArray();
        var counts = await Rows().Where(row => row.Appointment.Cancelled == null && ids.Contains(row.VisitGroupId))
            .GroupBy(row => row.VisitGroupId)
            .Select(group => new
            {
                Id = group.Key!.Value, Visits = group.Count(), Confirmed = group.Count(row => row.ConfirmedAt.HasValue),
                Completed = group.Count(row => row.Completed)
            }).ToDictionaryAsync(row => row.Id, ct);
        return new(groups.Take(GroupPageSize).Select(group => counts.TryGetValue(group.Id, out var count)
            ? group with { Visits = count.Visits, Confirmed = count.Confirmed, Completed = count.Completed } : group).ToList(),
            groups.Count > GroupPageSize);
    }

    public async Task<ExtinguisherVisitGroupDetail> GetGroupAsync(Guid id, CancellationToken ct)
    {
        Require();
        var group = await GroupRows().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var visits = await Rows().Where(row => row.VisitGroupId == id)
            .OrderBy(row => row.Appointment.Day).ThenBy(row => row.Appointment.StartMinute).ThenBy(row => row.Appointment.Id).ToListAsync(ct);
        var active = visits.Where(row => row.Appointment.Cancelled is null).ToArray();
        return new(group with { Visits = active.Length, Confirmed = active.Count(row => row.ConfirmedAt.HasValue),
            Completed = active.Count(row => row.Completed) }, visits);
    }

    public async Task<ExtinguisherVisitChoices> GroupChoicesAsync(Guid id, int page, CancellationToken ct)
    {
        Require(manager: true);
        var group = await GroupRecords.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (group.ArchivedAt.HasValue) return new([], false);
        var choices = await EligibleVisits(group).OrderBy(row => row.Appointment.Day).ThenBy(row => row.Appointment.StartMinute)
            .ThenBy(row => row.Appointment.Id).Skip(PageOffset(page)).Take(GroupPageSize + 1).ToListAsync(ct);
        return new(choices.Take(GroupPageSize).ToList(), choices.Count > GroupPageSize);
    }

    public async Task<Guid> SaveGroupAsync(Guid? id, ExtinguisherVisitGroupInput input, CancellationToken ct)
    {
        Require(manager: true);
        var title = CompanyService.Text(input.Title, "Título", 150);
        var key = id ?? input.Operation;
        if (key == Guid.Empty || input.TechnicianId == Guid.Empty || input.StartsOn.Year < 1000 || input.EndsOn < input.StartsOn
            || input.EndsOn.DayNumber - input.StartsOn.DayNumber >= 366)
            throw new InvalidData("Informe um técnico e um período de até 366 dias.");
        await LockAsync(ct);
        var group = await GroupRecords.SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id.HasValue)
        {
            if (group is null) throw new MissingRecord();
            RequireEditableGroup(group, input.Version);
            var incompatible = await Rows().Where(row => row.VisitGroupId == key).AnyAsync(row =>
                row.Appointment.TechnicianId != input.TechnicianId || row.Appointment.Day < input.StartsOn || row.Appointment.Day > input.EndsOn, ct);
            if (incompatible) throw new InvalidData("O período e o técnico precisam incluir todas as visitas vinculadas ao grupo.");
        }
        else if (group is not null)
        {
            if (group.Title == title && group.StartsOn == input.StartsOn && group.EndsOn == input.EndsOn
                && group.TechnicianId == input.TechnicianId && group.ArchivedAt is null) return key;
            throw new ConcurrentEdit("O identificador deste grupo já foi utilizado.");
        }
        await work.ValidateAssignmentAsync(input.TechnicianId, ct);
        if (group is not null)
        {
            group.Version++;
        }
        else
        {
            var last = await GroupRecords.MaxAsync(row => (ushort?)row.SequenceNumber, ct) ?? 0;
            if (last == ushort.MaxValue) throw new InvalidData("A sequência de grupos desta filial está esgotada.");
            group = new() { Id = key, CompanyId = Company, BranchId = Branch, SequenceNumber = (ushort)(last + 1) };
            db.ExtinguisherVisitGroups.Add(group);
        }
        group.Title = title;
        group.StartsOn = input.StartsOn;
        group.EndsOn = input.EndsOn;
        group.TechnicianId = input.TechnicianId;
        audit.Log(key, id.HasValue ? "oficina.agenda_grupo_editar" : "oficina.agenda_grupo_criar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task AddGroupVisitsAsync(Guid id, int version, IReadOnlyList<Guid>? selected, CancellationToken ct)
    {
        var group = await EditGroupAsync(id, version, ct);
        if (selected is null || selected.Count == 0 || selected.Count > GroupPageSize || selected.Distinct().Count() != selected.Count)
            throw new InvalidData("Selecione as visitas que deseja adicionar.");
        var candidates = await EligibleVisits(group).Where(row => selected.Contains(row.Appointment.Id))
            .OrderBy(row => row.Appointment.Id).ToListAsync(ct);
        if (candidates.Count != selected.Count)
            throw new InvalidData("Há visitas indisponíveis. Confira o técnico, o período e os vínculos da agenda.");
        var total = await VisitStates.CountAsync(row => row.GroupId == id, ct);
        if (total + selected.Count > MaxGroupVisits) throw new InvalidData("Cada grupo comporta até 100 visitas.");
        foreach (var entry in candidates)
        {
            await CheckOpenAsync(entry.Appointment, ct);
            var state = await VisitStateAsync(entry.Appointment.Id, ct);
            state.GroupId = group.Id;
            audit.Log(entry.Appointment.Id, "oficina.agenda_visita_agrupar", detail: group.Id.ToString("D"));
        }
        group.Version++;
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveGroupVisitAsync(Guid id, Guid visit, int version, CancellationToken ct)
    {
        var group = await EditGroupAsync(id, version, ct);
        var state = await VisitStates.SingleOrDefaultAsync(row => row.AppointmentId == visit && row.GroupId == id, ct) ?? throw new MissingRecord();
        var appointment = await DbScope.ExtinguisherAppointmentForUpdateAsync(db, Company, Branch, visit, ct) ?? throw new MissingRecord();
        await CheckOpenAsync(appointment, ct);
        state.GroupId = null;
        group.Version++;
        audit.Log(visit, "oficina.agenda_visita_desagrupar", detail: group.Id.ToString("D"));
        await db.SaveChangesAsync(ct);
    }

    public async Task ArchiveGroupAsync(Guid id, int version, bool archived, CancellationToken ct)
    {
        Require(manager: true);
        await LockAsync(ct);
        var group = await GroupRecords.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (group.Version != version) throw new ConcurrentEdit();
        if (group.ArchivedAt.HasValue == archived) return;
        group.ArchivedAt = archived ? DateTimeOffset.UtcNow : null;
        group.Version++;
        audit.Log(id, archived ? "oficina.agenda_grupo_arquivar" : "oficina.agenda_grupo_restaurar");
        await db.SaveChangesAsync(ct);
    }

    public async Task ConfirmVisitAsync(Guid id, int appointmentVersion, int confirmationVersion, bool confirmed, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var visit = await DbScope.ExtinguisherAppointmentForUpdateAsync(db, Company, Branch, id, ct) ?? throw new MissingRecord();
        if (!access.Unit.Administrator && visit.TechnicianId != access.User.Id) throw new MissingRecord();
        var state = await VisitStates.SingleOrDefaultAsync(row => row.AppointmentId == id, ct);
        if (visit.Version != appointmentVersion || (state?.ConfirmationVersion ?? 0) != confirmationVersion)
            throw new ConcurrentEdit("O compromisso ou sua confirmação foi alterado. Atualize a agenda.");
        await CheckOpenAsync(visit, ct);
        if ((state?.ConfirmedAt.HasValue ?? false) == confirmed) return;
        state ??= NewVisitState(id);
        state.ConfirmedAt = confirmed ? DateTimeOffset.UtcNow : null;
        state.ConfirmationVersion++;
        audit.Log(id, confirmed ? "oficina.agenda_visita_confirmar" : "oficina.agenda_visita_reabrir");
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<ExtinguisherAppointmentRow> EligibleVisits(ExtinguisherVisitGroup group) => Rows().Where(row =>
        row.VisitGroupId == null && row.Appointment.TechnicianId == group.TechnicianId && row.Appointment.Day >= group.StartsOn
        && row.Appointment.Day <= group.EndsOn && row.Appointment.Cancelled == null && !row.Completed);

    private async Task<ExtinguisherVisitGroup> EditGroupAsync(Guid id, int version, CancellationToken ct)
    {
        Require(manager: true);
        await LockAsync(ct);
        var group = await GroupRecords.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        RequireEditableGroup(group, version);
        return group;
    }

    private static void RequireEditableGroup(ExtinguisherVisitGroup group, int version)
    {
        if (group.Version != version) throw new ConcurrentEdit();
        if (group.ArchivedAt.HasValue) throw new InvalidData("Restaure o grupo antes de alterá-lo.");
    }

    private async Task<ExtinguisherVisitState> VisitStateAsync(Guid id, CancellationToken ct) =>
        await VisitStates.SingleOrDefaultAsync(row => row.AppointmentId == id, ct) ?? NewVisitState(id);

    private ExtinguisherVisitState NewVisitState(Guid id) => db.ExtinguisherVisitStates.Add(new()
        { CompanyId = Company, BranchId = Branch, AppointmentId = id }).Entity;

    private async Task CheckVisitChangeAsync(ExtinguisherAppointment row, DateOnly day, int? minute, int? duration, Guid? technician, CancellationToken ct)
    {
        if (row.Day == day && row.StartMinute == minute && row.Duration == duration && row.TechnicianId == technician) return;
        var state = await VisitStates.SingleOrDefaultAsync(item => item.AppointmentId == row.Id, ct);
        if (state?.GroupId is Guid groupId && !await GroupRecords.AnyAsync(group => group.Id == groupId && group.TechnicianId == technician
                && group.StartsOn <= day && group.EndsOn >= day, ct))
            throw new InvalidData("Remova a visita do grupo antes de mudar o técnico ou marcar uma data fora do período.");
        if (state?.ConfirmedAt is null) return;
        state.ConfirmedAt = null;
        state.ConfirmationVersion++;
        audit.Log(row.Id, "oficina.agenda_visita_reagendar");
    }

    private static int PageOffset(int page) => (Math.Clamp(page, 1, 10000) - 1) * GroupPageSize;
}
