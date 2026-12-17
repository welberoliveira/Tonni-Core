using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopExpensePlanInput(Guid Operation, int Version, Guid SupplierId, string? Description, string? Category,
    string? Reference, decimal Amount, int IntervalMonths, DateOnly FirstDue, DateOnly? EndsOn, bool Automatic);
public sealed record WorkshopExpensePlanRow(Guid Id, ushort Number, Guid SupplierId, string Supplier, string Description, string Category,
    string Reference, decimal Amount, int IntervalMonths, DateOnly FirstDue, DateOnly? EndsOn, bool Active, bool Automatic,
    int Version, DateOnly? Last, DateOnly? Next, string Generation)
{
    public string Code => RecordCode.Format(Number, WorkshopExpenses.Prefix);
}
public sealed record WorkshopExpenseEntry(Guid Id, ushort Number, string Description, string Supplier, string? Category,
    DateOnly Day, DateOnly? DueOn, decimal Total, decimal Paid, bool Cancelled, Guid? PlanId)
{
    public string Code => RecordCode.Format(Number, WorkshopPayables.Prefix);
    public string Status => Cancelled ? WorkshopPayables.Cancelled : Paid == Total ? WorkshopPayables.Settled
        : Paid > 0 ? WorkshopPayables.Partial : DueOn < WorkshopPayables.Today ? WorkshopPayables.Overdue : WorkshopPayables.Open;
}
public sealed record WorkshopExpensePage<T>(IReadOnlyList<T> Rows, bool More);

