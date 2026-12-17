using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateContractInput(Guid Operation, Guid Client, string Name, string Scope, DateOnly StartsOn, DateOnly EndsOn,
    int Months, decimal? MonthlyValue, Guid[] Equipment, int Version = 0, int? BillingDay = null, bool? AutomaticBilling = null);
public sealed record ClimateRoutineInput(Guid Operation, Guid Equipment, Guid? Contract, Guid Technician, string Name, string Procedure,
    DateOnly NextDay, int Months, int Version = 0, bool? Automatic = null, Guid? ProcedureId = null);
public sealed record ClimateContractView
{
    public Guid Id { get; init; }
    public Guid ClientId { get; init; }
    public string Client { get; init; } = "";
    public string Name { get; init; } = "";
    public string Scope { get; init; } = "";
    public DateOnly StartsOn { get; init; }
    public DateOnly EndsOn { get; init; }
    public int Months { get; init; }
    public decimal? MonthlyValue { get; init; }
    public ClimateQuoteOrigin? QuoteOrigin { get; init; }
    public int? BillingDay { get; init; }
    public bool AutomaticBilling { get; init; }
    public bool MayChangeTerm { get; init; }
    public bool HasRenewals { get; init; }
    public bool Active { get; init; }
    public int Version { get; init; }
}

public sealed record ClimateRoutineView
{
    public Guid Id { get; init; }
    public Guid EquipmentId { get; init; }
    public string Equipment { get; init; } = "";
    public string Client { get; init; } = "";
    public Guid? ContractId { get; init; }
    public string? Contract { get; init; }
    public DateOnly? ContractEndsOn { get; init; }
    public Guid TechnicianId { get; init; }
    public string Technician { get; init; } = "";
    public string Name { get; init; } = "";
    public string Procedure { get; init; } = "";
    public Guid? ProcedureId { get; init; }
    public DateOnly NextDay { get; init; }
    public int Months { get; init; }
    public Guid? PlanApplicationId { get; init; }
    public int? CalendarDays { get; init; }
    public int? UsageIntervalHours { get; init; }
    public bool MeterDue { get; init; }
    public decimal? MeterTarget { get; init; }
    public bool AwaitingMeter => UsageIntervalHours.HasValue && !MeterDue;
    public string Frequency => UsageIntervalHours is int hours ? $"A cada {hours:N0} horas de uso" : CalendarDays is int days ? $"A cada {days} dias"
        : Months == 2 ? "Bimestral" : ClimatePlans.Interval(Months);
    public bool Active { get; init; }
    public int Version { get; init; }
    public bool WithinTerm => ContractEndsOn is null || NextDay <= ContractEndsOn;
    public bool Automatic { get; init; }
    public DateTimeOffset? AutomaticAvailable { get; init; }
    public DateTimeOffset? AutomaticFailed { get; init; }
    public int AutomaticAttempts { get; init; }
    public string? AutomaticIssue { get; init; }
    public string AutomaticState => !Automatic ? "Manual" : !Active ? "Pausada" : !WithinTerm ? "Fora da vigência"
        : AwaitingMeter ? "Aguardando horímetro" : AutomaticFailed.HasValue ? "Requer revisão" : AutomaticAttempts > 0 ? "Nova tentativa programada" : "Agendada";
    public string? AutomaticMessage => AutomaticIssue switch
    {
        "clima.permissao" => "O administrador que ativou a geração perdeu acesso à filial ou a permissão de operações. Um administrador habilitado pode editar a rotina e salvar a opção de geração automática.",
        "clima.dados" => "Revise o equipamento, o profissional e a vigência antes de salvar a rotina novamente.",
        "clima.falha" => "A geração encontrou uma falha de processamento. Consulte a próxima tentativa ou salve novamente para reagendar.",
        _ => null
    };
}

public sealed record ClimatePlanAsset
{
    public Guid Id { get; init; }
    public Guid ClientId { get; init; }
    public string Client { get; init; } = "";
    public string Place { get; init; } = "";
    public string Room { get; init; } = "";
    public string Code { get; init; } = "";
    public string Model { get; init; } = "";
    public Guid? TypeId { get; init; }
    public Guid PlaceId { get; init; }
    public Guid ModelId { get; init; }
}

