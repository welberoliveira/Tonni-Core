using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopCashInput(Guid Operation, DateOnly Day, string? Kind, string? Description, string? Reference, decimal Amount, int Version = 0,
    string? Category = null, Guid? SupplierId = null, Guid? CashAccountId = null, Guid? FinancialCategoryId = null);
public sealed record WorkshopCashLine(Guid Id, Guid Source, string Code, DateOnly Day, DateTimeOffset Created, string Kind, string Description,
    string Reference, string Method, string Author, int? Part, decimal Amount, decimal Balance = 0, string? Category = null, string? Supplier = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CashAccountId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CashAccount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? FinancialCategoryId = null);
public sealed record WorkshopCashReport(DateOnly From, DateOnly To, decimal Opening, decimal Closing, decimal Incoming, decimal Outgoing,
    IReadOnlyList<WorkshopCashLine> Lines,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CashAccount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CategoryScope = null);
public sealed record WorkshopCashEntryDetail(WorkshopCashLine Line, int Version, bool Cancelled, string? CancelReason, bool Closed, Guid? SupplierId = null);
public sealed record WorkshopCashEntryPreview(DateOnly Day, string Kind, string Description, string Reference, decimal Amount,
    string? Category = null, string? Supplier = null, string? CashAccount = null);
public sealed record WorkshopClosingPreview(DateOnly Month, WorkshopCashReport Report, string Fingerprint);
public sealed record WorkshopClosingInfo(Guid Id, string Code, DateOnly Month, int Revision, DateTimeOffset ClosedAt, string Author,
    string Company, string Branch, DateTimeOffset? ReopenedAt, string? ReopenedBy, string? Reason,
    [property: JsonIgnore] int? WaterBrandVersion = null);
public sealed record WorkshopClosingDetail(WorkshopClosingInfo Info, WorkshopCashReport Report, bool CanReopen);

