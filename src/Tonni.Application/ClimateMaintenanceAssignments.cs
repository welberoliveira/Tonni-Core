using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateMaintenanceApplyInput(Guid Operation, int Revision, Guid Equipment, Guid Technician, Guid? Contract,
    DateOnly FirstDay, bool ReplaceCurrent = false, bool OnlyWithoutRoutines = false);
public sealed record ClimateMaintenanceAssignment(Guid Id, Guid PlanId, int Revision, Guid EquipmentId, DateOnly FirstDay, bool Active,
    IReadOnlyList<ClimateMaintenanceRoutine> Routines);
public sealed record ClimateMaintenanceRoutine(Guid Id, string Name, bool Active, DateOnly NextDay, bool AwaitingMeter);
public sealed record ClimateMeterInput(Guid Operation, decimal Hours);
public sealed record ClimateMeterEntry(Guid Id, decimal Hours, DateTimeOffset Created, string Author);

public sealed partial class ClimateMaintenancePlans
{
    private const decimal MaximumReading = 1_000_000_000m;

    private IQueryable<ClimateMaintenanceApplication> Applications => Local(db.ClimateMaintenanceApplications);
    private IQueryable<ClimateMeterReading> Readings => Local(db.ClimateMeterReadings);

    public async Task<IReadOnlyList<ClimatePlanAsset>> EligibleAssetsAsync(Guid plan, CancellationToken ct)
    {
        Require(true);
        var definition = await GetAsync(plan, null, ct);
        var assets = await schedules.AssetsAsync(null, ct);
        var accepted = definition.Types.Select(type => type.Id).ToHashSet();
        return assets.Where(asset => accepted.Count == 0 || asset.TypeId is Guid type && accepted.Contains(type))
            .OrderBy(asset => asset.Client).ThenBy(asset => asset.Place).ThenBy(asset => asset.Code).ToArray();
    }