public sealed record ClimatePlannedWork
{
    public Guid RoutineId { get; init; }
    public Guid OrderId { get; init; }
    public ushort Number { get; init; }
    public string Name { get; init; } = "";
    public string Procedure { get; init; } = "";
    public string? Contract { get; init; }
    public DateOnly PlannedDay { get; init; }
    public int IntervalDays { get; init; }
    public int? UsageIntervalHours { get; init; }
    public DateTimeOffset? CompletedOn { get; init; }
    public bool Archived { get; init; }
    public bool Automatic { get; init; }
}

public sealed partial class ClimatePlans(TonniDb db, Access access, AccessService audit, WorkService work, Product product)
{
    public static IReadOnlyList<(int Months, string Text)> Intervals { get; } = [(1, "Mensal"), (3, "Trimestral"), (6, "Semestral"), (12, "Anual")];
    public static string Interval(int months) => Intervals.SingleOrDefault(row => row.Months == months).Text ?? "—";
    public bool Manage => access.Unit.Administrator;
    public bool Finance => access.Unit.Can(Permission.Finance);
    public bool MayManageFinance => ClimatePermissions.CanManageFinance(access.Unit);
    private bool FinancialConsultation => access.Unit.Can(ClimatePermissions.FinanceReadOnly);
    public bool MayReadQuotes => ClimatePermissions.CanReadQuotes(access.Unit);
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    public void Require(bool manager = false)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manager) access.RequireAdmin();
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    private IQueryable<ClimatePlanAsset> AssetRows(bool active)
    {
        return from asset in Local(db.ClimateEquipment).AsNoTracking()
               join catalog in Local(db.Catalog) on asset.Id equals catalog.Id
               join room in Local(db.ClimateRooms) on asset.RoomId equals room.Id
               join place in Local(db.ClimatePlaces) on room.PlaceId equals place.Id
               join model in Local(db.ClimateModels) on asset.ModelId equals model.Id
               join link in Local(db.ClientUnits) on place.ClientUnitId equals link.Id
               join client in db.Clients on link.ClientId equals client.Id
               where !active || catalog.Active && model.Active && room.Active && place.Active && link.Active
               select new ClimatePlanAsset { Id = asset.Id, ClientId = link.Id, Client = client.Name, Place = place.Name,
                   Room = room.Name, Code = catalog.Code, Model = catalog.Name, TypeId = model.EquipmentTypeId,
                   PlaceId = place.Id, ModelId = model.Id };
    }

    public async Task<IReadOnlyList<ClimatePlanAsset>> AssetsAsync(Guid? contractId, CancellationToken ct)
    {
        Require(true);
        var assets = AssetRows(contractId is null);
        if (contractId.HasValue)
        {
            await ContractAsync(contractId.Value, ct);
            return await (from link in Local(db.ClimateContractAssets).AsNoTracking()
                join asset in assets on link.EquipmentId equals asset.Id
                where link.ContractId == contractId.Value
                select asset).ToListAsync(ct);
        }
        return await assets.ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ClimateChoice>> TechniciansAsync(CancellationToken ct)
    {
        Require(true);
        var people = await (from link in Local(db.Memberships).AsNoTracking()
                            join person in db.Accounts on link.AccountId equals person.Id
                            where link.Active && person.Active
                            orderby person.Name
                            select new { person.Id, person.Name, link.Permissions }).ToListAsync(ct);
        return people.Where(row => row.Permissions.Contains(Permission.Operations)).Select(row => new ClimateChoice(row.Id, row.Name)).ToArray();
    }

    private IQueryable<ClimateContractView> Contracts()
    {
        var finance = Finance;
        var consultation = FinancialConsultation;
        var billable = BillableContracts();
        return from contract in Local(db.ClimateContracts).AsNoTracking()
               join link in Local(db.ClientUnits) on contract.ClientUnitId equals link.Id
               join client in db.Clients on link.ClientId equals client.Id
               select new ClimateContractView { Id = contract.Id, ClientId = link.Id, Client = client.Name, Name = contract.Name,
                   Scope = contract.Scope, StartsOn = contract.StartsOn, EndsOn = contract.EndsOn, Months = contract.Months,
                   MonthlyValue = finance ? contract.MonthlyValue : null, BillingDay = finance ? contract.BillingDay : null,
                   AutomaticBilling = finance && contract.BillingOwnerId != null,
                   MayChangeTerm = !consultation || !billable.Any(row => row.Id == contract.Id),
                   HasRenewals = Local(db.ClimateContractRenewals).Any(row => row.ContractId == contract.Id), Active = contract.Active, Version = contract.Version };
    }

    public async Task<ClimateContractView> ContractAsync(Guid id, CancellationToken ct)
    {
        Require(true);
        var contract = await Contracts().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        return contract with { QuoteOrigin = await ClimateCommercial.ForContractAsync(db, Company, Branch, id, MayReadQuotes, ct) };
    }

    public async Task<IReadOnlyList<ClimateContractView>> ContractsAsync(string? search, bool archived, int page, CancellationToken ct)
    {
        Require(true);
        var query = Contracts().Where(row => row.Active != archived);
        var text = CompanyService.Text(search, "Busca", 150, false);
        if (text.Length > 0) query = query.Where(row => row.Name.Contains(text) || row.Client.Contains(text));
        return await query.OrderBy(row => row.Name).ThenBy(row => row.Id).Skip(Skip(page)).Take(30).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ClimateChoice>> ContractChoicesAsync(CancellationToken ct)
    {
        Require(true);
        return await Local(db.ClimateContracts).AsNoTracking().Where(row => row.Active).OrderBy(row => row.Name)
            .Select(row => new ClimateChoice(row.Id, row.Name)).ToListAsync(ct);
    }

    public async Task<Guid> SaveContractAsync(Guid? id, ClimateContractInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var equipment = (input.Equipment ?? []).Distinct().ToArray();
        if (equipment.Length is < 1 or > 300) throw new InvalidData("Selecione entre 1 e 300 equipamentos cobertos pelo contrato.");
        if (input.StartsOn.Year < 1000 || input.EndsOn < input.StartsOn) throw new InvalidData("Confira a vigência do contrato.");
        ValidateInterval(input.Months);
        if ((input.MonthlyValue.HasValue || input.BillingDay.HasValue || input.AutomaticBilling.HasValue) && !MayManageFinance)
            throw new AccessDenied();
        if (input.BillingDay is < 1 or > 31) throw new InvalidData("Informe um dia de vencimento de 1 a 31.");
        if (input.MonthlyValue is decimal value)
        {
            if (value is < 0 or > 999999999999.99m || value != decimal.Round(value, 2))
                throw new InvalidData("Informe um valor válido com até duas casas decimais.");
        }
        var name = CompanyService.Text(input.Name, "Nome do contrato", 150);
        var scope = CompanyService.Text(input.Scope, "Escopo da manutenção", 2000);
        var key = Operation(id ?? input.Operation);
        var contract = await Local(db.ClimateContracts).SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id.HasValue && contract is null) throw new MissingRecord();
        var links = await Local(db.ClimateContractAssets).Where(row => row.ContractId == key).ToListAsync(ct);
        if (!id.HasValue && contract is not null)
        {
            if (contract.Active && contract.ClientUnitId == input.Client && contract.Name == name && contract.Scope == scope
                && contract.StartsOn == input.StartsOn && contract.EndsOn == input.EndsOn && contract.Months == input.Months
                && (!MayManageFinance || contract.MonthlyValue == input.MonthlyValue && (!input.BillingDay.HasValue || contract.BillingDay == input.BillingDay)
                    && (!input.AutomaticBilling.HasValue || input.AutomaticBilling.Value == contract.BillingOwnerId.HasValue))
                && equipment.ToHashSet().SetEquals(links.Select(row => row.EquipmentId))) return key;
            throw new ConcurrentEdit("Este identificador de cadastro já foi utilizado.");
        }
        if (contract is not null)
        {
            CheckVersion(contract.Active, contract.Version, input.Version);
            if (contract.ClientUnitId != input.Client) throw new InvalidData("O cliente é definido quando o contrato é cadastrado.");
            if (contract.StartsOn != input.StartsOn || contract.EndsOn != input.EndsOn)
                await RequireTermChangeAsync(key, ct);
            if ((contract.StartsOn != input.StartsOn || contract.EndsOn != input.EndsOn
                || MayManageFinance && (contract.MonthlyValue != input.MonthlyValue || input.BillingDay.HasValue && contract.BillingDay != input.BillingDay))
                && await Local(db.ClimateContractRenewals).AnyAsync(row => row.ContractId == key, ct))
                throw new InvalidData("As datas, o dia de vencimento e o valor do período original estão preservados no histórico. Registre uma nova renovação para o próximo período.");
            if (await Local(db.ClimateRoutines).AnyAsync(row => row.ContractId == key && row.Active && !equipment.Contains(row.EquipmentId), ct))
                throw new InvalidData("Arquive as rotinas ativas dos equipamentos que serão retirados da cobertura.");
            if (await Local(db.ClimateRoutines).AnyAsync(row => row.ContractId == key && row.Active && row.NextDay < input.StartsOn, ct))
                throw new InvalidData("A data inicial do contrato ficará depois de uma rotina ativa.");
            contract.Version++;
        }
        else
        {
            contract = new ClimateContract { Id = key, CompanyId = Company, BranchId = Branch, ClientUnitId = input.Client };
            db.ClimateContracts.Add(contract);
        }
        await CheckAssetsAsync(input.Client, equipment, ct);
        if (await Local(db.ClimateContracts).AnyAsync(row => row.Id != key && row.ClientUnitId == input.Client && row.Name == name, ct))
            throw new InvalidData("Já existe um contrato com esse nome para o cliente.");
        var rescheduleBilling = contract.StartsOn != input.StartsOn || contract.EndsOn != input.EndsOn
            || MayManageFinance && (contract.MonthlyValue != input.MonthlyValue || input.BillingDay.HasValue || input.AutomaticBilling.HasValue);
        if (id.HasValue && contract.EndsOn != input.EndsOn)
        {
            var affected = await Local(db.ClimateRoutines).Where(row => row.ContractId == key && row.Active && row.AutomationOwnerId != null
                && (row.NextDay <= contract.EndsOn) != (row.NextDay <= input.EndsOn)).ToListAsync(ct);
            foreach (var routine in affected)
            {
                ClimateAutomation.Schedule(db, routine, input.EndsOn);
                routine.Version++;
            }
        }
        contract.Name = name;
        contract.Scope = scope;
        contract.StartsOn = input.StartsOn;
        contract.EndsOn = input.EndsOn;
        contract.Months = input.Months;
        if (MayManageFinance) contract.MonthlyValue = input.MonthlyValue;
        if (input.BillingDay.HasValue) contract.BillingDay = input.BillingDay;
        if (input.AutomaticBilling.HasValue) contract.BillingOwnerId = input.AutomaticBilling.Value ? access.User.Id : null;
        if (contract.BillingOwnerId.HasValue && !await ClimateMonthlyBills.HasPositiveAmountAsync(db, contract, ct))
            throw new InvalidData("Informe um valor mensal positivo ou desative a geração automática das mensalidades.");
        if (rescheduleBilling) await ClimateMonthlyBills.ScheduleAsync(db, contract, ct);
        db.ClimateContractAssets.RemoveRange(links.Where(row => !equipment.Contains(row.EquipmentId)));
        foreach (var asset in equipment.Except(links.Select(row => row.EquipmentId)))
            db.ClimateContractAssets.Add(new() { CompanyId = Company, BranchId = Branch, ContractId = key, EquipmentId = asset });
        audit.Log(key, id.HasValue ? "clima.editar.contratos" : "clima.criar.contratos");
        await db.SaveChangesAsync(ct);
        return key;
    }

    private async Task CheckAssetsAsync(Guid client, Guid[] equipment, CancellationToken ct)
    {
        var eligible = await AssetRows(true).Where(row => row.ClientId == client && equipment.Contains(row.Id))
            .Select(row => row.Id).CountAsync(ct);
        if (eligible != equipment.Length) throw new InvalidData("Selecione equipamentos ativos do mesmo cliente nesta filial.");
    }

    private IQueryable<ClimateContract> BillableContracts()
    {
        var renewals = Local(db.ClimateContractRenewals);
        return Local(db.ClimateContracts).Where(row => row.MonthlyValue > 0 || row.BillingOwnerId != null
            || renewals.Any(renewal => renewal.ContractId == row.Id && renewal.MonthlyValue > 0));
    }

    private async Task RequireTermChangeAsync(Guid id, CancellationToken ct)
    {
        if (FinancialConsultation && await BillableContracts().AnyAsync(row => row.Id == id, ct))
            throw new AccessDenied();
    }

    public async Task SetContractActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Local(db.ClimateContracts).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        await RequireTermChangeAsync(id, ct);
        if (!active && await Local(db.ClimateRoutines).AnyAsync(item => item.ContractId == id && item.Active, ct))
            throw new InvalidData("Arquive as rotinas ativas antes de arquivar o contrato.");
        if (active)
        {
            var assets = await Local(db.ClimateContractAssets).Where(link => link.ContractId == id).Select(link => link.EquipmentId).ToArrayAsync(ct);
            await CheckAssetsAsync(row.ClientUnitId, assets, ct);
        }
        row.Active = active;
        row.Version++;
        await ClimateMonthlyBills.ScheduleAsync(db, row, ct);
        audit.Log(id, active ? "clima.restaurar.contratos" : "clima.arquivar.contratos");
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<ClimateRoutineView> Routines()
    {
        var manager = Manage;
        var user = access.User.Id;
        return from routine in Local(db.ClimateRoutines).AsNoTracking()
               join equipment in AssetRows(false) on routine.EquipmentId equals equipment.Id
               join person in db.Accounts on routine.TechnicianId equals person.Id
               join contract in Local(db.ClimateContracts) on routine.ContractId equals contract.Id into contracts
               from contract in contracts.DefaultIfEmpty()
               join scheduled in Local(db.Jobs).Where(row => row.Kind == ClimateAutomation.Kind) on routine.AutomationJobId equals scheduled.Id into jobs
               from scheduled in jobs.DefaultIfEmpty()
               where manager || routine.TechnicianId == user
               select new ClimateRoutineView { Id = routine.Id, EquipmentId = equipment.Id, Equipment = equipment.Code + " · " + equipment.Model,
                   Client = equipment.Client, Name = routine.Name, Procedure = routine.Procedure, ProcedureId = routine.ProcedureId, ContractId = routine.ContractId,
                   Contract = contract == null ? null : contract.Name, ContractEndsOn = contract == null ? null : contract.EndsOn,
                   TechnicianId = routine.TechnicianId, Technician = person.Name, NextDay = routine.NextDay, Months = routine.Months,
                   PlanApplicationId = routine.PlanApplicationId, CalendarDays = routine.CalendarDays, UsageIntervalHours = routine.UsageIntervalHours,
                   MeterDue = routine.MeterDue, MeterTarget = routine.MeterTarget,
                   Active = routine.Active, Version = routine.Version, Automatic = routine.AutomationOwnerId != null,
                   AutomaticAvailable = scheduled == null || scheduled.Failed != null ? null : scheduled.Available,
                   AutomaticFailed = scheduled == null ? null : scheduled.Failed, AutomaticAttempts = scheduled == null ? 0 : scheduled.Attempts,
                   AutomaticIssue = !manager || scheduled == null ? null : scheduled.LastError };
    }

    internal IQueryable<ClimateRoutineView> OverdueRoutines(DateOnly day)
    {
        Require();
        return UpcomingRoutines().Where(row => row.NextDay < day || row.NextDay == day && row.PlanApplicationId.HasValue && !row.Automatic);
    }

    public async Task<ClimateRoutineView> RoutineAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Routines().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<IReadOnlyList<ClimateRoutineView>> RoutinesAsync(string? search, bool archived, Guid? contract, Guid? asset, int page, CancellationToken ct)
    {
        Require();
        var query = Routines().Where(row => row.Active != archived);
        if (contract.HasValue) query = query.Where(row => row.ContractId == contract);
        if (asset.HasValue) query = query.Where(row => row.EquipmentId == asset);
        var text = CompanyService.Text(search, "Busca", 150, false);
        if (text.Length > 0) query = query.Where(row => row.Name.Contains(text) || row.Client.Contains(text) || row.Equipment.Contains(text));
        return await query.OrderBy(row => row.NextDay).ThenBy(row => row.Name).ThenBy(row => row.Id).Skip(Skip(page)).Take(30).ToListAsync(ct);
    }

    public async Task<Guid> SaveRoutineAsync(Guid? id, ClimateRoutineInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var key = Operation(id ?? input.Operation);
        var name = CompanyService.Text(input.Name, "Nome da rotina", 120);
        var procedure = CompanyService.Text(input.Procedure, "Procedimento", 1500, !input.ProcedureId.HasValue);
        ValidateInterval(input.Months);
        var routine = await Local(db.ClimateRoutines).SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id.HasValue && routine is null) throw new MissingRecord();
        if (!id.HasValue && routine is not null)
        {
            if (routine.Active && routine.EquipmentId == input.Equipment && routine.ContractId == input.Contract && routine.TechnicianId == input.Technician
                && routine.Name == name && routine.Procedure == procedure && routine.ProcedureId == input.ProcedureId && routine.Months == input.Months
                && (!input.Automatic.HasValue || input.Automatic.Value == routine.AutomationOwnerId.HasValue)
                && (routine.NextDay == input.NextDay || await Local(db.ClimateRoutineRuns).AnyAsync(row => row.RoutineId == key && row.PlannedDay == input.NextDay, ct))) return key;
            throw new ConcurrentEdit("Este identificador de cadastro já foi utilizado.");
        }
        if (routine?.PlanApplicationId is not null) throw new InvalidData("Atualize a aplicação do plano para alterar esta rotina.");
        if (input.ProcedureId is Guid selected)
        {
            await ClimateProcedures.CurrentAsync(db, Company, Branch, selected, "Preventiva", ct);
            if (await Local(db.ClimateProcedures).AnyAsync(row => row.Id == selected && row.FromMaintenancePlan, ct))
                throw new InvalidData("Escolha um procedimento independente. As atividades do plano são aplicadas pela ficha do plano.");
        }
        var keepExhaustedTerm = routine is not null && routine.ContractId == input.Contract && routine.NextDay == input.NextDay;
        var settings = await ValidateRoutineAsync(input.Equipment, input.Contract, input.Technician, input.NextDay, ct, keepExhaustedTerm);
        if (routine is not null)
        {
            CheckVersion(routine.Active, routine.Version, input.Version);
            if (routine.EquipmentId != input.Equipment) throw new InvalidData("O equipamento é definido quando a rotina é cadastrada.");
            if (await Local(db.ClimateRoutineRuns).AnyAsync(row => row.RoutineId == key && row.PlannedDay >= input.NextDay, ct))
                throw new InvalidData("A próxima execução precisa ser posterior aos ciclos já gerados.");
            routine.Version++;
        }
        else
        {
            routine = new ClimateRoutine { Id = key, CompanyId = Company, BranchId = Branch, EquipmentId = input.Equipment };
            db.ClimateRoutines.Add(routine);
        }
        if (await Local(db.ClimateRoutines).AnyAsync(row => row.Id != key && row.EquipmentId == input.Equipment && row.Name == name, ct))
            throw new InvalidData("Já existe uma rotina com esse nome para o equipamento.");
        if (routine.NextDay != input.NextDay) routine.AnchorDay = input.NextDay.Day;
        routine.NextDay = input.NextDay;
        routine.Name = name;
        routine.Procedure = procedure;
        routine.ProcedureId = input.ProcedureId;
        routine.ContractId = input.Contract;
        routine.TechnicianId = input.Technician;
        routine.Months = input.Months;
        if (input.Automatic.HasValue) routine.AutomationOwnerId = input.Automatic.Value ? access.User.Id : null;
        ClimateAutomation.Schedule(db, routine, settings.EndsOn);
        audit.Log(key, id.HasValue ? "clima.editar.rotinas" : "clima.criar.rotinas");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task SetRoutineActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Local(db.ClimateRoutines).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        DateOnly? endsOn = null;
        if (active)
        {
            if (row.PlanApplicationId is Guid application && !await Local(db.ClimateMaintenanceApplications).AnyAsync(item => item.Id == application && item.Active, ct))
                throw new InvalidData("Esta aplicação foi substituída. Consulte a aplicação atual do plano.");
            if (row.ProcedureId is Guid selected) await ClimateProcedures.CurrentAsync(db, Company, Branch, selected, "Preventiva", ct);
            if (row.UsageIntervalHours.HasValue && !row.MeterDue && row.MeterTarget is decimal target
                && await ClimateMaintenancePlans.CurrentMeterAsync(db, Company, Branch, row.EquipmentId, ct) >= target)
            {
                var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
                if (row.NextDay < today) row.NextDay = today;
                if (await Local(db.ClimateRoutineRuns).AnyAsync(item => item.RoutineId == id && item.PlannedDay >= row.NextDay, ct))
                    row.NextDay = row.NextDay.AddDays(1);
                row.MeterDue = true;
            }
            endsOn = (await ValidateRoutineAsync(row.EquipmentId, row.ContractId, row.TechnicianId, row.NextDay, ct)).EndsOn;
            if (row.AutomationOwnerId.HasValue) row.AutomationOwnerId = access.User.Id;
        }
        row.Active = active;
        row.Version++;
        ClimateAutomation.Schedule(db, row, endsOn);
        audit.Log(id, active ? "clima.restaurar.rotinas" : "clima.arquivar.rotinas");
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> GenerateAsync(Guid id, Guid operation, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var key = Operation(operation);
        var row = await Local(db.ClimateRoutines).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var previous = await Local(db.ClimateRoutineRuns).AsNoTracking().SingleOrDefaultAsync(item => item.Id == key, ct);
        if (previous is not null) return previous.RoutineId == id ? previous.OrderId : throw new ConcurrentEdit("Este envio pertence a outra rotina.");
        CheckVersion(row.Active, row.Version, version);
        return await GenerateCycleAsync(row, key, false, ct);
    }

    internal async Task<Guid> GenerateCycleAsync(ClimateRoutine row, Guid key, bool automatic, CancellationToken ct, Guid? visitId = null)
    {
        Require(true);
        var settings = await ValidateRoutineAsync(row.EquipmentId, row.ContractId, row.TechnicianId, row.NextDay, ct);
        decimal? meter = null;
        if (row.UsageIntervalHours.HasValue)
        {
            if (!row.MeterDue || row.NextDay > ClimateAgenda.LocalDay(DateTimeOffset.UtcNow))
                throw new InvalidData("A execução por horas depende de uma leitura vencida e da data programada.");
            meter = await ClimateMaintenancePlans.CurrentMeterAsync(db, Company, Branch, row.EquipmentId, ct);
            if (!meter.HasValue || meter < row.MeterTarget) throw new InvalidData("Confira a última leitura do horímetro.");
        }
        var next = row.UsageIntervalHours.HasValue ? row.NextDay : NextCycle(row);
        var order = await work.CreateAsync(new(row.Name, settings.Client, row.TechnicianId, row.NextDay, row.EquipmentId,
            ClimateProcedureId: row.ProcedureId), ct, automatic);
        if (automatic) await ClimateServiceVisits.AttachRoutineAsync(db, row, order, settings.Client, visitId, ct);
        db.ClimateRoutineRuns.Add(new() { Id = key, CompanyId = Company, BranchId = Branch, RoutineId = row.Id, OrderId = order,
            PlannedDay = row.NextDay, IntervalDays = next.DayNumber - row.NextDay.DayNumber, UsageIntervalHours = row.UsageIntervalHours,
            Name = row.Name, Procedure = row.Procedure, Contract = settings.Contract, Automatic = automatic });
        row.NextDay = next;
        if (meter.HasValue)
        {
            row.MeterTarget = meter.Value + row.UsageIntervalHours!.Value;
            row.MeterDue = false;
        }
        row.Version++;
        ClimateAutomation.Schedule(db, row, settings.EndsOn);
        audit.Log(row.Id, automatic ? "clima.automatizar.rotinas" : "clima.gerar.rotinas");
        await db.SaveChangesAsync(ct);
        return order;
    }

    public async Task<IReadOnlyList<ClimatePlannedWork>> HistoryAsync(Guid id, int page, CancellationToken ct)
    {
        await RoutineAsync(id, ct);
        var orders = VisibleRuns().Where(row => row.RoutineId == id);
        return await orders.OrderByDescending(row => row.PlannedDay).ThenBy(row => row.OrderId).Skip(Skip(page)).Take(30).ToListAsync(ct);
    }

    private IQueryable<ClimatePlannedWork> VisibleRuns()
    {
        var manager = Manage;
        var user = access.User.Id;
        return from run in Local(db.ClimateRoutineRuns).AsNoTracking()
               join order in Local(db.Orders) on run.OrderId equals order.Id
               where manager || order.AssignedId == user
               select new ClimatePlannedWork { RoutineId = run.RoutineId, OrderId = run.OrderId, Number = order.SequenceNumber,
                   Name = run.Name, Procedure = run.Procedure, Contract = run.Contract, PlannedDay = run.PlannedDay, IntervalDays = run.IntervalDays, UsageIntervalHours = run.UsageIntervalHours,
                   CompletedOn = order.Closed, Archived = order.Archived, Automatic = run.Automatic };
    }

    internal static Task<ClimatePlannedWork?> ForOrderAsync(TonniDb db, WorkOrder order, CancellationToken ct) =>
        db.ClimateRoutineRuns.AsNoTracking().Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.OrderId == order.Id)
            .Select(row => new ClimatePlannedWork { RoutineId = row.RoutineId, OrderId = row.OrderId, Number = order.SequenceNumber,
                Name = row.Name, Procedure = row.Procedure, Contract = row.Contract, PlannedDay = row.PlannedDay, IntervalDays = row.IntervalDays, UsageIntervalHours = row.UsageIntervalHours,
                CompletedOn = order.Closed, Archived = order.Archived, Automatic = row.Automatic }).SingleOrDefaultAsync(ct);

    internal static async Task RequireNoPlansAsync(TonniDb db, Guid company, Guid branch, Guid equipment, CancellationToken ct)
    {
        if (await db.ClimateRoutines.AnyAsync(row => row.CompanyId == company && row.BranchId == branch && row.EquipmentId == equipment && row.Active, ct)
            || await (from link in db.ClimateContractAssets
                      join contract in db.ClimateContracts on link.ContractId equals contract.Id
                      where link.CompanyId == company && link.BranchId == branch && link.EquipmentId == equipment && contract.Active
                      select link).AnyAsync(ct))
            throw new InvalidData("Arquive as rotinas e retire o equipamento da cobertura dos contratos ativos antes de continuar.");
    }

    internal async Task<DateOnly?> ValidateMaintenanceAssignmentAsync(Guid equipment, Guid? contract, Guid technician, DateOnly day, CancellationToken ct) =>
        (await ValidateRoutineAsync(equipment, contract, technician, day, ct)).EndsOn;

    private async Task<(Guid Client, string? Contract, DateOnly? EndsOn)> ValidateRoutineAsync(Guid equipment, Guid? contract, Guid technician, DateOnly day,
        CancellationToken ct, bool keepExhaustedTerm = false)
    {
        if (day.Year is < 1000 or > 9998) throw new InvalidData("Informe uma data válida para a próxima execução.");
        if (technician == Guid.Empty) throw new InvalidData("Escolha um técnico da filial.");
        await work.ValidateAssignmentAsync(technician, ct);
        var asset = await AssetRows(true).Where(row => row.Id == equipment).Select(row => (Guid?)row.ClientId).SingleOrDefaultAsync(ct)
            ?? throw new InvalidData("Escolha um equipamento ativo da filial.");
        if (contract is null) return (asset, null, null);
        var exists = await Local(db.ClimateContracts).AsNoTracking().SingleOrDefaultAsync(row => row.Id == contract && row.Active && row.ClientUnitId == asset, ct);
        if (exists is null || !await Local(db.ClimateContractAssets).AnyAsync(row => row.ContractId == contract && row.EquipmentId == equipment, ct))
            throw new InvalidData("Escolha um contrato ativo que cubra o equipamento.");
        if (day < exists.StartsOn || day > exists.EndsOn && !keepExhaustedTerm) throw new InvalidData("A data da execução precisa estar dentro da vigência do contrato.");
        return (asset, exists.Name, exists.EndsOn);
    }

    private static DateOnly NextCycle(ClimateRoutine row) => row.CalendarDays is int days ? row.NextDay.AddDays(days) : CycleAfter(row.NextDay, row.Months, row.AnchorDay);

    internal static DateOnly CycleAfter(DateOnly day, int months, int anchorDay)
    {
        var month = new DateOnly(day.Year, day.Month, 1).AddMonths(months);
        return month.AddDays(Math.Min(anchorDay, DateTime.DaysInMonth(month.Year, month.Month)) - 1);
    }

    private static int Skip(int page) => (Math.Clamp(page, 1, 10000) - 1) * 30;
    private static Guid Operation(Guid key) => key != Guid.Empty ? key : throw new InvalidData("Identifique o envio do formulário.");

    private static void CheckVersion(bool active, int current, int version)
    {
        if (current != version) throw new ConcurrentEdit();
        if (!active) throw new InvalidData("Restaure o registro antes de realizar esta operação.");
    }

    private static void ValidateInterval(int months)
    {
        if (!Intervals.Any(row => row.Months == months)) throw new InvalidData("Selecione a periodicidade da manutenção.");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require(true);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }
}