public sealed partial class WorkshopCash(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string EntryIn = "Entrada avulsa";
    public const string EntryOut = "Saída avulsa";
    public const string Receipt = "Recebimento";
    public const string ReverseReceipt = "Estorno de recebimento";
    public const string Payment = "Pagamento";
    public const string ReversePayment = "Estorno de pagamento";
    public const string CounterPayment = "Venda de balcão";
    public const string CounterRefund = "Estorno de balcão";
    private const string EntryPrefix = "CX";
    internal const string ClosingPrefix = "FC";
    public static IReadOnlyList<string> Kinds { get; } = [Receipt, Payment, ReverseReceipt, ReversePayment, EntryIn, EntryOut];
    public static IReadOnlyList<string> EntryKinds { get; } = [EntryIn, EntryOut];
    public static DateOnly ThisMonth => MonthOf(WorkshopPayables.Today);
    public bool MayManage => access.Unit.Administrator && access.Unit.Can(Permission.Finance);
    public bool IsWater => product.Slug == "agua-e-gas";
    public bool IsRental => product.Slug == "locacao";
    public IReadOnlyList<string> VisibleKinds => IsRental ? Kinds : [.. Kinds, CounterPayment, CounterRefund];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    public void Require(bool manage = false)
    {
        if (product.Slug is not ("extintores" or "agua-e-gas" or "locacao")) throw new MissingRecord();
        access.Require(Permission.Finance);
        if (manage) access.RequireAdmin();
    }

    public Task<ReportBrand?> ClosingBrandAsync(WorkshopClosingInfo closing, CancellationToken ct)
    {
        Require();
        return IsWater ? WaterDocumentBrand.ForVersionAsync(db, Company, closing.WaterBrandVersion, closing.Company, ct)
            : WorkshopCompanyAccount.DocumentBrandAsync(db, Company, closing.Company, ct);
    }

    private IQueryable<T> Local<T>(DbSet<T> set) where T : class, IBranchRecord =>
        set.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    public static DateOnly MonthOf(DateOnly day) => new(day.Year, day.Month, 1);

    public static async Task RequireOpenDayAsync(TonniDb db, Guid company, Guid branch, DateOnly day, CancellationToken ct)
    {
        if (await DbScope.WorkshopCashDayClosedAsync(db, company, branch, day, ct))
            throw new InvalidData("O movimento pertence a uma competência fechada. Reabra o período para corrigir essa data.");
    }

    private Task<DateOnly?> LatestAsync(CancellationToken ct) => Local(db.WorkshopCashClosings)
        .Where(row => row.ReopenedAt == null).MaxAsync(row => (DateOnly?)row.Month, ct);

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    public async Task<WorkshopCashReport> ReportAsync(DateOnly? from, DateOnly? to, string? kind, string? search, bool export, CancellationToken ct,
        string? category = null, Guid? cashAccount = null)
    {
        Require();
        var first = from ?? ThisMonth;
        if (first.Year is < 1000 or > 9998) throw new InvalidData("Informe uma data inicial válida.");
        var last = to ?? MonthOf(first).AddMonths(1).AddDays(-1);
        if (last < first || last.DayNumber - first.DayNumber > 365
            || !string.IsNullOrEmpty(kind) && !VisibleKinds.Contains(kind))
            throw new InvalidData("Informe datas válidas, um período de até 366 dias e um tipo de movimento da lista.");
        var (categoryId, categoryName) = await ReadCategoryFilterAsync(category, ct);
        if (cashAccount.HasValue && !IsRental) throw new InvalidData("O filtro por conta está disponível no caixa de Locação.");
        var query = CompanyService.Text(search, "Busca", 150, false);
        var report = (await JournalAsync(first, last, ct, cashAccount, category, categoryId)) with { CategoryScope = categoryName };
        if (query.Length > 0 || !string.IsNullOrEmpty(kind))
        {
            var lines = report.Lines.Where(line => (string.IsNullOrEmpty(kind) || kind == line.Kind) && Match(line, query)).ToArray();
            report = report with { Incoming = TotalIn(lines), Outgoing = TotalOut(lines), Lines = lines };
        }
        await AuditAsync(cashAccount.GetValueOrDefault(), export ? "oficina.caixa_exportar" : "oficina.caixa_consultar", ct);
        return report;
    }

    internal static bool Match(WorkshopCashLine line, string query)
    {
        if (query.Length == 0) return true;
        var comparison = CultureInfo.GetCultureInfo("pt-BR").CompareInfo;
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        return new[] { line.Code, line.Description, line.Reference, line.Author, line.Method, line.Category, line.Supplier, line.CashAccount }
            .Any(value => value is not null && comparison.IndexOf(value, query, options) >= 0);
    }

    private async Task<WorkshopCashReport> JournalAsync(DateOnly start, DateOnly end, CancellationToken ct, Guid? cashAccount = null,
        string? category = null, Guid? categoryId = null)
    {
        var receipts = Local(db.WorkshopReceiptPayments).AsNoTracking();
        var payments = Local(db.WorkshopPayablePayments).AsNoTracking();
        var manual = Local(db.WorkshopCashEntries).AsNoTracking().Where(row => row.CancelledAt == null);
        Dictionary<Guid, string>? accountNames = null;
        string? accountName = null;
        if (IsRental)
        {
            accountNames = (await RentalCashAccounts.ChoicesAsync(db, Company, Branch, true, ct)).ToDictionary(row => row.Id, row => row.Name);
            if (cashAccount is Guid selected)
            {
                if (!accountNames.TryGetValue(selected, out accountName)) throw new MissingRecord();
                var id = RentalCashAccounts.Normalize(selected);
                receipts = receipts.Where(row => row.CashAccountId == id);
                payments = payments.Where(row => row.CashAccountId == id);
                manual = manual.Where(row => row.CashAccountId == id);
            }
        }
        if (!string.IsNullOrEmpty(category))
        {
            manual = CategoryEntries(manual, category, categoryId);
            if (category != Receipt) receipts = receipts.Where(row => false);
            if (category is "Compra" or "Conta a pagar")
            {
                var purchase = category == "Compra";
                var titles = Local(db.WorkshopPayables);
                payments = payments.Where(row => titles.Any(title => title.Id == row.PayableId && (title.PurchaseId != null) == purchase));
            }
            else payments = payments.Where(row => false);
        }
        var opening = await receipts.Where(row => row.ReceivedOn < start).SumAsync(row => (decimal?)row.Amount, ct) ?? 0;
        opening -= await payments.Where(row => row.PaidOn < start).SumAsync(row => (decimal?)row.Amount, ct) ?? 0;
        opening += await manual.Where(row => row.Day < start).SumAsync(row => (decimal?)(row.Kind == EntryIn ? row.Amount : -row.Amount), ct) ?? 0;

        var incoming = await (from movement in receipts
            where movement.ReceivedOn >= start && movement.ReceivedOn <= end
            join title in Local(db.WorkshopReceivables).AsNoTracking() on movement.ReceivableId equals title.Id
            select new { Movement = movement, title.Description }).ToListAsync(ct);
        var outgoing = await (from movement in payments
            where movement.PaidOn >= start && movement.PaidOn <= end
            join title in Local(db.WorkshopPayables).AsNoTracking() on movement.PayableId equals title.Id
            join author in db.Accounts.AsNoTracking() on movement.ActorId equals author.Id
            select new { Movement = movement, title.SequenceNumber, title.Description, title.SupplierName, title.PurchaseId, Author = author.Name }).ToListAsync(ct);
        var entries = await manual.Where(row => row.Day >= start && row.Day <= end).ToListAsync(ct);
        var counter = IsRental ? (0m, Array.Empty<WorkshopCashLine>()) : IsWater ? await CounterJournalAsync(start, end, ct)
            : await WorkshopCounterJournalAsync(start, end, ct);
        opening += counter.Item1;
        var lines = incoming.Select(item => new WorkshopCashLine(item.Movement.Id, item.Movement.ReceivableId,
                RecordCode.Format(item.Movement.SequenceNumber, WorkshopReceivables.ReceiptPrefix), item.Movement.ReceivedOn, item.Movement.Created,
                item.Movement.ReversesId.HasValue ? ReverseReceipt : Receipt, item.Description, item.Movement.Reference,
                item.Movement.Method, item.Movement.ActorName, item.Movement.PartNumber, item.Movement.Amount,
                Category: IsRental ? Receipt : null, CashAccountId: item.Movement.CashAccountId))
            .Concat(outgoing.Select(item => new WorkshopCashLine(item.Movement.Id, item.Movement.PayableId,
                RecordCode.Format(item.SequenceNumber, WorkshopPayables.Prefix), item.Movement.PaidOn, item.Movement.Created,
                item.Movement.ReversesId.HasValue ? ReversePayment : Payment, item.Description, item.Movement.Reference,
                item.Movement.Method, item.Author, item.Movement.Number, -item.Movement.Amount,
                Category: IsRental ? item.PurchaseId.HasValue ? "Compra" : "Conta a pagar" : null,
                Supplier: IsRental ? item.SupplierName : null, CashAccountId: item.Movement.CashAccountId)))
            .Concat(entries.Select(EntryLine)).Concat(counter.Item2).OrderBy(row => row.Day).ThenBy(row => row.Created).ThenBy(row => row.Id).ToArray();
        var balance = opening;
        for (var i = 0; i < lines.Length; i++)
        {
            balance += lines[i].Amount;
            lines[i] = lines[i] with { Balance = balance, CashAccount = accountNames?.GetValueOrDefault(lines[i].CashAccountId.GetValueOrDefault()) };
        }
        return new(start, end, opening, balance, TotalIn(lines), TotalOut(lines), lines, accountName);
    }

    internal async Task<decimal> WaterReceiptsThroughAsync(DateOnly through, CancellationToken ct)
    {
        if (!IsWater) throw new MissingRecord();
        Require();
        var receipts = await Local(db.WorkshopReceiptPayments).AsNoTracking().Where(row => row.ReceivedOn <= through)
            .SumAsync(row => (decimal?)row.Amount, ct) ?? 0;
        return receipts + await WaterCounterBalanceBeforeAsync(WaterImmediateSales(), through.AddDays(1), ct);
    }

    private IQueryable<WaterCounterSale> WaterImmediateSales() =>
        Local(db.WaterCounterSales).AsNoTracking().Where(row => row.ReceivableId == null);

    private static async Task<decimal> WaterCounterBalanceBeforeAsync(IQueryable<WaterCounterSale> rows, DateOnly before, CancellationToken ct) =>
        (await rows.Where(row => row.Day < before).SumAsync(row => (decimal?)row.Total, ct) ?? 0)
        - (await rows.Where(row => row.CancelDay < before).SumAsync(row => (decimal?)row.Total, ct) ?? 0);

    private async Task<(decimal Opening, WorkshopCashLine[] Lines)> CounterJournalAsync(DateOnly start, DateOnly end, CancellationToken ct)
    {
        var rows = WaterImmediateSales();
        var opening = await WaterCounterBalanceBeforeAsync(rows, start, ct);
        var entries = await rows.Where(row => (row.Day >= start && row.Day <= end) || (row.CancelDay >= start && row.CancelDay <= end)).ToListAsync(ct);
        var sales = entries.Where(row => row.Day >= start && row.Day <= end).Select(row => CounterLine(row, false));
        var refunds = entries.Where(row => row.CancelDay >= start && row.CancelDay <= end).Select(row => CounterLine(row, true));
        return (opening, sales.Concat(refunds).ToArray());
    }

    private static WorkshopCashLine CounterLine(WaterCounterSale row, bool refund) => new(refund ? row.ReturnMovementId!.Value : row.Id,
        row.Id, WaterCounterSales.Code(row.SequenceNumber), refund ? row.CancelDay!.Value : row.Day, refund ? row.Cancelled!.Value : row.Posted,
        refund ? CounterRefund : CounterPayment, row.ProductName, refund ? row.CancelReason : "", row.Method,
        refund ? row.CancelActor : row.Actor, null, refund ? -row.Total : row.Total);

    private IQueryable<WorkshopCounterSale> PostedWorkshopSales() =>
        Local(db.WorkshopCounterSales).AsNoTracking().Where(row => row.Posted != null);

    private async Task<(decimal Opening, WorkshopCashLine[] Lines)> WorkshopCounterJournalAsync(DateOnly start, DateOnly end, CancellationToken ct)
    {
        var rows = PostedWorkshopSales();
        var opening = (await rows.Where(row => row.SaleDay < start).SumAsync(row => (decimal?)row.Total, ct) ?? 0)
            - (await rows.Where(row => row.RefundDay < start).SumAsync(row => (decimal?)row.Total, ct) ?? 0);
        var entries = await rows.Where(row => (row.SaleDay >= start && row.SaleDay <= end) || (row.RefundDay >= start && row.RefundDay <= end)).ToListAsync(ct);
        var sales = entries.Where(row => row.SaleDay >= start && row.SaleDay <= end).Select(row => WorkshopCounterLine(row, false));
        var refunds = entries.Where(row => row.RefundDay >= start && row.RefundDay <= end).Select(row => WorkshopCounterLine(row, true));
        return (opening, sales.Concat(refunds).ToArray());
    }

    private static WorkshopCashLine WorkshopCounterLine(WorkshopCounterSale row, bool refund) => new(row.Id, row.Id,
        WorkshopCounter.Code(row.SequenceNumber), refund ? row.RefundDay!.Value : row.SaleDay!.Value, refund ? row.Cancelled!.Value : row.Posted!.Value,
        refund ? CounterRefund : CounterPayment, row.Client, refund ? row.CancelReason : row.Reference, row.Method,
        refund ? row.CancelActor : row.Cashier, null, refund ? -row.Total : row.Total);

    private static decimal TotalIn(IEnumerable<WorkshopCashLine> lines) => lines.Where(row => row.Amount > 0).Sum(row => row.Amount);
    private static decimal TotalOut(IEnumerable<WorkshopCashLine> lines) => -lines.Where(row => row.Amount < 0).Sum(row => row.Amount);

    private WorkshopCashLine EntryLine(WorkshopCashEntry row) => new(row.Id, row.Id, RecordCode.Format(row.SequenceNumber, EntryPrefix),
        row.Day, row.CreatedAt, row.Kind, row.Description, row.Reference, "", row.Author, null, row.Kind == EntryIn ? row.Amount : -row.Amount,
        Category: row.Category ?? (IsRental ? DefaultRentalCategory(row.Kind) : null), Supplier: row.SupplierName, CashAccountId: row.CashAccountId,
        FinancialCategoryId: row.FinancialCategoryId);

    public async Task<IReadOnlyList<WorkshopCashLine>> CancelledAsync(DateOnly from, DateOnly to, CancellationToken ct, Guid? cashAccount = null,
        string? category = null)
    {
        Require();
        var (categoryId, _) = await ReadCategoryFilterAsync(category, ct);
        var rows = Local(db.WorkshopCashEntries).AsNoTracking().Where(row => row.CancelledAt != null && row.Day >= from && row.Day <= to);
        if (IsRental && cashAccount.HasValue)
        {
            var id = RentalCashAccounts.Normalize(cashAccount);
            rows = rows.Where(row => row.CashAccountId == id);
        }
        if (!string.IsNullOrEmpty(category)) rows = CategoryEntries(rows, category, categoryId);
        return (await rows
            .OrderByDescending(row => row.Day).ThenByDescending(row => row.SequenceNumber).Take(100).ToListAsync(ct)).Select(EntryLine).ToArray();
    }

    public async Task<WorkshopCashEntryDetail> EntryAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Local(db.WorkshopCashEntries).AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var closed = await LatestAsync(ct) >= MonthOf(row.Day);
        await AuditAsync(id, "oficina.caixa_lancamento_consultar", ct);
        var line = EntryLine(row);
        if (IsRental) line = line with { CashAccount = await RentalCashAccounts.NameAsync(db, Company, Branch, row.CashAccountId, false, ct) };
        return new(line, row.Version, row.CancelledAt.HasValue, row.CancelReason, closed, row.SupplierId);
    }

    public async Task<Guid> SaveAsync(Guid? id, WorkshopCashInput input, CancellationToken ct)
    {
        Require(manage: true);
        var preview = EntryValues(input);
        var identity = new { input.Day, input.Kind, preview.Description, preview.Reference, Amount = input.Amount.ToString("0.00", CultureInfo.InvariantCulture) };
        var account = IsRental ? RentalCashAccounts.Normalize(input.CashAccountId) : null;
        var submission = Hash(!IsRental ? JsonSerializer.Serialize(identity) : input.FinancialCategoryId.HasValue
            ? JsonSerializer.Serialize(new { identity, input.FinancialCategoryId, input.SupplierId, CashAccountId = account })
            : account.HasValue ? JsonSerializer.Serialize(new { identity, preview.Category, input.SupplierId, CashAccountId = account })
            : JsonSerializer.Serialize(new { identity, preview.Category, input.SupplierId }));
        await LockAsync(ct);
        var row = await Local(db.WorkshopCashEntries).SingleOrDefaultAsync(item => item.Id == (id ?? input.Operation), ct);
        if (!id.HasValue && row is not null)
        {
            if (row.AuthorId == access.User.Id && row.Submission == submission) return row.Id;
            throw new ConcurrentEdit("Identificador já utilizado em outro lançamento.");
        }
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is not null) await CheckEditableAsync(row, input.Version, ct);
        await RequireOpenDayAsync(db, Company, Branch, input.Day, ct);
        var category = preview.Category;
        string? supplierName = null;
        if (IsRental)
        {
            var previousAccount = row?.CashAccountId;
            if (!input.CashAccountId.HasValue) account = previousAccount;
            await RentalCashAccounts.NameAsync(db, Company, Branch, account, account != previousAccount, ct);
            supplierName = await CashSupplierAsync(input.SupplierId, row?.SupplierId, ct);
            category = await ManagedEntryCategoryAsync(input, row?.FinancialCategoryId, row?.Category, ct) ?? category;
        }
        if (row is null)
        {
            row = new() { Id = input.Operation, CompanyId = Company, BranchId = Branch, AuthorId = access.User.Id, Author = access.User.Name,
                CreatedAt = DateTimeOffset.UtcNow, Submission = submission };
            db.WorkshopCashEntries.Add(row);
        }
        else row.Version++;
        if (IsRental)
        {
            row.CashAccountId = account;
            row.SupplierName = supplierName;
            row.SupplierId = input.SupplierId;
            row.Category = category;
            row.FinancialCategoryId = input.FinancialCategoryId;
        }
        row.Day = input.Day;
        row.Kind = input.Kind!;
        row.Amount = input.Amount;
        row.Description = preview.Description;
        row.Reference = preview.Reference;
        await AuditAsync(row.Id, id.HasValue ? "oficina.caixa_editar" : "oficina.caixa_criar", ct);
        return row.Id;
    }

    public async Task<WorkshopCashEntryPreview> PreviewEntryAsync(Guid? id, WorkshopCashInput input, CancellationToken ct)
    {
        Require(manage: true);
        var preview = EntryValues(input);
        await LockAsync(ct);
        Guid? supplier = null;
        Guid? previousAccount = null;
        WorkshopCashEntry? previous = null;
        if (id.HasValue)
        {
            previous = await Local(db.WorkshopCashEntries).AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
            await CheckEditableAsync(previous, input.Version, ct);
            supplier = previous.SupplierId;
            previousAccount = previous.CashAccountId;
        }
        await RequireOpenDayAsync(db, Company, Branch, input.Day, ct);
        if (!IsRental) return preview;
        var account = RentalCashAccounts.Normalize(input.CashAccountId ?? previousAccount);
        return preview with
        {
            Supplier = await CashSupplierAsync(input.SupplierId, supplier, ct),
            CashAccount = await RentalCashAccounts.NameAsync(db, Company, Branch, account, account != previousAccount, ct),
            Category = await ManagedEntryCategoryAsync(input, previous?.FinancialCategoryId, previous?.Category, ct) ?? preview.Category
        };
    }

    private WorkshopCashEntryPreview EntryValues(WorkshopCashInput input)
    {
        if (input.Operation == Guid.Empty || !EntryKinds.Contains(input.Kind ?? "") || input.Day.Year < 1000 || input.Day > WorkshopPayables.Today
            || input.Amount is <= 0 or > 999_999_999_999m || input.Amount != decimal.Round(input.Amount, 2))
            throw new InvalidData("Informe a data até hoje, o tipo de movimento e um valor positivo com até duas casas decimais.");
        var category = EntryCategory(input);
        return new(input.Day, input.Kind!, CompanyService.Text(input.Description, "Descrição", 250),
            CompanyService.Text(input.Reference, "Referência", 150, false), input.Kind == EntryIn ? input.Amount : -input.Amount, category);
    }

    private async Task CheckEditableAsync(WorkshopCashEntry row, int version, CancellationToken ct)
    {
        Check(row, version);
        if (row.CancelledAt.HasValue) throw new InvalidData("Restaure o lançamento antes da edição.");
        await RequireOpenDayAsync(db, Company, Branch, row.Day, ct);
    }

    public async Task CancelAsync(Guid id, int version, bool cancel, string? reason, CancellationToken ct)
    {
        Require(manage: true);
        var note = cancel ? CompanyService.Text(reason, "Motivo do cancelamento", 350) : null;
        await LockAsync(ct);
        var row = await Local(db.WorkshopCashEntries).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        Check(row, version);
        if (row.CancelledAt.HasValue == cancel) return;
        await RequireOpenDayAsync(db, Company, Branch, row.Day, ct);
        row.CancelledAt = cancel ? DateTimeOffset.UtcNow : null;
        if (cancel) row.CancelReason = note;
        row.Version++;
        await AuditAsync(id, cancel ? "oficina.caixa_cancelar" : "oficina.caixa_restaurar", ct);
    }

    public async Task<IReadOnlyList<WorkshopClosingInfo>> ClosingsAsync(int year, CancellationToken ct)
    {
        Require();
        if (year is < 1000 or > 9998) throw new InvalidData("Informe um ano válido para consultar os fechamentos.");
        var from = new DateOnly(year, 1, 1);
        var until = from.AddYears(1);
        var closings = await Local(db.WorkshopCashClosings).AsNoTracking().Where(row => row.Month >= from && row.Month < until)
            .OrderByDescending(row => row.Month).ThenByDescending(row => row.Revision)
            .Select(row => new { row.Id, row.SequenceNumber, row.Month, row.Revision, row.ClosedAt, row.Author,
                row.CompanyName, row.BranchName, row.ReopenedAt, row.ReopenedBy, row.ReopenReason }).ToListAsync(ct);
        await AuditAsync(Guid.Empty, "oficina.fechamentos_consultar", ct);
        return closings.Select(row => new WorkshopClosingInfo(row.Id, RecordCode.Format(row.SequenceNumber, ClosingPrefix), row.Month, row.Revision,
            row.ClosedAt, row.Author, row.CompanyName, row.BranchName, row.ReopenedAt, row.ReopenedBy, row.ReopenReason)).ToArray();
    }

    public async Task<WorkshopClosingPreview> PreviewAsync(DateOnly month, CancellationToken ct)
    {
        Require(manage: true);
        await LockAsync(ct);
        await CheckMonthAsync(month, ct);
        var report = await JournalAsync(month, month.AddMonths(1).AddDays(-1), ct);
        await AuditAsync(Guid.Empty, "oficina.fechamento_prever", ct);
        return new(month, report, Hash(JsonSerializer.Serialize(report)));
    }

    public async Task<Guid> CloseAsync(DateOnly month, Guid operation, string? fingerprint, CancellationToken ct)
    {
        Require(manage: true);
        if (operation == Guid.Empty || fingerprint?.Length != 64) throw new InvalidData("Gere a prévia do fechamento antes de confirmar.");
        await LockAsync(ct);
        var closings = Local(db.WorkshopCashClosings);
        var replay = await closings.SingleOrDefaultAsync(row => row.Id == operation, ct);
        if (replay is not null)
        {
            if (replay.AuthorId == access.User.Id && replay.Month == month && replay.Fingerprint == fingerprint) return replay.Id;
            throw new ConcurrentEdit("Identificador já utilizado em outro fechamento.");
        }
        await CheckMonthAsync(month, ct);
        var report = await JournalAsync(month, month.AddMonths(1).AddDays(-1), ct);
        var snapshot = JsonSerializer.Serialize(report);
        if (Hash(snapshot) != fingerprint) throw new ConcurrentEdit("Os movimentos mudaram. Gere uma nova prévia antes de fechar.");
        var revision = (await closings.Where(row => row.Month == month).MaxAsync(row => (int?)row.Revision, ct) ?? 0) + 1;
        db.WorkshopCashClosings.Add(new WorkshopCashClosing { Id = operation, CompanyId = Company, BranchId = Branch, AuthorId = access.User.Id,
            Month = month, Revision = revision, ClosedAt = DateTimeOffset.UtcNow, Author = access.User.Name, CompanyName = access.Unit.Company,
            BranchName = access.Unit.Branch, Fingerprint = fingerprint, Snapshot = snapshot,
            WaterBrandVersion = IsWater ? await WaterDocumentBrand.CurrentVersionAsync(db, Company, ct) : null });
        await AuditAsync(operation, "oficina.fechamento_confirmar", ct);
        return operation;
    }

    private async Task CheckMonthAsync(DateOnly month, CancellationToken ct)
    {
        if (month.Year < 1000 || month.Day != 1 || month >= ThisMonth)
            throw new InvalidData("Escolha uma competência mensal encerrada no calendário.");
        if (await LatestAsync(ct) is { } latest && latest.AddMonths(1) != month)
            throw new InvalidData("Feche a competência imediatamente seguinte à última que permanece fechada.");
    }

    public async Task<WorkshopClosingDetail> ClosingAsync(Guid id, bool export, CancellationToken ct)
    {
        Require();
        var row = await Local(db.WorkshopCashClosings).AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var report = JsonSerializer.Deserialize<WorkshopCashReport>(row.Snapshot) ?? throw new InvalidOperationException("Fechamento sem relatório.");
        var canReopen = MayManage && row.ReopenedAt is null && row.Month == await LatestAsync(ct);
        await AuditAsync(id, export ? "oficina.fechamento_exportar" : "oficina.fechamento_consultar", ct);
        return new(new(row.Id, RecordCode.Format(row.SequenceNumber, ClosingPrefix), row.Month, row.Revision, row.ClosedAt, row.Author,
            row.CompanyName, row.BranchName, row.ReopenedAt, row.ReopenedBy, row.ReopenReason, row.WaterBrandVersion), report, canReopen);
    }

    public async Task ReopenAsync(Guid id, string? reason, CancellationToken ct)
    {
        Require(manage: true);
        var note = CompanyService.Text(reason, "Motivo da reabertura", 350);
        await LockAsync(ct);
        var row = await Local(db.WorkshopCashClosings).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.ReopenedAt is not null || row.Month != await LatestAsync(ct))
            throw new ConcurrentEdit("Somente o último fechamento ativo pode ser reaberto.");
        row.ReopenedAt = DateTimeOffset.UtcNow;
        row.ReopenedBy = access.User.Name;
        row.ReopenReason = note;
        await AuditAsync(id, "oficina.fechamento_reabrir", ct);
    }

    private static void Check(WorkshopCashEntry row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
    }

    private async Task AuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
