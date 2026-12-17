using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record MaintenanceInput(string Name, Guid SiteId, Guid SystemId, Guid ChecklistId, Guid TechnicianId, int Months,
    DateOnly NextDate, TimeOnly StartTime, int Duration, int Version = 0, Guid? ContractId = null, Guid? AssetId = null);
public sealed record VisitInput(Guid SiteId, Guid? SystemId, Guid? ChecklistId, Guid? TechnicianId, string Kind,
    DateOnly Date, TimeOnly StartTime, int Duration, string? Note, int Version = 0, Guid? AssetId = null);
public sealed record MaintenanceRow
{
    public required SecurityMaintenancePlan Plan { get; init; }
    public required string Site { get; init; }
    public required string System { get; init; }
    public required string Checklist { get; init; }
    public string? Technician { get; init; }
    public string? Asset { get; init; }
    public string? AssetSerial { get; init; }
    public SecurityPlanContract? Contract { get; init; }
}
public sealed record VisitRow
{
    public required SecurityVisit Visit { get; init; }
    public required string Site { get; init; }
    public string? System { get; init; }
    public string? Technician { get; init; }
    public string? Asset { get; init; }
    public string? AssetSerial { get; init; }
    public string? Checklist { get; init; }
    public Guid? ChecklistId { get; init; }
    public int? Revision { get; init; }
    public DateTimeOffset? Closed { get; init; }
    public bool InAttendance { get; init; }
    public string Status => Visit.Cancelled.HasValue ? "Cancelada" : Closed.HasValue ? "Concluída" : InAttendance ? "Em atendimento" : "Agendada";
}

