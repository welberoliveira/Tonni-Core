using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateRecurrenceInput(Guid Operation, Guid? ClientId, string Kind, string Description, string? Category,
    decimal Amount, string Frequency, int DueDay, DateOnly StartsOn, DateOnly? EndsOn, bool Automatic, int Version = 0, Guid? CategoryId = null, Guid? SupplierId = null, Guid? CostCenterId = null);
public sealed record ClimateRecurrenceView(ClimateBillRecurrence Plan, string Client, DateOnly? Next, bool HasBills, string State);
public sealed record ClimateRecurrenceRow(Guid Id, string Kind, string Description, string Category, decimal Amount, string Frequency,
    DateOnly StartsOn, DateOnly? EndsOn, bool Active, Guid? CategoryId, Guid? SupplierId, string SupplierName, Guid? CostCenterId, string CostCenterName);

public sealed partial class ClimateBilling
{
    public const string RecurrenceJob = "clima.gerar_recorrencia";
    private const string Fortnightly = "Quinzena";
    public static IReadOnlyList<string> RecurrenceFrequencies { get; } = [Fortnightly, "Mês", "Dois meses", "Trimestre", "Semestre", "Ano"];

    public async Task<IReadOnlyList<ClimateRecurrenceRow>> RecurrencesAsync(string? search, string? kind, bool archived, int page, CancellationToken ct)
    {
        Require();
        var rows = Scope(db.ClimateBillRecurrences).AsNoTracking().Where(row => row.Active != archived);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0) rows = rows.Where(row => row.Description.Contains(term) || row.Category.Contains(term) || row.SupplierName.Contains(term) || row.CostCenterName.Contains(term));
        if (kind is not null)
        {
            if (kind is not (Income or Expense)) throw new InvalidData("Selecione um tipo de recorrência válido.");
            rows = rows.Where(row => row.Kind == kind);
        }
        var result = await rows.OrderBy(row => row.Description).ThenBy(row => row.Id).Skip((Math.Clamp(page, 1, 10000) - 1) * 25)
            .Take(26).Select(row => new ClimateRecurrenceRow(row.Id, row.Kind, row.Description, row.Category, row.Amount, row.Frequency,
                row.StartsOn, row.EndsOn, row.Active, row.FinancialCategoryId, row.SupplierId, row.SupplierName, row.CostCenterId, row.CostCenterName)).ToArrayAsync(ct);
        audit.Log(Branch, "clima.recorrencia_consultar");
        await db.SaveChangesAsync(ct);
        return result;
    }

    public async Task<ClimateRecurrenceView> RecurrenceAsync(Guid id, CancellationToken ct)
    {
        Require();
        var plan = await Scope(db.ClimateBillRecurrences).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var last = await LastRecurrenceBillAsync(plan.Id, ct);
        var next = NextDue(plan, last);
        var job = plan.JobId is Guid jobId ? await Scope(db.Jobs).AsNoTracking().SingleOrDefaultAsync(row => row.Id == jobId, ct) : null;
        var state = !plan.Active ? "Arquivada" : next is null ? "Fora da vigência" : !plan.OwnerId.HasValue ? "Geração manual"
            : job?.Failed.HasValue == true ? "Requer revisão" : job?.Attempts > 0 ? "Nova tentativa programada" : "Agendada";
        var client = plan.ClientUnitId is Guid clientId ? await ClientNameAsync(db, Company, Branch, clientId, true, ct) : "Sem cliente";
        audit.Log(id, "clima.recorrencia_consultar");
        await db.SaveChangesAsync(ct);
        return new(plan, client, next, last.HasValue, state);
    }

    public async Task<Guid> SaveRecurrenceAsync(Guid? id, ClimateRecurrenceInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var key = id ?? input.Operation;
        var description = CompanyService.Text(input.Description, "Descrição", 250);
        var legacy = input.Category is null ? null : CompanyService.Text(input.Category, "Categoria", 80, false);
        var client = input.ClientId == Guid.Empty ? null : input.ClientId;
        ValidateMoney(input.Amount);
        if (key == Guid.Empty || input.Kind is not (Income or Expense) || !RecurrenceFrequencies.Contains(input.Frequency)
            || input.DueDay is < 1 or > 31 || input.StartsOn.Year is < 2000 or > 2100 || input.EndsOn is { Year: > 2100 }
            || input.EndsOn < input.StartsOn)
            throw new InvalidData("Confira o tipo, a frequência, o dia de vencimento e a vigência.");
        var plan = await Scope(db.ClimateBillRecurrences).SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id.HasValue && plan is null) throw new MissingRecord();
        if (!id.HasValue && plan is not null)
        {
            var requestedCategory = input.CategoryId == Guid.Empty ? null : input.CategoryId;
            if (plan.Kind == input.Kind && plan.Description == description && plan.FinancialCategoryId == requestedCategory
                && (requestedCategory.HasValue || plan.Category == (input.CategoryId == Guid.Empty ? "" : legacy ?? ""))
                && plan.SupplierId == ClimateSuppliers.NewSelection(input.SupplierId) && plan.Amount == input.Amount
                && plan.CostCenterId == ClimateCostCenters.Normalize(input.CostCenterId)
                && plan.Frequency == input.Frequency && plan.DueDay == input.DueDay && plan.StartsOn == input.StartsOn
                && plan.EndsOn == input.EndsOn && plan.ClientUnitId == client && plan.OwnerId.HasValue == input.Automatic) return plan.Id;
            throw new ConcurrentEdit("O identificador já foi usado em outro cadastro de recorrência.");
        }
        if (plan is not null && (!plan.Active || plan.Version != input.Version)) throw new ConcurrentEdit();
        var last = plan is null ? null : await LastRecurrenceBillAsync(plan.Id, ct);
        if (last.HasValue && plan is not null && (plan.Kind != input.Kind || plan.Frequency != input.Frequency
            || plan.DueDay != input.DueDay || plan.StartsOn != input.StartsOn || input.EndsOn < last))
            throw new InvalidData("Preserve o tipo, a frequência e as datas dos lançamentos já gerados.");
        if (client is Guid clientId && client != plan?.ClientUnitId && !await DbScope.ActiveClientAsync(db, Company, Branch, clientId, ct))
            throw new InvalidData("Selecione um cliente ativo da filial.");
        var supplier = await ClimateSuppliers.ResolveAsync(db, Company, Branch, input.Kind, input.SupplierId, plan?.SupplierId, plan?.SupplierName, ct);
        var center = await ClimateCostCenters.ResolveAsync(db, Company, Branch, input.CostCenterId, plan?.CostCenterId, plan?.CostCenterName, null, ct);
        var category = await ClimateFinancialCategories.ResolveAsync(db, Company, Branch, input.Kind, input.CategoryId,
            plan?.FinancialCategoryId, plan?.Kind, plan?.Category, legacy, ct);
        if (plan is null)
        {
            plan = new() { Id = key, CompanyId = Company, BranchId = Branch };
            db.ClimateBillRecurrences.Add(plan);
        }
        else plan.Version++;
        plan.ClientUnitId = client;
        plan.SupplierId = supplier.Id;
        plan.SupplierName = supplier.Name;
        plan.CostCenterId = center.Id;
        plan.CostCenterName = center.Name;
        plan.Kind = input.Kind;
        plan.Description = description;
        plan.FinancialCategoryId = category.Id;
        plan.Category = category.Label;
        plan.Amount = input.Amount;
        plan.Frequency = input.Frequency;
        plan.DueDay = input.DueDay;
        plan.StartsOn = input.StartsOn;
        plan.EndsOn = input.EndsOn;
        plan.OwnerId = input.Automatic ? access.User.Id : null;
        if (!last.HasValue && NextDue(plan, null) is null)
            throw new InvalidData("Nenhum vencimento cabe no período informado.");
        ScheduleRecurrence(plan, last);
        audit.Log(plan.Id, id.HasValue ? "clima.recorrencia_editar" : "clima.recorrencia_cadastrar");
        await db.SaveChangesAsync(ct);
        return plan.Id;
    }

    public async Task SetRecurrenceActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await LockAsync(ct);
        var plan = await FindRecurrenceAsync(id, ct);
        if (plan.Version != version) throw new ConcurrentEdit();
        if (plan.Active == active) return;
        plan.Active = active;
        plan.Version++;
        ScheduleRecurrence(plan, await LastRecurrenceBillAsync(id, ct));
        audit.Log(id, active ? "clima.recorrencia_restaurar" : "clima.recorrencia_arquivar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> GenerateRecurrenceAsync(Guid id, int version, DateOnly due, CancellationToken ct)
    {
        await LockAsync(ct);
        var plan = await FindRecurrenceAsync(id, ct);
        return await GenerateRecurrenceBillAsync(plan, version, due, false, ct);
    }

    public async Task<Guid?> ProcessRecurrenceAsync(QueuedJob job, CancellationToken ct)
    {
        if (product.Slug != "climatizacao" || job.Kind != RecurrenceJob) throw new AccessDenied();
        using var payload = JsonDocument.Parse(job.Payload);
        var id = payload.RootElement.GetProperty("recurrence").GetGuid();
        var due = DateOnly.ParseExact(payload.RootElement.GetProperty("due").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) throw new AccessDenied();
        var plan = await db.ClimateBillRecurrences.IgnoreQueryFilters().SingleOrDefaultAsync(row => row.Id == id
            && row.CompanyId == job.CompanyId && row.BranchId == job.BranchId && row.Active && row.JobId == job.Id, ct);
        if (plan?.OwnerId is not Guid owner || due > Today) return null;
        await audit.ResolveBranchAutomationAsync(owner, job.CompanyId, job.BranchId, ct, requireFinance: true, requireOperations: false);
        return await GenerateRecurrenceBillAsync(plan, plan.Version, due, true, ct);
    }

    private async Task<Guid> GenerateRecurrenceBillAsync(ClimateBillRecurrence plan, int version, DateOnly due, bool automatic, CancellationToken ct)
    {
        Require(true);
        var replay = await Scope(db.ClimateBills).AsNoTracking().Where(row => row.RecurrenceId == plan.Id && row.DueOn == due)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
        if (replay.HasValue) return replay.Value;
        if (plan.Version != version) throw new ConcurrentEdit("A recorrência foi atualizada. Confira os dados antes de gerar.");
        if (NextDue(plan, await LastRecurrenceBillAsync(plan.Id, ct)) != due)
            throw new InvalidData("Confira o próximo vencimento da recorrência ativa.");
        var clientName = plan.ClientUnitId is Guid client ? await ClientNameAsync(db, Company, Branch, client, false, ct) : "Sem cliente";
        var bill = new ClimateBill { CompanyId = Company, BranchId = Branch, ClientUnitId = plan.ClientUnitId, ClientName = clientName,
            Kind = plan.Kind, RecurrenceId = plan.Id, Description = plan.Description, Category = plan.Category,
            FinancialCategoryId = plan.FinancialCategoryId, SupplierId = plan.SupplierId, SupplierName = plan.SupplierName,
            CostCenterId = plan.CostCenterId, CostCenterName = plan.CostCenterName, Amount = plan.Amount,
            IssuedOn = Today, DueOn = due, Automatic = automatic };
        db.ClimateBills.Add(bill);
        ScheduleRecurrence(plan, due);
        audit.Log(bill.Id, automatic ? "clima.recorrencia_gerar_automatica" : "clima.recorrencia_gerar");
        await db.SaveChangesAsync(ct);
        return bill.Id;
    }

    private void ScheduleRecurrence(ClimateBillRecurrence plan, DateOnly? last)
    {
        plan.JobId = null;
        if (!plan.OwnerId.HasValue || NextDue(plan, last) is not DateOnly due) return;
        var now = DateTimeOffset.UtcNow;
        var queued = new QueuedJob { CompanyId = plan.CompanyId, BranchId = plan.BranchId, Kind = RecurrenceJob,
            Payload = JsonSerializer.Serialize(new { recurrence = plan.Id, due }), Available = due <= ClimateAgenda.LocalDay(now)
                ? now : ClimateAgenda.At(due, TimeOnly.MinValue) };
        db.Jobs.Add(queued);
        plan.JobId = queued.Id;
    }

    private async Task<ClimateBillRecurrence> FindRecurrenceAsync(Guid id, CancellationToken ct) =>
        await Scope(db.ClimateBillRecurrences).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private Task<DateOnly?> LastRecurrenceBillAsync(Guid id, CancellationToken ct) =>
        Scope(db.ClimateBills).AsNoTracking().Where(row => row.RecurrenceId == id)
            .OrderByDescending(row => row.DueOn).Select(row => (DateOnly?)row.DueOn).FirstOrDefaultAsync(ct);

    private static DateOnly? NextDue(ClimateBillRecurrence plan, DateOnly? last)
    {
        if (!plan.Active) return null;
        DateOnly AtDay(DateOnly month) => new(month.Year, month.Month, Math.Min(plan.DueDay, DateTime.DaysInMonth(month.Year, month.Month)));
        var months = plan.Frequency switch { "Dois meses" => 2, "Trimestre" => 3, "Semestre" => 6, "Ano" => 12, _ => 1 };
        var due = last is DateOnly previous
            ? plan.Frequency == Fortnightly ? previous.AddDays(15) : AtDay(previous.AddMonths(months))
            : AtDay(plan.StartsOn);
        if (due < plan.StartsOn) due = AtDay(plan.StartsOn.AddMonths(1));
        return due.Year <= 2100 && (!plan.EndsOn.HasValue || due <= plan.EndsOn) ? due : null;
    }
}
