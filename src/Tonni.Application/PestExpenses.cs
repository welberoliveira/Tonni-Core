using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestExpenseInput(Guid Operation, string? Kind, string? Payee, string? Description, string? Reference,
    DateOnly IssuedOn, DateOnly DueOn, decimal Amount, Guid? OrderId, Guid? ReceivableId, int Version = 0, IReadOnlyList<PayablePartInput>? Parts = null,
    string? CommissionCategory = null, DateOnly? CommissionMonth = null, Guid? CommissionPersonId = null,
    Guid? SupplierId = null, Guid? CategoryId = null);
public sealed record PestExpenseFilter(string? Search, string? Kind, string? Status, DateOnly? From, DateOnly? To,
    Guid? OrderId, Guid? ReceivableId, Guid? SupplierId = null, Guid? CategoryId = null);
public sealed record PestExpenseSource(Guid? OrderId, string? OrderCode, Guid? ReceivableId, string? ReceivableCode, bool Waiting, bool CanOpenOrder);
public sealed record PestExpenseRow(Guid Id, string Code, string Kind, string Payee, string Description, string Reference,
    DateOnly IssuedOn, DateOnly DueOn, decimal Amount, decimal Paid, decimal Balance, string Status, int Version, int PartNumber, int PartCount,
    Guid? SupplierId = null, Guid? CategoryId = null, string? CategoryName = null);
public sealed record PestExpenseFileRow(Guid Id, string Name, string Author, DateTimeOffset Created);
public sealed record PestExpenseView(PestExpenseRow Row, PestExpenseSource Source, bool CanEdit, string CancelReason,
    IReadOnlyList<PestExpenseFileRow> Files, IReadOnlyList<PayablePaymentRow> Payments, IReadOnlyList<PayablePartRow> Parts,
    PestExpenseCommission? Commission = null);
public sealed record PestExpenseCommission(DateOnly Month, string Category, Guid? PersonId, Guid? ClosingId);
public sealed record PestExpenseList(IReadOnlyList<PestExpenseRow> Rows, decimal Amount, decimal Paid, decimal Balance, bool More);

public sealed partial class PestExpenses(TonniDb db, Access access, AccessService audit, Product product, IObjectStore storage, FileVerification verifier)
{
    public const string Prefix = "DP";
    public const string Commission = "Comissão";
    public const string Waiting = "Aguardando recebimento";
    public static IReadOnlyList<string> Kinds { get; } = ["Conta a pagar", Commission, "Reembolso", "Custo de produto"];
    public static IReadOnlyList<string> States { get; } = [.. WorkshopPayables.Statuses, Waiting];
    public const int PageSize = 25;
    public bool CanManage => access.Unit.Administrator && access.Unit.Can(Permission.Finance);