public sealed class WorkshopExpenses(TonniDb db, Access access, AccessService audit, Product product, WorkshopPayables payables)
{
    public const string Path = "/despesas";
    public const string Title = "Despesas";
    public const string Prefix = "DR";
    public const string JobKind = "oficina.despesa_recorrente";
    public const int PageSize = 25;
    public static IReadOnlyDictionary<int, string> Frequencies { get; } = new Dictionary<int, string>
    { [1] = "Mensal", [2] = "Bimestral", [3] = "Trimestral", [6] = "Semestral", [12] = "Anual" };
    public bool Manage => payables.MayManage;
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    private IQueryable<WorkshopExpensePlan> Plans => Local(db.WorkshopExpensePlans);
    private IQueryable<WorkshopPayable> Expenses => Local(db.WorkshopPayables).AsNoTracking().Where(row => row.PurchaseId == null);
    private IQueryable<WorkshopPayablePart> Parts => Local(db.WorkshopPayableParts).AsNoTracking();
    private IQueryable<T> Local<T>(DbSet<T> set) where T : class, IBranchRecord =>
        set.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    public void Require(bool manage = false)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        payables.Require(manage);
    }

    public async Task<WorkshopExpensePage<WorkshopExpenseEntry>> EntriesAsync(string? query, string? category, DateOnly? from,
        DateOnly? to, int page, CancellationToken ct, Guid? plan = null)
    {
        Require();
        if (from > to) throw new InvalidData("A data inicial deve ser anterior ou igual à data final.");
        var text = CompanyService.Text(query, "Busca", 150, false);
        var kind = CompanyService.Text(category, "Categoria", 80, false);
        var rows = Expenses;
        if (from.HasValue) rows = rows.Where(row => row.IssuedOn >= from);
        if (to.HasValue) rows = rows.Where(row => row.IssuedOn <= to);
        if (plan.HasValue) rows = rows.Where(row => row.ExpensePlanId == plan);
        if (kind.Length > 0) rows = rows.Where(row => row.ExpenseCategory == kind);
        if (text.Length > 0)
        {
            var code = RecordCode.Parse(text, WorkshopPayables.Prefix);
            rows = rows.Where(row => row.SequenceNumber == code || row.Description.Contains(text) || row.SupplierName.Contains(text)
                || row.ExpenseCategory != null && row.ExpenseCategory.Contains(text));
        }
        var items = await rows.OrderByDescending(row => row.IssuedOn).ThenByDescending(row => row.SequenceNumber)
            .Skip(Offset(page)).Take(PageSize + 1).Select(row => new WorkshopExpenseEntry(row.Id, row.SequenceNumber,
                row.Description, row.SupplierName, row.ExpenseCategory, row.IssuedOn,
                Parts.Where(part => part.PayableId == row.Id && part.Paid < part.Amount).Min(part => (DateOnly?)part.DueOn),
                row.Total, Parts.Where(part => part.PayableId == row.Id).Sum(part => part.Paid),
                row.CancelledAt != null, row.ExpensePlanId)).ToArrayAsync(ct);
        await LogAsync(plan ?? Branch, "lancamentos_consultar", ct);
        return Page(items);
    }

    public async Task<IReadOnlyList<string>> CategoriesAsync(CancellationToken ct, bool choices = false)
    {
        Require();
        var auxiliary = WorkshopAuxiliaries.ForBranch(db, access, WorkshopAuxiliaries.ExpenseCategories).AsNoTracking();
        var existing = Expenses.Where(row => row.ExpenseCategory != null).Select(row => row.ExpenseCategory!)
            .Union(Plans.AsNoTracking().Select(row => row.Category));
        if (choices) existing = existing.Where(name => !auxiliary.Any(item => !item.Active && item.Name == name));
        var historical = await existing.ToArrayAsync(ct);
        var available = await auxiliary.Where(row => row.Active).Select(row => row.Name).ToArrayAsync(ct);
        return available.Concat(historical).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true)).ToArray();
    }

    public async Task<WorkshopExpensePage<WorkshopExpensePlanRow>> PlanListAsync(string? query, string? category, bool inactive, int page, CancellationToken ct)
    {
        Require();
        var text = CompanyService.Text(query, "Busca", 150, false);
        var kind = CompanyService.Text(category, "Categoria", 80, false);
        var plans = Plans.AsNoTracking().Where(row => row.Active != inactive);
        if (kind.Length > 0) plans = plans.Where(row => row.Category == kind);
        if (text.Length > 0)
        {
            var code = RecordCode.Parse(text, Prefix);
            plans = plans.Where(row => row.Number == code || row.Description.Contains(text) || row.Category.Contains(text));
        }
        var results = await ReadAsync(plans.OrderBy(row => row.Description).ThenBy(row => row.Number).Skip(Offset(page)).Take(PageSize + 1), ct);
        await LogAsync(Branch, "recorrencias_consultar", ct);
        return Page(results);
    }

    public async Task<WorkshopExpensePlanRow> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        var result = (await ReadAsync(Plans.AsNoTracking().Where(row => row.Id == id), ct)).SingleOrDefault() ?? throw new MissingRecord();
        await LogAsync(id, "recorrencia_consultar", ct);
        return result;
    }

    private async Task<WorkshopExpensePlanRow[]> ReadAsync(IQueryable<WorkshopExpensePlan> plans, CancellationToken ct)
    {
        var suppliers = Local(db.WorkshopSuppliers).AsNoTracking();
        var jobs = Local(db.Jobs).AsNoTracking();
        var rows = await plans.Select(row => new
        {
            Plan = row,
            Supplier = suppliers.Where(supplier => supplier.Id == row.SupplierId).Select(supplier => supplier.Name).FirstOrDefault(),
            Last = Expenses.Where(expense => expense.ExpensePlanId == row.Id).Max(expense => expense.ExpenseDueOn),
            Failed = jobs.Any(job => job.Id == row.JobId && job.Failed != null),
            Retry = jobs.Any(job => job.Id == row.JobId && job.Attempts > 0 && job.Done == null)
        }).ToArrayAsync(ct);
        return rows.Select(row =>
        {
            var plan = row.Plan;
            var next = plan.Active ? Next(plan, row.Last) : null;
            var state = !plan.Active ? "Inativa" : !next.HasValue ? "Vigência encerrada" : !plan.OwnerId.HasValue ? "Geração manual"
                : row.Failed ? "Requer revisão" : row.Retry ? "Nova tentativa programada" : "Agendada";
            return new WorkshopExpensePlanRow(plan.Id, plan.Number, plan.SupplierId, row.Supplier ?? "Fornecedor da filial", plan.Description,
                plan.Category, plan.Reference, plan.Amount, plan.IntervalMonths, plan.FirstDue, plan.EndsOn, plan.Active,
                plan.OwnerId.HasValue, plan.Version, row.Last, next, state);
        }).ToArray();
    }

    public async Task<Guid> SaveAsync(Guid? id, WorkshopExpensePlanInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var key = id ?? input.Operation;
        var description = CompanyService.Text(input.Description, "Descrição", 250);
        var category = CompanyService.Text(input.Category, "Categoria de despesa", 80);
        var reference = CompanyService.Text(input.Reference, "Documento ou referência", 150, false);
        if (key == Guid.Empty || !Frequencies.ContainsKey(input.IntervalMonths) || input.FirstDue.Year is < 2000 or > 2100
            || input.EndsOn is { Year: > 2100 } || input.EndsOn < input.FirstDue)
            throw new InvalidData("Confira a frequência e as datas de vigência da despesa.");
        if (input.Amount is <= 0 or > 999_999_999m || input.Amount != decimal.Round(input.Amount, 2))
            throw new InvalidData("Informe um valor positivo com até duas casas decimais.");
        var submission = AccessService.Hash(JsonSerializer.Serialize(input with { Description = description, Category = category, Reference = reference }));
        var row = await Plans.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id.HasValue && row is null) throw new MissingRecord();
        if (!id.HasValue && row is not null)
        {
            if (row.Submission != submission) throw new ConcurrentEdit("Este envio já cadastrou uma recorrência com outros dados.");
            return key;
        }
        if ((row?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        if (row is { Active: false }) throw new InvalidData("Reative a recorrência antes de editar.");
        category = (await WorkshopAuxiliaries.ResolveNameAsync(db, access, WorkshopAuxiliaries.ExpenseCategories, category, row?.Category, false, ct))!;
        var last = row is null ? null : await LastAsync(key, ct);
        if (row is not null && last.HasValue && (row.FirstDue != input.FirstDue || row.IntervalMonths != input.IntervalMonths || input.EndsOn < last))
            throw new InvalidData("Preserve o primeiro vencimento, a frequência e os vencimentos já lançados.");
        await payables.WorkshopExpenseSupplierAsync(input.SupplierId, ct);
        if (row is null)
        {
            var previous = await Plans.MaxAsync(item => (ushort?)item.Number, ct);
            if (previous == ushort.MaxValue) throw new InvalidData("A filial atingiu o limite de códigos de recorrência.");
            row = new() { Id = key, CompanyId = Company, BranchId = Branch, Number = (ushort)((previous ?? 0) + 1), Submission = submission };
            db.WorkshopExpensePlans.Add(row);
        }
        else row.Version++;
        row.SupplierId = input.SupplierId;
        row.Description = description;
        row.Category = category;
        row.Reference = reference;
        row.Amount = input.Amount;
        row.IntervalMonths = input.IntervalMonths;
        row.FirstDue = input.FirstDue;
        row.EndsOn = input.EndsOn;
        row.OwnerId = input.Automatic ? access.User.Id : null;
        Schedule(row, last);
        await LogAsync(key, id.HasValue ? "recorrencia_editar" : "recorrencia_cadastrar", ct);
        return key;
    }

    public async Task SetActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (active && row.OwnerId.HasValue) row.OwnerId = access.User.Id;
        row.Active = active;
        row.Version++;
        Schedule(row, await LastAsync(id, ct));
        await LogAsync(id, active ? "recorrencia_reativar" : "recorrencia_inativar", ct);
    }

    public async Task<Guid> GenerateAsync(Guid id, int version, DateOnly due, CancellationToken ct)
    {
        await LockAsync(ct);
        return await GenerateAsync(await FindAsync(id, ct), version, due, false, ct);
    }

    public async Task<Guid?> ProcessAsync(QueuedJob job, CancellationToken ct)
    {
        if (product.Slug != "extintores" || job.Kind != JobKind) throw new AccessDenied();
        var input = JsonSerializer.Deserialize<JobInput>(job.Payload) ?? throw new InvalidData("Tarefa de despesa incompleta.");
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) throw new AccessDenied();
        var row = await db.WorkshopExpensePlans.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.CompanyId == job.CompanyId
            && item.BranchId == job.BranchId && item.Id == input.Plan && item.JobId == job.Id && item.Active, ct);
        if (row?.OwnerId is not Guid owner || input.Due > WorkshopPayables.Today) return null;
        await audit.ResolveBranchAutomationAsync(owner, job.CompanyId, job.BranchId, ct, requireFinance: true, requireOperations: false);
        return await GenerateAsync(row, row.Version, input.Due, true, ct);
    }

    private async Task<Guid> GenerateAsync(WorkshopExpensePlan row, int version, DateOnly due, bool automatic, CancellationToken ct)
    {
        var previous = await Expenses.Where(expense => expense.ExpensePlanId == row.Id && expense.ExpenseDueOn == due)
            .Select(expense => (Guid?)expense.Id).SingleOrDefaultAsync(ct);
        if (previous.HasValue) return previous.Value;
        if (row.Version != version) throw new ConcurrentEdit("O plano foi atualizado. Confira o próximo vencimento.");
        if (!row.Active || Next(row, await LastAsync(row.Id, ct)) != due || due > WorkshopPayables.Today)
            throw new InvalidData("Gere o próximo vencimento de um plano ativo na data prevista ou depois.");
        var id = await payables.IssueExpenseAsync(row, due, ct);
        row.Version++;
        Schedule(row, due);
        await LogAsync(id, automatic ? "recorrencia_geracao_automatica" : "recorrencia_geracao_manual", ct);
        return id;
    }

    private sealed record JobInput(Guid Plan, DateOnly Due);

    private void Schedule(WorkshopExpensePlan row, DateOnly? last)
    {
        row.JobId = null;
        if (!row.Active || !row.OwnerId.HasValue || Next(row, last) is not DateOnly next) return;
        var now = DateTimeOffset.UtcNow;
        var job = new QueuedJob { CompanyId = row.CompanyId, BranchId = row.BranchId, Kind = JobKind,
            Payload = JsonSerializer.Serialize(new JobInput(row.Id, next)),
            Available = next <= WorkshopPayables.Today ? now : ClimateAgenda.At(next, TimeOnly.MinValue) };
        db.Jobs.Add(job);
        row.JobId = job.Id;
    }

    private static DateOnly? Next(WorkshopExpensePlan plan, DateOnly? last)
    {
        var first = plan.FirstDue;
        var next = first;
        if (last is DateOnly previous)
        {
            var elapsed = (previous.Year - first.Year) * 12 + previous.Month - first.Month;
            next = first.AddMonths(elapsed + plan.IntervalMonths);
        }
        return next.Year <= 2100 && (!plan.EndsOn.HasValue || next <= plan.EndsOn) ? next : null;
    }

    private Task<DateOnly?> LastAsync(Guid id, CancellationToken ct) =>
        Expenses.Where(row => row.ExpensePlanId == id).MaxAsync(row => row.ExpenseDueOn, ct);

    private async Task<WorkshopExpensePlan> FindAsync(Guid id, CancellationToken ct) =>
        await Plans.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task LockAsync(CancellationToken ct)
    {
        Require(true);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private async Task LogAsync(Guid target, string action, CancellationToken ct)
    {
        audit.Log(target, "oficina.despesa_" + action);
        await db.SaveChangesAsync(ct);
    }

    private static WorkshopExpensePage<T> Page<T>(T[] rows) => new(rows.Take(PageSize).ToArray(), rows.Length > PageSize);
    private static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * PageSize;
}
