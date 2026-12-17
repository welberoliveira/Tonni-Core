using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RechargePlanInput(Guid Operation, Guid SourceOrderId, Guid AssetId, Guid InspectionEventId, Guid? TechnicianId,
    int Months, DateOnly NextDay, decimal? Price, string? Note, int Version = 0);
public sealed record RechargePlanRow
{
    public Guid Id { get; init; }
    public Guid AssetId { get; init; }
    public Guid SourceOrderId { get; init; }
    public Guid InspectionEventId { get; init; }
    public Guid? TechnicianId { get; init; }
    public string Serial { get; init; } = "";
    public string Client { get; init; } = "";
    public string? Technician { get; init; }
    public int Months { get; init; }
    public DateOnly NextDay { get; init; }
    public decimal? Price { get; init; }
    public string? Note { get; init; }
    public bool Active { get; init; }
    public int Version { get; init; }
    public string StatusOn(DateOnly today) => !Active ? "Cancelado" : NextDay < today ? "Vencido" : "Em dia";
}

public sealed record RechargeOccurrenceRow(Guid AppointmentId, DateOnly PlannedDay, DateOnly ScheduledDay, Guid? OrderId, decimal? Price, string Status);

public sealed class ExtinguisherRechargePlans(TonniDb db, Access access, AccessService audit, ExtinguisherSchedule schedule, WorkService work)
{
    public static IReadOnlyList<(int Months, string Label)> Periods { get; } = [(1, "Mensal"), (3, "Trimestral"), (6, "Semestral"), (12, "Anual")];
    public static string Period(int months) => Periods.Single(value => value.Months == months).Label;
    public bool ShowPrice => access.Unit.Can(Permission.Finance);
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    public void Require() => schedule.Require(manager: true);

    private IQueryable<RechargePlanRow> Rows()
    {
        var showPrice = ShowPrice;
        return from plan in db.ExtinguisherRechargePlans.AsNoTracking()
               join asset in db.Catalog.AsNoTracking() on plan.AssetId equals asset.Id
               join local in db.ClientUnits.AsNoTracking() on plan.ClientUnitId equals local.Id
               join client in db.Clients.AsNoTracking() on local.ClientId equals client.Id
               join account in db.Accounts.AsNoTracking() on plan.TechnicianId equals account.Id into people
               from account in people.DefaultIfEmpty()
               where plan.CompanyId == Company && plan.BranchId == Branch
               select new RechargePlanRow { Id = plan.Id, AssetId = plan.AssetId, SourceOrderId = plan.SourceOrderId,
                   InspectionEventId = plan.InspectionEventId, TechnicianId = plan.TechnicianId, Serial = asset.Code, Client = client.Name,
                   Technician = account == null ? null : account.Name, Months = plan.Months, NextDay = plan.NextDay,
                   Price = showPrice ? plan.Price : null, Note = plan.Note, Active = plan.Active, Version = plan.Version };
    }