    public void Require(bool manage = false)
    {
        if (product.Slug != "dedetizacao") throw new MissingRecord();
        access.Require(Permission.Finance);
        if (manage) access.RequireAdmin();
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<PestExpense> Expenses => Local(db.PestExpenses);
    private IQueryable<PestExpensePart> Parts => Local(db.PestExpenseParts);
    private IQueryable<PestExpensePayment> Payments => Local(db.PestExpensePayments).AsNoTracking();
    private IQueryable<PestExpenseFile> Files => Local(db.PestExpenseFiles).AsNoTracking();
    private IQueryable<WorkshopReceivable> Receivables => Local(db.WorkshopReceivables).AsNoTracking();
    private IQueryable<WorkOrder> Orders => Local(db.Orders).AsNoTracking();

    public async Task<PestExpenseList> ListAsync(PestExpenseFilter filter, int page, bool export, CancellationToken ct)
    {
        Require();
        if (filter.From > filter.To || !string.IsNullOrEmpty(filter.Kind) && !Kinds.Contains(filter.Kind)
            || !string.IsNullOrEmpty(filter.Status) && !States.Contains(filter.Status))
            throw new InvalidData("Confira os filtros de tipo, situação e vencimento.");
        if (filter.OrderId.HasValue || filter.ReceivableId.HasValue)
            await SourceAsync(filter.OrderId, filter.ReceivableId, false, ct);
        var text = CompanyService.Text(filter.Search, "Busca", 150, false);
        var today = WorkshopPayables.Today;
        var rows = Expenses.AsNoTracking();
        if (filter.OrderId.HasValue) rows = rows.Where(row => row.OrderId == filter.OrderId);
        if (filter.ReceivableId.HasValue) rows = rows.Where(row => row.ReceivableId == filter.ReceivableId);
        if (filter.SupplierId is Guid supplier) rows = rows.Where(row => row.SupplierId == (supplier == Guid.Empty ? (Guid?)null : supplier));
        if (filter.CategoryId is Guid category) rows = rows.Where(row => row.CategoryId == (category == Guid.Empty ? (Guid?)null : category));
        if (!string.IsNullOrEmpty(filter.Kind)) rows = rows.Where(row => row.Kind == filter.Kind);
        if (text.Length > 0)
        {
            var number = RecordCode.Parse(text, Prefix).GetValueOrDefault();
            rows = rows.Where(row => row.Number == number || row.Payee.Contains(text) || row.Description.Contains(text) ||
                row.Reference.Contains(text) || row.CategoryName != null && row.CategoryName.Contains(text));
        }

        var entries = from row in rows
                      join part in Parts.AsNoTracking() on row.Id equals part.ExpenseId
                      join receipt in Receivables on row.ReceivableId equals (Guid?)receipt.Id into receipts
                      from receipt in receipts.DefaultIfEmpty()
                      select new { Row = row, Part = part, Waiting = receipt != null && (receipt.CancelledAt != null || receipt.Received < receipt.Amount) };
        if (filter.From.HasValue) entries = entries.Where(entry => entry.Part.DueOn >= filter.From);
        if (filter.To.HasValue) entries = entries.Where(entry => entry.Part.DueOn <= filter.To);
        entries = filter.Status switch
        {
            WorkshopPayables.Cancelled => entries.Where(entry => entry.Row.Cancelled),
            WorkshopPayables.Settled => entries.Where(entry => !entry.Row.Cancelled && entry.Part.Paid == entry.Part.Amount),
            Waiting => entries.Where(entry => !entry.Row.Cancelled && entry.Part.Paid < entry.Part.Amount && entry.Waiting),
            WorkshopPayables.Overdue => entries.Where(entry => !entry.Row.Cancelled && !entry.Waiting && entry.Part.Paid < entry.Part.Amount && entry.Part.DueOn < today),
            WorkshopPayables.Partial => entries.Where(entry => !entry.Row.Cancelled && !entry.Waiting && entry.Part.Paid > 0 && entry.Part.Paid < entry.Part.Amount && entry.Part.DueOn >= today),
            WorkshopPayables.Open => entries.Where(entry => !entry.Row.Cancelled && !entry.Waiting && entry.Part.Paid == 0 && entry.Part.DueOn >= today),
            _ => entries
        };
        var totals = await entries.Where(entry => !entry.Row.Cancelled).GroupBy(_ => 1).Select(group =>
            new { Amount = group.Sum(entry => entry.Part.Amount), Paid = group.Sum(entry => entry.Part.Paid) }).SingleOrDefaultAsync(ct);
        var limit = export ? 10000 : PageSize;
        var result = await entries.OrderBy(entry => entry.Part.DueOn).ThenBy(entry => entry.Row.Number).ThenBy(entry => entry.Part.Number)
            .Skip(export ? 0 : (Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(limit + 1)
            .Select(entry => new { entry.Row, entry.Part, entry.Waiting, Count = Parts.Count(part => part.ExpenseId == entry.Row.Id) })
            .ToListAsync(ct);
        if (export && result.Count > limit) throw new InvalidData("Reduza o período ou os filtros para exportar os lançamentos.");
        audit.Log(filter.ReceivableId ?? filter.OrderId ?? Guid.Empty, export ? "dedet.despesas_exportar" : "dedet.despesas_consultar");
        await db.SaveChangesAsync(ct);
        var amount = totals?.Amount ?? 0;
        var paid = totals?.Paid ?? 0;
        return new(result.Take(limit).Select(entry =>
        {
            var part = ViewPart(entry.Row, entry.Part, entry.Waiting, today);
            return View(entry.Row, part.DueOn, part.Amount, part.Paid, part.Status, part.Number, entry.Count);
        }).ToArray(),
            amount, paid, amount - paid, result.Count > limit);
    }

    public async Task<PestExpenseView> DetailAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Expenses.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var source = await SourceAsync(row.OrderId, row.ReceivableId, false, ct);
        var files = await Files.Where(item => item.ExpenseId == id).OrderByDescending(item => item.Created).ThenBy(item => item.Id)
            .Select(item => new PestExpenseFileRow(item.Id, item.Name, item.Actor, item.Created)).ToArrayAsync(ct);
        var payments = await Payments.Where(item => item.ExpenseId == id).OrderByDescending(item => item.Created).ThenBy(item => item.Id).ToListAsync(ct);
        var parts = await Parts.AsNoTracking().Where(item => item.ExpenseId == id).OrderBy(item => item.Number).ToArrayAsync(ct);
        var today = WorkshopPayables.Today;
        var overdue = parts.Any(item => item.Paid < item.Amount && item.DueOn < today);
        var reversed = payments.Select(item => item.ReversesId).OfType<Guid>().ToHashSet();
        audit.Log(id, "dedet.despesa_consultar");
        await db.SaveChangesAsync(ct);
        return new(View(row, row.DueOn, row.Amount, row.Paid, Status(row.Cancelled, source.Waiting, overdue, row.Amount, row.Paid), 1, parts.Length),
            source, CanManage && !row.Cancelled && !row.HasPayments && !row.CommissionClosingId.HasValue, row.CancelReason, files,
            payments.Select(item => new PayablePaymentRow(item.Id, item.PartNumber, item.PaidOn, item.Created, item.Amount, item.Method, item.Reference,
                item.Actor, item.ReversesId, reversed.Contains(item.Id))).ToArray(),
            parts.Select(item => ViewPart(row, item, source.Waiting, today)).ToArray(), row.Kind == Commission ? CommissionInfo(row) : null);
    }

    public async Task<PestExpenseSource> SourceAsync(Guid? orderId, Guid? receivableId, bool creating, CancellationToken ct)
    {
        Require();
        WorkshopReceivable? receivable = null;
        if (receivableId is Guid receipt)
        {
            receivable = await Receivables.SingleOrDefaultAsync(row => row.Id == receipt, ct) ?? throw new MissingRecord();
            var original = await Local(db.PestReceivableOrigins).AsNoTracking().Where(row => row.ReceivableId == receipt)
                .Select(row => (Guid?)row.OrderId).SingleOrDefaultAsync(ct) ?? receivable.OrderId ?? throw new MissingRecord();
            if (orderId.HasValue && orderId != original) throw new InvalidData("A cobrança selecionada pertence a outra ordem.");
            orderId = original;
        }
        var order = orderId.HasValue ? await Orders.SingleOrDefaultAsync(row => row.Id == orderId, ct) ?? throw new MissingRecord() : null;
        if (creating && (order?.Archived == true || receivable?.CancelledAt is not null))
            throw new InvalidData("Escolha uma ordem e uma cobrança ativas para vincular à despesa.");
        var canOpen = order is not null && access.Unit.Can(Permission.Operations) && (access.Unit.Administrator || order.AssignedId == access.User.Id);
        return new(orderId, order?.Number, receivableId, receivable is null ? null : RecordCode.Format(receivable.SequenceNumber, WorkshopReceivables.Prefix),
            receivable is not null && (receivable.CancelledAt.HasValue || receivable.Received < receivable.Amount), canOpen);
    }

    public async Task<Guid> SaveAsync(Guid? id, PestExpenseInput input, Upload? upload, CancellationToken ct)
    {
        Require(true);
        ValidateOperation(input.Operation);
        ValidateMoney(input.Amount);
        if (input.Kind is null || !Kinds.Contains(input.Kind) || input.IssuedOn.Year < 2000 || input.IssuedOn > WorkshopPayables.Today
            || input.DueOn < input.IssuedOn || input.DueOn.Year > 2100)
            throw new InvalidData("Informe um tipo, uma data de emissão até hoje e um vencimento válido.");
        if (input.ReceivableId.HasValue && input.Kind != Commission)
            throw new InvalidData("O vínculo com uma conta a receber é reservado à comissão.");
        var description = CompanyService.Text(input.Description, "Descrição", 250);
        var reference = CompanyService.Text(input.Reference, "Referência", 150, false);

        await LockAsync(ct);
        if (!id.HasValue && await Expenses.Where(row => row.CreatorId == access.User.Id && row.CreateOperation == input.Operation)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct) is Guid replay) return replay;
        var source = await SourceAsync(input.OrderId, input.ReceivableId, !id.HasValue, ct);
        var row = id.HasValue ? await FindAsync(id.Value, ct) : new PestExpense
        {
            CompanyId = access.CompanyId, BranchId = access.BranchId, CreatorId = access.User.Id, CreateOperation = input.Operation,
            OrderId = source.OrderId, ReceivableId = source.ReceivableId
        };
        if (id.HasValue)
        {
            CheckVersion(row, input.Version);
            if (row.Cancelled || row.HasPayments) throw new InvalidData("Use o histórico para corrigir despesas canceladas ou com baixa registrada.");
            if (row.CommissionClosingId.HasValue) throw new InvalidData("Reabra o fechamento da comissão antes de alterar a despesa.");
            if (row.OrderId != source.OrderId || row.ReceivableId != source.ReceivableId)
                throw new InvalidData("As origens são definidas no cadastro da despesa.");
        }
        var previous = id.HasValue ? await Parts.Where(item => item.ExpenseId == id).ToDictionaryAsync(item => item.Number, ct) : [];
        var original = previous.Count > 1 ? previous.Values.OrderBy(item => item.Number)
            .Select(item => new PayablePartInput(item.DueOn, item.Amount)).ToArray() : null;
        var plan = input.Parts ?? original ?? [new(input.DueOn, input.Amount)];
        if (plan.Count is < 1 or > WorkshopPayables.MaximumParts || plan.Any(item => item is null
            || item.DueOn < input.IssuedOn || item.DueOn.Year > 2100 || item.Amount <= 0 || item.Amount > input.Amount
            || decimal.Round(item.Amount, 2) != item.Amount)
            || plan.Min(item => item.DueOn) != input.DueOn || plan.Sum(item => item.Amount) != input.Amount)
            throw new InvalidData("Informe até 24 parcelas com vencimentos válidos. O primeiro vencimento e a soma devem coincidir com os dados da despesa.");

        var commission = await ResolveCommissionAsync(row, input, ct);
        if (input.Kind == Commission && input.SupplierId is Guid requested && requested != Guid.Empty)
            throw new InvalidData("Use um favorecido ou uma pessoa da equipe para lançar a comissão.");
        (Guid? Id, string? Name) supplier = input.Kind == Commission ? (null, null)
            : await ResolveReferenceAsync(Local(db.PestExpenseSuppliers), input.SupplierId, row.SupplierId, row.Payee, "fornecedor ativo", ct);
        var category = await ResolveReferenceAsync(Local(db.PestExpenseCategories), input.CategoryId, row.CategoryId, row.CategoryName, "categoria ativa", ct);
        var payee = CompanyService.Text(supplier.Id.HasValue ? supplier.Name : commission.Payee, "Fornecedor ou pessoa da equipe", 150);
        (string Name, string Media, byte[] Bytes)? file = upload is null ? null : await VerifyFileAsync(upload, ct);
        if (id.HasValue) row.Version++;
        else
        {
            var last = await Expenses.MaxAsync(item => (int?)item.Number, ct);
            if (last >= ushort.MaxValue) throw new InvalidData("A sequência de despesas desta filial atingiu o limite.");
            row.Number = (ushort)(last.GetValueOrDefault() + 1);
            db.PestExpenses.Add(row);
        }
        row.Kind = input.Kind;
        row.Payee = payee;
        row.SupplierId = supplier.Id;
        row.CategoryId = category.Id;
        row.CategoryName = category.Name;
        row.CommissionCategory = commission.Category;
        row.CommissionMonth = commission.Month;
        row.CommissionPersonId = commission.PersonId;
        row.Description = description;
        row.Reference = reference;
        row.IssuedOn = input.IssuedOn;
        row.DueOn = input.DueOn;
        row.Amount = input.Amount;
        var number = 0;
        foreach (var item in plan.OrderBy(item => item.DueOn))
        {
            if (!previous.Remove(++number, out var part))
            {
                part = new() { CompanyId = row.CompanyId, BranchId = row.BranchId, ExpenseId = row.Id, Number = number };
                db.PestExpenseParts.Add(part);
            }
            part.DueOn = item.DueOn;
            part.Amount = item.Amount;
        }
        db.PestExpenseParts.RemoveRange(previous.Values);
        audit.Log(row.Id, id.HasValue ? "dedet.despesa_editar" : "dedet.despesa_criar");
        await PersistAsync(row, file, ct);
        return row.Id;
    }

    public async Task SetCancelledAsync(Guid id, bool cancel, int version, string? reason, CancellationToken ct)
    {
        Require(true);
        var note = cancel ? CompanyService.Text(reason, "Motivo do cancelamento", 350) : "";
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        CheckVersion(row, version);
        if (row.Cancelled == cancel) throw new InvalidData("A despesa já está nessa situação.");
        if (row.CommissionClosingId.HasValue) throw new InvalidData("Reabra o fechamento da comissão antes de cancelar a despesa.");
        if (row.Paid > 0) throw new InvalidData("Estorne os pagamentos antes de cancelar a despesa.");
        row.Cancelled = cancel;
        if (cancel) row.CancelReason = note;
        row.Version++;
        audit.Log(id, cancel ? "dedet.despesa_cancelar" : "dedet.despesa_restaurar", detail: cancel ? note : null);
        await db.SaveChangesAsync(ct);
    }

    private static PestExpenseRow View(PestExpense row, DateOnly due, decimal amount, decimal paid, string status, int number, int count) =>
        new(row.Id, RecordCode.Format(row.Number, Prefix), row.Kind, row.Payee, row.Description, row.Reference, row.IssuedOn,
            due, amount, paid, row.Cancelled ? 0 : amount - paid, status, row.Version, number, count, row.SupplierId, row.CategoryId, row.CategoryName);

    private static async Task<(Guid? Id, string? Name)> ResolveReferenceAsync<T>(IQueryable<T> records, Guid? requested,
        Guid? current, string? snapshot, string label, CancellationToken ct) where T : class, IPestExpenseReference
    {
        if (requested == Guid.Empty) return (null, null);
        if (!requested.HasValue || requested == current) return (current, snapshot);
        var name = await records.AsNoTracking().Where(row => row.Id == requested && row.Active).Select(row => row.Name).SingleOrDefaultAsync(ct)
            ?? throw new InvalidData($"Selecione um cadastro de {label} nesta filial.");
        return (requested, name);
    }

    private static PayablePartRow ViewPart(PestExpense row, PestExpensePart part, bool waiting, DateOnly today) =>
        new(part.Number, part.DueOn, part.Amount, part.Paid, row.Cancelled ? 0 : part.Amount - part.Paid,
            Status(row.Cancelled, waiting, part.DueOn < today, part.Amount, part.Paid));

    internal static string Status(bool cancelled, bool waiting, bool overdue, decimal amount, decimal paid) =>
        cancelled ? WorkshopPayables.Cancelled : paid == amount ? WorkshopPayables.Settled
            : waiting ? Waiting : overdue ? WorkshopPayables.Overdue : paid > 0 ? WorkshopPayables.Partial : WorkshopPayables.Open;

    private async Task<PestExpense> FindAsync(Guid id, CancellationToken ct) =>
        await Expenses.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private static void CheckVersion(PestExpense row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
    }

    private static void ValidateOperation(Guid operation)
    {
        if (operation == Guid.Empty) throw new InvalidData("Identifique o envio antes de salvar.");
    }

    private static void ValidateMoney(decimal amount)
    {
        if (amount <= 0 || amount > 999_999_999m || decimal.Round(amount, 2) != amount)
            throw new InvalidData("Informe um valor positivo de até duas casas decimais.");
    }
}