public sealed class SecurityScheduling(TonniDb db, Access access, AccessService audit, WorkService work, SecurityOperations security,
    SecurityChecklists checklists, SecurityContracts contracts)
{
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    public static IReadOnlyList<string> VisitKinds { get; } = ["Instalação", "Preventiva", "Corretiva"];
    public static IReadOnlyList<string> VisitStates { get; } = ["Agendada", "Em atendimento", "Concluída", "Cancelada"];
    public static string Periodicity(int months) => months switch { 1 => "Mensal", 3 => "Trimestral", 12 => "Anual", _ => "Indefinida" };
    public static DateOnly LocalDate(DateTimeOffset date) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(date, SaoPaulo).DateTime);
    public static TimeOnly LocalTime(DateTimeOffset date) => TimeOnly.FromDateTime(LocalDateTime(date));
    public static DateTime LocalDateTime(DateTimeOffset date) => TimeZoneInfo.ConvertTime(date, SaoPaulo).DateTime;

    internal static DateTimeOffset FromLocalDateTime(DateTime value, string field)
    {
        if (value.Kind != DateTimeKind.Unspecified || value.Year is < 2000 or > 2100 || SaoPaulo.IsInvalidTime(value) || SaoPaulo.IsAmbiguousTime(value))
            throw new InvalidData($"Informe uma data e hora válidas para {field} no horário da agenda.");
        return TimeZoneInfo.ConvertTimeToUtc(value, SaoPaulo);
    }

    private IQueryable<SecurityMaintenancePlan> Plans => db.SecurityPlans.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<SecurityVisit> Visits => VisibleVisits(db, access);

    internal static IQueryable<SecurityVisit> VisibleVisits(TonniDb db, Access access) => db.SecurityVisits
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
        && (access.Unit.Administrator || row.TechnicianId == access.User.Id));

    private IQueryable<MaintenanceRow> PlanRows() => from plan in Plans.AsNoTracking()
        join site in db.SecuritySites.AsNoTracking() on plan.SiteId equals site.Id
        join installation in db.SecuritySystems.AsNoTracking() on plan.SystemId equals installation.Id
        join asset in db.SecurityAssets.AsNoTracking() on plan.AssetId equals asset.Id into equipment
        from asset in equipment.DefaultIfEmpty()
        join template in db.SecurityChecklists.AsNoTracking() on plan.ChecklistId equals template.Id
        join technician in db.Accounts.AsNoTracking() on plan.TechnicianId equals technician.Id into people
        from technician in people.DefaultIfEmpty()
        select new MaintenanceRow { Plan = plan, Site = site.Name, System = installation.Name, Checklist = template.Name,
            Technician = technician == null ? null : technician.Name, Asset = asset == null ? null : asset.Name,
            AssetSerial = asset == null ? null : asset.Serial };

    private IQueryable<VisitRow> VisitRows() => from visit in Visits.AsNoTracking()
        join site in db.SecuritySites.AsNoTracking() on visit.SiteId equals site.Id
        join installation in db.SecuritySystems.AsNoTracking() on visit.SystemId equals installation.Id into installations
        from installation in installations.DefaultIfEmpty()
        join asset in db.SecurityAssets.AsNoTracking() on visit.AssetId equals asset.Id into equipment
        from asset in equipment.DefaultIfEmpty()
        join person in db.Accounts.AsNoTracking() on visit.TechnicianId equals person.Id into people
        from person in people.DefaultIfEmpty()
        join revision in db.SecurityChecklistRevisions.AsNoTracking() on visit.ChecklistRevisionId equals revision.Id into revisions
        from revision in revisions.DefaultIfEmpty()
        join order in db.Orders.AsNoTracking() on visit.OrderId equals order.Id into orders
        from order in orders.DefaultIfEmpty()
        select new VisitRow { Visit = visit, Site = site.Name, System = installation == null ? null : installation.Name,
            Technician = person == null ? null : person.Name, Checklist = revision == null ? null : revision.Name,
            Asset = asset == null ? null : asset.Name, AssetSerial = asset == null ? null : asset.Serial,
            ChecklistId = revision == null ? null : revision.ChecklistId, Revision = revision == null ? null : revision.Revision,
            Closed = order == null ? null : order.Closed,
            InAttendance = visit.OrderId != null && (!visit.DirectOrder || order != null && (order.Step > 0 || order.SecurityExecutionStartedAt != null)) };

    public async Task<IReadOnlyList<MaintenanceRow>> PlansAsync(string? search, bool archived, int offset, int count, CancellationToken ct)
    {
        security.Require(admin: true);
        var query = PlanRows().Where(row => row.Plan.Active != archived);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(row => row.Plan.Name.Contains(term) || row.Site.Contains(term) || row.System.Contains(term));
        }
        return await query.OrderBy(row => row.Plan.NextDate).ThenBy(row => row.Plan.Name).ThenBy(row => row.Plan.Id)
            .Skip(offset).Take(count).ToListAsync(ct);
    }

    public async Task<MaintenanceRow> PlanAsync(Guid id, CancellationToken ct)
    {
        security.Require(admin: true);
        var row = await PlanRows().SingleOrDefaultAsync(item => item.Plan.Id == id, ct) ?? throw new MissingRecord();
        return row with { Contract = await PlanContractAsync(id, ct) };
    }

    public async Task<IReadOnlyList<VisitRow>> VisitsAsync(DateOnly from, DateOnly to, Guid? site, Guid? technician, Guid? plan, string? state,
        int offset, int count, CancellationToken ct, bool withoutTechnician = false) =>
        await FilteredVisits(from, to, site, technician, plan, state, withoutTechnician).Skip(offset).Take(count).ToListAsync(ct);

    public async Task<IReadOnlyList<VisitRow>> CalendarVisitsAsync(DateOnly from, DateOnly to, Guid? site, Guid? technician, Guid? plan, string? state,
        CancellationToken ct, bool withoutTechnician = false)
    {
        if (to.DayNumber - from.DayNumber >= 31) throw new InvalidData("Selecione até 31 dias no calendário.");
        return await FilteredVisits(from, to, site, technician, plan, state, withoutTechnician).ToListAsync(ct);
    }

    private IQueryable<VisitRow> FilteredVisits(DateOnly from, DateOnly to, Guid? site, Guid? technician, Guid? plan, string? state, bool withoutTechnician)
    {
        security.Require(admin: withoutTechnician);
        if (from.Year < 2000 || to.Year > 2100 || from > to || to.DayNumber - from.DayNumber > 92)
            throw new InvalidData("Selecione um período de até 93 dias.");
        if (withoutTechnician && technician.HasValue) throw new InvalidData("Escolha apenas um filtro de responsável.");
        var start = DayStart(from);
        var end = DayStart(to.AddDays(1));
        var query = VisitRows().Where(row => row.Visit.Starts < end && row.Visit.Ends > start);
        if (site.HasValue) query = query.Where(row => row.Visit.SiteId == site);
        if (withoutTechnician) query = query.Where(row => row.Visit.TechnicianId == null);
        else if (technician.HasValue) query = query.Where(row => row.Visit.TechnicianId == technician);
        if (plan.HasValue) query = query.Where(row => row.Visit.PlanId == plan);
        query = state switch
        {
            null or "" => query,
            "Cancelada" => query.Where(row => row.Visit.Cancelled != null),
            "Agendada" => query.Where(row => row.Visit.Cancelled == null && row.Closed == null && !row.InAttendance),
            "Em atendimento" => query.Where(row => row.Visit.Cancelled == null && row.Closed == null && row.InAttendance),
            "Concluída" => query.Where(row => row.Visit.Cancelled == null && row.Closed != null),
            _ => throw new InvalidData("Selecione uma situação válida.")
        };
        return query.OrderBy(row => row.Visit.Starts).ThenBy(row => row.Visit.Id);
    }

    public async Task<VisitRow> VisitAsync(Guid id, CancellationToken ct)
    {
        security.Require();
        return await VisitRows().SingleOrDefaultAsync(row => row.Visit.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<Guid> SavePlanAsync(Guid? id, MaintenanceInput input, CancellationToken ct)
    {
        security.Require(admin: true);
        await LockAsync(ct);
        var row = id.HasValue ? await FindPlanAsync(id.Value, ct) : new SecurityMaintenancePlan { CompanyId = access.CompanyId, BranchId = access.BranchId };
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (!row.Active) throw new InvalidData("Restaure o plano para editá-lo.");
        if (input.Months is not (1 or 3 or 12)) throw new InvalidData("Selecione a periodicidade do plano.");
        ValidateSchedule(input.NextDate, input.Duration);
        var linked = id.HasValue ? await PlanContractAsync(id.Value, ct) : null;
        if (id.HasValue && input.ContractId is Guid supplied && supplied != linked?.Id)
            throw new InvalidData("O contrato de origem do plano permanece vinculado.");
        if (!id.HasValue && input.ContractId is Guid origin) linked = await ContractOptionsAsync(origin, ct);
        if (linked is not null) ValidateContract(linked, input.SiteId, input.SystemId, input.Months, input.NextDate);
        var installation = await SiteSystemAsync(input.SiteId, input.SystemId, ct) ?? throw new InvalidData("Selecione o sistema do plano.");
        await checklists.SnapshotAsync(input.ChecklistId, installation.Kind, ct);
        await work.ValidateAssignmentAsync(input.TechnicianId, ct);
        row.Name = CompanyService.Text(input.Name, "Nome do plano", 150);
        row.AssetId = (await SecurityAssets.ResolveAsync(db, access, input.SiteId, input.SystemId, input.AssetId, input.AssetId != row.AssetId, ct))?.Id;
        row.SiteId = input.SiteId;
        row.SystemId = input.SystemId;
        row.ChecklistId = input.ChecklistId;
        row.TechnicianId = input.TechnicianId;
        row.Months = input.Months;
        if (row.NextDate != input.NextDate) row.AnchorDay = input.NextDate.Day;
        row.NextDate = input.NextDate;
        row.StartTime = input.StartTime;
        row.Duration = input.Duration;
        if (id.HasValue) row.Version++;
        else
        {
            db.SecurityPlans.Add(row);
            if (linked is not null) db.SecurityContractPlans.Add(new() { CompanyId = row.CompanyId, BranchId = row.BranchId,
                ContractId = linked.Id, PlanId = row.Id, SiteId = row.SiteId });
        }
        audit.Log(row.Id, id.HasValue ? "seguranca.plano_editar" : "seguranca.plano_criar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task SetPlanActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        security.Require(admin: true);
        await LockAsync(ct);
        var row = await FindPlanAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (active)
        {
            if (await PlanContractAsync(row.Id, ct) is { } contract)
                ValidateContract(contract, row.SiteId, row.SystemId, row.Months, row.NextDate);
            var installation = await SiteSystemAsync(row.SiteId, row.SystemId, ct) ?? throw new MissingRecord();
            await checklists.SnapshotAsync(row.ChecklistId, installation.Kind, ct);
            await work.ValidateAssignmentAsync(row.TechnicianId, ct);
        }
        row.Active = active;
        row.Version++;
        audit.Log(id, active ? "seguranca.plano_restaurar" : "seguranca.plano_arquivar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> GenerateAsync(Guid id, int version, CancellationToken ct)
    {
        security.Require(admin: true);
        await LockAsync(ct);
        var plan = await FindPlanAsync(id, ct);
        if (plan.Version != version) throw new ConcurrentEdit();
        if (!plan.Active) throw new InvalidData("Restaure o plano antes de programar uma visita.");
        if (await PlanContractAsync(plan.Id, ct) is { } contract)
            ValidateContract(contract, plan.SiteId, plan.SystemId, plan.Months, plan.NextDate);
        var visit = new SecurityVisit { CompanyId = access.CompanyId, BranchId = access.BranchId, PlanId = plan.Id, PlanDate = plan.NextDate };
        await SetVisitAsync(visit, new VisitInput(plan.SiteId, plan.SystemId, plan.ChecklistId, plan.TechnicianId, "Preventiva",
            plan.NextDate, plan.StartTime, plan.Duration, plan.Name, AssetId: plan.AssetId), ct);
        db.SecurityVisits.Add(visit);
        var month = new DateOnly(plan.NextDate.Year, plan.NextDate.Month, 1).AddMonths(plan.Months);
        if (month.Year > 2100) throw new InvalidData("A próxima data ultrapassa o período permitido para o plano.");
        plan.NextDate = month.AddDays(Math.Min(plan.AnchorDay, DateTime.DaysInMonth(month.Year, month.Month)) - 1);
        plan.Version++;
        audit.Log(visit.Id, "seguranca.visita_gerar");
        await db.SaveChangesAsync(ct);
        return visit.Id;
    }

    public async Task<Guid> SaveVisitAsync(Guid? id, VisitInput input, CancellationToken ct)
    {
        security.Require(admin: true);
        await LockAsync(ct);
        var visit = id.HasValue ? await FindVisitAsync(id.Value, ct) : new SecurityVisit { CompanyId = access.CompanyId, BranchId = access.BranchId };
        if (id.HasValue) CheckEditable(visit, input.Version);
        if (visit.PlanId.HasValue && input.TechnicianId is null)
            throw new InvalidData("Selecione um técnico para a visita do plano.");
        if (visit.PlanId.HasValue && input.AssetId == null) input = input with { AssetId = visit.AssetId };
        if (visit.PlanId.HasValue && (visit.SiteId != input.SiteId || visit.SystemId != input.SystemId || visit.AssetId != input.AssetId || visit.Kind != input.Kind
            || input.ChecklistId != await RevisionTemplateAsync(visit.ChecklistRevisionId, ct)))
            throw new InvalidData("Os vínculos de uma visita do plano permanecem associados à programação original.");
        if (visit.PlanId is Guid planId && await PlanContractAsync(planId, ct) is { } contract && !contract.Covers(input.Date))
            throw new InvalidData("Reagende a visita dentro da vigência de um contrato ativo.");
        await SetVisitAsync(visit, input, ct);
        if (id.HasValue) visit.Version++;
        else db.SecurityVisits.Add(visit);
        audit.Log(visit.Id, id.HasValue ? "seguranca.visita_editar" : "seguranca.visita_criar");
        await db.SaveChangesAsync(ct);
        return visit.Id;
    }

    public async Task CancelAsync(Guid id, int version, CancellationToken ct)
    {
        security.Require(admin: true);
        await LockAsync(ct);
        var visit = await FindVisitAsync(id, ct);
        CheckEditable(visit, version);
        visit.Cancelled = DateTimeOffset.UtcNow;
        visit.Version++;
        audit.Log(id, "seguranca.visita_cancelar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> OpenOrderAsync(Guid id, int version, CancellationToken ct)
    {
        security.Require(admin: true);
        await LockAsync(ct);
        var visit = await FindVisitAsync(id, ct);
        if (visit.OrderId is Guid existing) return existing;
        CheckEditable(visit, version);
        if (visit.TechnicianId is not Guid technician)
            throw new InvalidData("Atribua um técnico antes de criar a ordem da visita.");
        var installation = await SiteSystemAsync(visit.SiteId, visit.SystemId, ct);
        var site = (await security.SiteAsync(visit.SiteId, ct)).Site;
        var when = LocalDate(visit.Starts);
        var title = visit.Kind + " · " + site.Name;
        var asset = await SecurityAssets.ResolveAsync(db, access, visit.SiteId, visit.SystemId, visit.AssetId, false, ct);
        var order = await security.OpenAttendanceAsync(site, installation, title, "Visita " + visit.Kind.ToLowerInvariant(),
            string.IsNullOrWhiteSpace(visit.Note) ? title : visit.Note, "Normal", technician, when, ct, asset);
        visit.OrderId = order;
        visit.Version++;
        audit.Log(id, "seguranca.visita_abrir_ordem");
        await db.SaveChangesAsync(ct);
        return order;
    }

    private async Task SetVisitAsync(SecurityVisit visit, VisitInput input, CancellationToken ct)
    {
        if (!VisitKinds.Contains(input.Kind)) throw new InvalidData("Selecione o tipo de visita.");
        ValidateSchedule(input.Date, input.Duration);
        var installation = await SiteSystemAsync(input.SiteId, input.SystemId, ct);
        var asset = await SecurityAssets.ResolveAsync(db, access, input.SiteId, input.SystemId, input.AssetId, input.AssetId != visit.AssetId, ct);
        var start = At(input.Date, input.StartTime);
        var end = start.AddMinutes(input.Duration);
        if (input.TechnicianId is Guid technician)
        {
            await work.ValidateAssignmentAsync(technician, ct);
            if (await DbScope.SecurityVisitOverlapsAsync(db, visit.CompanyId, visit.BranchId, technician, visit.Id, start, end, ct))
                throw new ConcurrentEdit("O responsável já está agendado neste horário.");
        }
        if (!input.ChecklistId.HasValue) visit.ChecklistRevisionId = null;
        else
        {
            if (installation is null) throw new InvalidData("Selecione o sistema relacionado ao checklist.");
            var prior = await RevisionTemplateAsync(visit.ChecklistRevisionId, ct);
            if (visit.SystemId != input.SystemId || prior != input.ChecklistId)
                visit.ChecklistRevisionId = (await checklists.SnapshotAsync(input.ChecklistId.Value, installation.Kind, ct)).Id;
        }
        visit.SiteId = input.SiteId;
        visit.SystemId = input.SystemId;
        visit.AssetId = asset?.Id;
        visit.TechnicianId = input.TechnicianId;
        visit.Kind = input.Kind;
        visit.Starts = start;
        visit.Ends = end;
        visit.Note = CompanyService.Text(input.Note, "Observações", 2000, false);
    }

    private async Task<InstalledSecuritySystem?> SiteSystemAsync(Guid site, Guid? system, CancellationToken ct)
    {
        if (!await DbScope.ActiveSecurityRecordAsync(db, access.CompanyId, access.BranchId, site, false, ct))
            throw new InvalidData("Selecione uma unidade monitorada ativa nesta filial.");
        if (!system.HasValue) return null;
        if (!await DbScope.ActiveSecurityRecordAsync(db, access.CompanyId, access.BranchId, system.Value, true, ct))
            throw new InvalidData("Selecione um sistema instalado ativo nesta filial.");
        var row = (await security.SystemAsync(system.Value, ct)).System;
        if (row.SiteId != site) throw new InvalidData("Selecione um sistema da unidade informada.");
        return row;
    }

    private async Task<Guid?> RevisionTemplateAsync(Guid? revision, CancellationToken ct) => revision.HasValue
        ? await db.SecurityChecklistRevisions.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.Id == revision)
            .Select(row => (Guid?)row.ChecklistId).SingleOrDefaultAsync(ct) : null;

    public Task<SecurityPlanContract> ContractOptionsAsync(Guid id, CancellationToken ct) => contracts.ForPlanAsync(id, ct);

    private async Task<SecurityPlanContract?> PlanContractAsync(Guid plan, CancellationToken ct)
    {
        var contract = await db.SecurityContractPlans.AsNoTracking().Where(item => item.CompanyId == access.CompanyId
            && item.BranchId == access.BranchId && item.PlanId == plan).Select(item => (Guid?)item.ContractId).SingleOrDefaultAsync(ct);
        return contract is Guid id ? await ContractOptionsAsync(id, ct) : null;
    }

    private static void ValidateContract(SecurityPlanContract contract, Guid site, Guid system, int months, DateOnly date)
    {
        if (site != contract.SiteId || months != contract.Months || contract.Systems.Length != 0 && !contract.Systems.Contains(system))
            throw new InvalidData("Use a unidade, a periodicidade e os equipamentos cobertos pelo contrato.");
        if (!contract.Covers(date)) throw new InvalidData("Informe uma data dentro da vigência de um contrato ativo.");
    }

    private async Task<SecurityMaintenancePlan> FindPlanAsync(Guid id, CancellationToken ct) => await Plans.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private async Task<SecurityVisit> FindVisitAsync(Guid id, CancellationToken ct) => await Visits.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private static void CheckEditable(SecurityVisit visit, int version)
    {
        if (visit.Version != version) throw new ConcurrentEdit();
        if (visit.OrderId.HasValue || visit.Cancelled.HasValue) throw new InvalidData("Altere a visita enquanto estiver agendada e antes da abertura da ordem.");
    }

    private static void ValidateSchedule(DateOnly date, int duration)
    {
        if (date.Year is < 2000 or > 2100) throw new InvalidData("Informe uma data válida para a visita.");
        if (duration is < 15 or > 480) throw new InvalidData("A duração deve ficar entre 15 e 480 minutos.");
    }

    internal static DateTimeOffset DayStart(DateOnly date) =>
        At(date, SaoPaulo.IsInvalidTime(date.ToDateTime(TimeOnly.MinValue)) ? new TimeOnly(1, 0) : TimeOnly.MinValue);

    private static DateTimeOffset At(DateOnly date, TimeOnly time)
    {
        var local = date.ToDateTime(time);
        if (SaoPaulo.IsInvalidTime(local)) throw new InvalidData("O horário informado não existe no fuso da agenda.");
        return TimeZoneInfo.ConvertTimeToUtc(local, SaoPaulo);
    }
}