    public async Task<RechargePlanRow> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Rows().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<ExtinguisherScheduleSource> FindSourceAsync(string serial, CancellationToken ct)
    {
        Require();
        var code = CompanyService.Text(serial, "Número de série", 150);
        var asset = await db.Catalog.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch && row.Code == code && row.Active)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct) ?? throw new InvalidData("Não há um extintor ativo com esse número de série na filial.");
        return await LatestSourceAsync(asset, ct);
    }

    public async Task<IReadOnlyList<RechargePlanRow>> ListAsync(string? search, string? status, DateOnly today, int page, int size, CancellationToken ct)
    {
        Require();
        var query = status switch
        {
            null or "" or "ativos" => Rows().Where(row => row.Active),
            "vencidos" => Rows().Where(row => row.Active && row.NextDay < today),
            "em-dia" => Rows().Where(row => row.Active && row.NextDay >= today),
            "cancelados" => Rows().Where(row => !row.Active),
            "todos" => Rows(),
            _ => throw new InvalidData("Selecione uma situação válida.")
        };
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = CompanyService.Text(search, "Busca", 150);
            query = query.Where(row => row.Serial.Contains(term) || row.Client.Contains(term));
        }
        size = Math.Clamp(size, 1, 100);
        return await query.OrderBy(row => row.NextDay).ThenBy(row => row.Serial).ThenBy(row => row.Id)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * size).Take(size).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<RechargeOccurrenceRow>> HistoryAsync(Guid id, int page, int size, CancellationToken ct)
    {
        await GetAsync(id, ct);
        var showPrice = ShowPrice;
        size = Math.Clamp(size, 1, 100);
        return await (from occurrence in db.ExtinguisherRechargeOccurrences.AsNoTracking()
                      join agenda in db.ExtinguisherAppointments.AsNoTracking() on occurrence.AppointmentId equals agenda.Id
                      where occurrence.CompanyId == Company && occurrence.BranchId == Branch && occurrence.PlanId == id
                      let completed = agenda.OrderId.HasValue && db.WorkEvents.Any(evt => evt.CompanyId == Company && evt.BranchId == Branch
                          && evt.OrderId == agenda.OrderId && evt.Stage == "recargas" && !evt.Held)
                      orderby occurrence.PlannedDay descending, occurrence.AppointmentId
                      select new RechargeOccurrenceRow(agenda.Id, occurrence.PlannedDay, agenda.Day, agenda.OrderId,
                          showPrice ? occurrence.Price : null, agenda.Cancelled.HasValue ? "Cancelado" : completed ? "Concluído" : "Agendado"))
            .Skip((Math.Clamp(page, 1, 10000) - 1) * size).Take(size).ToListAsync(ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, RechargePlanInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var key = id ?? input.Operation;
        if (key == Guid.Empty || input.NextDay.Year < 1000 || !Periods.Any(period => period.Months == input.Months))
            throw new InvalidData("Informe uma data válida e selecione a periodicidade da recarga.");
        if (input.Price is decimal price)
        {
            access.Require(Permission.Finance);
            if (price < 0 || price > 99999999999999.99m || price != decimal.Round(price, 2))
                throw new InvalidData("Informe um valor não negativo, com até duas casas decimais.");
        }
        var note = CompanyService.Text(input.Note, "Observações", 2000, false);
        var row = await DbScope.ExtinguisherPlanForUpdateAsync(db, Company, Branch, key, ct);
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is not null)
        {
            if (row.SourceOrderId != input.SourceOrderId || row.AssetId != input.AssetId || row.InspectionEventId != input.InspectionEventId)
                throw new ConcurrentEdit("O equipamento e a inspeção de origem são os do plano cadastrado.");
            if (!id.HasValue)
            {
                if (row.Active && row.NextDay == input.NextDay && row.Months == input.Months && row.TechnicianId == input.TechnicianId && row.Note == note
                    && (!ShowPrice || row.Price == input.Price)) return key;
                throw new ConcurrentEdit("O identificador deste plano já foi utilizado.");
            }
            if (row.Version != input.Version) throw new ConcurrentEdit();
            if (!row.Active) throw new InvalidData("Reative o plano antes de editá-lo.");
            row.Version++;
        }
        else
        {
            var source = await schedule.SourceAsync(input.SourceOrderId, input.AssetId, input.InspectionEventId, ct, reuseOpenOrder: false);
            if (await DbScope.LatestExtinguisherInspectionAsync(db, Company, Branch, input.AssetId, ct) != source.EventId)
                throw new ConcurrentEdit("Use a inspeção mais recente do painel de validades para cadastrar o plano.");
            await CheckActiveAsync(input.AssetId, key, ct);
            row = new ExtinguisherRechargePlan { Id = key, CompanyId = Company, BranchId = Branch, AssetId = source.AssetId,
                ClientUnitId = source.ClientUnitId, SourceOrderId = source.OrderId, InspectionEventId = source.EventId };
            db.ExtinguisherRechargePlans.Add(row);
        }
        await work.ValidateAssignmentAsync(input.TechnicianId, ct);
        if (row.NextDay != input.NextDay) row.AnchorDay = input.NextDay.Day;
        row.NextDay = input.NextDay;
        row.Months = input.Months;
        row.TechnicianId = input.TechnicianId;
        row.Note = note;
        if (ShowPrice) row.Price = input.Price;
        audit.Log(key, id.HasValue ? "oficina.plano_recarga_editar" : "oficina.plano_recarga_criar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var plan = await FindAsync(id, ct);
        if (plan.Version != version) throw new ConcurrentEdit();
        if (plan.Active == active) return;
        if (active)
        {
            await CheckActiveAsync(plan.AssetId, plan.Id, ct);
            await CurrentSourceAsync(plan, ct);
            await work.ValidateAssignmentAsync(plan.TechnicianId, ct);
        }
        plan.Active = active;
        plan.Version++;
        audit.Log(id, active ? "oficina.plano_recarga_reativar" : "oficina.plano_recarga_cancelar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> GenerateAsync(Guid id, Guid operation, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var plan = await FindAsync(id, ct);
        if (operation == Guid.Empty) throw new InvalidData("Identifique a geração do compromisso.");
        if (await DbScope.ExtinguisherOccurrencePlanAsync(db, Company, Branch, operation, ct) is Guid existing)
            return existing == id ? operation : throw new ConcurrentEdit("A operação já foi usada por outro plano.");
        if (plan.Version != version) throw new ConcurrentEdit();
        if (!plan.Active) throw new InvalidData("Reative o plano antes de agendar a próxima recarga.");
        if (await DbScope.HasExtinguisherOccurrenceAsync(db, Company, Branch, id, plan.NextDay, ct))
            throw new ConcurrentEdit("Já existe um compromisso para esta data do plano.");
        var next = NextDate(plan);
        var source = await CurrentSourceAsync(plan, ct);
        var appointment = await schedule.BookRecurringAsync(new(operation, "Recarga", plan.ClientUnitId, null, source.OrderId,
            source.AssetId, source.EventId, plan.TechnicianId, plan.NextDay, null, null, plan.Note), ct);
        db.ExtinguisherRechargeOccurrences.Add(new ExtinguisherRechargeOccurrence { CompanyId = Company, BranchId = Branch, PlanId = id,
            AppointmentId = appointment, PlannedDay = plan.NextDay, Price = plan.Price });
        plan.NextDay = next;
        plan.Version++;
        audit.Log(id, "oficina.plano_recarga_gerar");
        await db.SaveChangesAsync(ct);
        return appointment;
    }

    private static DateOnly NextDate(ExtinguisherRechargePlan plan)
    {
        try
        {
            var month = new DateOnly(plan.NextDay.Year, plan.NextDay.Month, 1).AddMonths(plan.Months);
            return month.AddDays(Math.Min(plan.AnchorDay, DateTime.DaysInMonth(month.Year, month.Month)) - 1);
        }
        catch (ArgumentOutOfRangeException) { throw new InvalidData("A próxima recorrência ultrapassa o calendário. Revise a data do plano."); }
    }

    private async Task<ExtinguisherScheduleSource> CurrentSourceAsync(ExtinguisherRechargePlan plan, CancellationToken ct)
    {
        var source = await LatestSourceAsync(plan.AssetId, ct);
        if (source.ClientUnitId != plan.ClientUnitId)
            throw new InvalidData("O extintor foi inspecionado para outro cliente. Cancele este plano e cadastre um novo a partir de validades.");
        return source;
    }

    private async Task<ExtinguisherScheduleSource> LatestSourceAsync(Guid asset, CancellationToken ct)
    {
        var entry = await DbScope.LatestExtinguisherInspectionAsync(db, Company, Branch, asset, ct)
            ?? throw new InvalidData("Registre uma inspeção do extintor antes de cadastrar o plano.");
        var order = await db.ExtinguisherInspections.Where(row => row.CompanyId == Company && row.BranchId == Branch
            && row.AssetId == asset && row.EventId == entry).Select(row => (Guid?)row.OrderId).SingleOrDefaultAsync(ct)
            ?? throw new ConcurrentEdit("Atualize a consulta para recuperar a inspeção mais recente.");
        return await schedule.SourceAsync(order, asset, entry, ct, reuseOpenOrder: false);
    }

    private async Task CheckActiveAsync(Guid asset, Guid except, CancellationToken ct)
    {
        if (await DbScope.HasActiveExtinguisherPlanAsync(db, Company, Branch, asset, except, ct))
            throw new ConcurrentEdit("Já existe um plano ativo de recarga para este extintor.");
    }

    private async Task<ExtinguisherRechargePlan> FindAsync(Guid id, CancellationToken ct) =>
        await DbScope.ExtinguisherPlanForUpdateAsync(db, Company, Branch, id, ct) ?? throw new MissingRecord();

    private async Task LockAsync(CancellationToken ct)
    {
        Require();
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }
}