    public async Task<IReadOnlyList<ClimateMaintenanceAssignment>> AssignmentsAsync(Guid plan, Guid? equipment, CancellationToken ct)
    {
        Require(true);
        await GetAsync(plan, null, ct);
        var roots = Applications.AsNoTracking().Where(row => row.PlanId == plan);
        if (equipment.HasValue) roots = roots.Where(row => row.EquipmentId == equipment);
        var rows = await (from application in roots
            join revision in Revisions.AsNoTracking() on application.RevisionId equals revision.Id
            orderby application.Active descending, application.Created descending, application.Id
            select new { Record = application, revision.Revision }).Take(50).ToArrayAsync(ct);
        var keys = rows.Select(row => row.Record.Id).ToArray();
        if (keys.Length == 0) return [];
        var routines = await Local(db.ClimateRoutines).AsNoTracking().Where(row => row.PlanApplicationId != null && keys.Contains(row.PlanApplicationId.Value))
            .OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new { Key = row.PlanApplicationId!.Value, Value = new ClimateMaintenanceRoutine(row.Id, row.Name, row.Active,
                row.NextDay, row.UsageIntervalHours.HasValue && !row.MeterDue) }).ToArrayAsync(ct);
        var grouped = routines.ToLookup(row => row.Key, row => row.Value);
        return rows.Select(row => new ClimateMaintenanceAssignment(row.Record.Id, plan, row.Revision, row.Record.EquipmentId,
            row.Record.FirstDay, row.Record.Active, grouped[row.Record.Id].ToArray())).ToArray();
    }

    public async Task<Guid> ApplyAsync(Guid plan, ClimateMaintenanceApplyInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        if (input.Operation == Guid.Empty) throw new InvalidData("Reabra o formulário de aplicação do plano.");
        var old = await Applications.SingleOrDefaultAsync(row => row.Id == input.Operation, ct);
        if (old is not null)
        {
            var original = await Revisions.Where(row => row.Id == old.RevisionId).Select(row => row.Revision).SingleAsync(ct);
            if (old.PlanId == plan && original == input.Revision && old.EquipmentId == input.Equipment && old.TechnicianId == input.Technician
                && old.ContractId == input.Contract && old.FirstDay == input.FirstDay) return old.Id;
            throw new ConcurrentEdit("Este identificador de aplicação já foi utilizado.");
        }
        var definition = await GetAsync(plan, null, ct);
        if (!definition.Active || definition.Revision != input.Revision)
            throw new ConcurrentEdit("O plano foi desativado ou revisado. Abra a versão atual.");
        var asset = await AssetAsync(input.Equipment, ct);
        if (input.OnlyWithoutRoutines)
        {
            if (await Local(db.ClimateRoutines).AnyAsync(row => row.EquipmentId == asset.Id && row.Active, ct))
                throw new ConcurrentEdit("O equipamento já tem rotinas ativas. Consulte as rotinas antes de aplicar outro plano.");
            if ((await SuggestedAsync(asset.Id, ct))?.Id != plan)
                throw new ConcurrentEdit("A sugestão mudou. Volte ao documento e confira o plano atual.");
        }
        if (definition.Types.Length > 0 && !definition.Types.Any(type => type.Id == asset.TypeId))
            throw new InvalidData("O plano escolhido precisa se aplicar ao tipo do equipamento.");
        if (input.FirstDay.Year is < 2000 or > 2100) throw new InvalidData("Informe uma primeira execução entre 2000 e 2100.");
        var groups = MakeGroups(definition);
        var contract = await schedules.ValidateMaintenanceAssignmentAsync(input.Equipment, input.Contract, input.Technician, input.FirstDay, ct);
        var baseline = groups.Any(group => group.Hours.HasValue)
            ? await CurrentMeterAsync(db, Company, Branch, asset.Id, ct) ?? throw new InvalidData("Registre a leitura inicial do horímetro deste equipamento.")
            : 0m;
        var revisionId = await Revisions.Where(row => row.PlanId == plan && row.Revision == definition.Revision).Select(row => row.Id).SingleAsync(ct);
        var current = await Applications.SingleOrDefaultAsync(row => row.Active && row.PlanId == plan && row.EquipmentId == asset.Id, ct);
        if (current is not null)
        {
            if (!input.ReplaceCurrent) throw new InvalidData("Confirme a substituição da aplicação ativa para atualizar as rotinas.");
            var previousRoutines = await Local(db.ClimateRoutines).Where(row => row.PlanApplicationId == current.Id && row.Active).ToArrayAsync(ct);
            foreach (var routine in previousRoutines)
            {
                routine.Active = false;
                routine.AutomationJobId = null;
                routine.Version++;
            }
            current.Active = false;
            audit.Log(current.Id, "clima.plano_aplicacao_substituir");
        }
        var application = new ClimateMaintenanceApplication
        {
            Id = input.Operation, PlanId = plan, RevisionId = revisionId, CompanyId = Company, BranchId = Branch, EquipmentId = asset.Id,
            TechnicianId = input.Technician, FirstDay = input.FirstDay, ContractId = input.Contract, Created = DateTimeOffset.UtcNow
        };
        db.ClimateMaintenanceApplications.Add(application);
        var previousNames = (await Local(db.ClimateRoutines).Where(row => row.EquipmentId == asset.Id).Select(row => row.Name).ToArrayAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups)
        {
            var prefix = $"{definition.Code} · {group.Label}";
            var name = $"{prefix} · {definition.Name}";
            if (name.Length > 114) name = name[..114];
            var freeName = name;
            for (var i = 2; !previousNames.Add(freeName); i++) freeName = $"{name} ({i})";
            var procedure = NewProcedure(definition, freeName, group);
            var routine = new ClimateRoutine
            {
                CompanyId = Company, BranchId = Branch, EquipmentId = asset.Id, ContractId = input.Contract, TechnicianId = input.Technician,
                PlanApplicationId = application.Id, Name = freeName, Procedure = $"{definition.Code} · revisão {definition.Revision} · {group.Performer}",
                ProcedureId = procedure, Months = group.Months ?? 1, CalendarDays = group.Days, NextDay = input.FirstDay, AnchorDay = input.FirstDay.Day,
                UsageIntervalHours = group.Hours, MeterTarget = group.Hours.HasValue ? baseline + group.Hours.Value : null,
                AutomationOwnerId = group.Automatic ? access.User.Id : null
            };
            db.ClimateRoutines.Add(routine);
            ClimateAutomation.Schedule(db, routine, contract);
        }
        audit.Log(application.Id, "clima.plano_aplicar");
        await db.SaveChangesAsync(ct);
        return application.Id;
    }

    public async Task<IReadOnlyList<ClimateMeterEntry>> MeterAsync(Guid equipment, CancellationToken ct)
    {
        Require(true);
        await AssetAsync(equipment, ct);
        return await (from reading in Readings.AsNoTracking()
            join account in db.Accounts.AsNoTracking() on reading.AuthorId equals account.Id
            where reading.EquipmentId == equipment
            orderby reading.Created descending, reading.Id descending
            select new ClimateMeterEntry(reading.Id, reading.Hours, reading.Created, account.Name)).Take(50).ToArrayAsync(ct);
    }

    public async Task<Guid> ReadMeterAsync(Guid equipment, ClimateMeterInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        await AssetAsync(equipment, ct);
        if (input.Operation == Guid.Empty || input.Hours is < 0 or > MaximumReading || decimal.Round(input.Hours, 2) != input.Hours)
            throw new InvalidData("Informe um valor de 0 a 1.000.000.000 horas, com até duas casas decimais.");
        var existing = await Readings.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Operation, ct);
        if (existing is not null)
        {
            if (existing.EquipmentId == equipment && existing.Hours == input.Hours) return existing.Id;
            throw new ConcurrentEdit("Este identificador de leitura já foi utilizado.");
        }
        var previous = await CurrentMeterAsync(db, Company, Branch, equipment, ct);
        if (previous.HasValue && input.Hours < previous.Value)
            throw new InvalidData("A leitura acumulada precisa ser igual ou superior à última leitura registrada.");
        var now = DateTimeOffset.UtcNow;
        var day = ClimateAgenda.LocalDay(now);
        db.ClimateMeterReadings.Add(new()
        {
            Id = input.Operation, CompanyId = Company, BranchId = Branch, EquipmentId = equipment,
            Hours = input.Hours, AuthorId = access.User.Id, Created = now
        });
        var due = await Local(db.ClimateRoutines).Where(row => row.Active && row.EquipmentId == equipment && row.MeterTarget != null
            && !row.MeterDue && row.MeterTarget <= input.Hours).ToArrayAsync(ct);
        foreach (var routine in due)
        {
            var alreadyScheduledToday = await Local(db.ClimateRoutineRuns).AnyAsync(row => row.RoutineId == routine.Id && row.PlannedDay >= day, ct);
            var earliest = alreadyScheduledToday ? day.AddDays(1) : day;
            if (routine.NextDay < earliest) routine.NextDay = earliest;
            routine.MeterDue = true;
            routine.Version++;
            var end = await Local(db.ClimateContracts).Where(row => row.Id == routine.ContractId && row.Active)
                .Select(row => (DateOnly?)row.EndsOn).SingleOrDefaultAsync(ct);
            ClimateAutomation.Schedule(db, routine, end);
            audit.Log(routine.Id, "clima.horimetro_vencimento");
        }
        audit.Log(equipment, "clima.horimetro_registrar");
        await db.SaveChangesAsync(ct);
        return input.Operation;
    }

    internal static Task<decimal?> CurrentMeterAsync(TonniDb db, Guid company, Guid branch, Guid equipment, CancellationToken ct) =>
        db.ClimateMeterReadings.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && row.EquipmentId == equipment)
            .MaxAsync(row => (decimal?)row.Hours, ct);

    private Guid NewProcedure(ClimateMaintenanceView plan, string name, Group group)
    {
        var template = new ClimateProcedure { Id = Guid.NewGuid(), CompanyId = Company, BranchId = Branch, FromMaintenancePlan = true };
        var revision = new ClimateProcedureRevision
        {
            CompanyId = Company, BranchId = Branch, ProcedureId = template.Id, Revision = 1, Name = name,
            Service = plan.Name, Kind = "Preventiva", Source = $"{plan.Code} · revisão {plan.Revision}", Instructions = plan.Notes,
            Sections = JsonSerializer.Serialize(new[] { new ClimateProcedureSection("Itens do plano", group.Items.Select(ChecklistLabel).ToArray()) }),
            AuthorId = access.User.Id, Published = DateTimeOffset.UtcNow
        };
        db.ClimateProcedures.Add(template);
        db.ClimateProcedureRevisions.Add(revision);
        return template.Id;
    }

    private static string ChecklistLabel(ClimateMaintenanceItem item)
    {
        var target = string.IsNullOrEmpty(item.Component) ? "" : $" · {item.Component}";
        return $"{item.Description}{target}";
    }

    private static Group[] MakeGroups(ClimateMaintenanceView plan)
    {
        var permanent = plan.Items.Where(item => item.Always).ToArray();
        var periodic = plan.Items.Where(item => !item.Always).ToArray();
        if (periodic.Length == 0) periodic = permanent;
        return periodic.GroupBy(item => (Frequency: item.UsageHours.HasValue ? null : item.Frequency ?? plan.Frequency,
            Hours: item.UsageHours, Automatic: item.OnDue == OpenOrder, Performer: item.Performer!))
            .Select(group =>
            {
                var key = group.Key;
                var (days, months) = Interval(key.Frequency);
                return new Group(key.Hours.HasValue ? $"{key.Hours.Value} h" : key.Frequency!, days, months, key.Hours, key.Automatic,
                    key.Performer, group.Concat(permanent).Distinct().ToArray());
            }).ToArray();
    }

    private static (int? Days, int? Months) Interval(string? frequency) => frequency switch
    {
        "Semanal" => (7, null), "Quinzenal" => (15, null), "Mensal" => (null, 1), "Bimestral" => (null, 2),
        "Trimestral" => (null, 3), "Semestral" => (null, 6), "Anual" => (null, 12), _ => (null, null)
    };

    private sealed record Group(string Label, int? Days, int? Months, int? Hours, bool Automatic, string Performer, ClimateMaintenanceItem[] Items);
}
