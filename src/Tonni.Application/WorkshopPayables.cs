using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PayablePartInput(DateOnly DueOn, decimal Amount);
public sealed record PayableInput(Guid SupplierId, Guid? PurchaseId, string? Description, string? Reference, DateOnly IssuedOn,
    IReadOnlyList<PayablePartInput>? Parts, int Version = 0, Guid? Operation = null, string? DreLine = null, string? ExpenseCategory = null);
public sealed record PayablePaymentInput(Guid Operation, int Version, DateOnly PaidOn, decimal Amount, string? Method, string? Reference, Guid? CashAccountId = null);
public sealed record PayableReversalInput(Guid Operation, int Version, string? Reason);
public sealed record PayableOperation(Guid Id, bool Repeated);
public sealed record PayableSource(Guid Id, string Number, Guid SupplierId, string Supplier, DateOnly IssuedOn, decimal Amount, Guid? ExistingPayableId,
    DateOnly? DueOn = null);
public sealed record PayableHeader(Guid Id, string Number, Guid SupplierId, string Supplier, Guid? PurchaseId, string? PurchaseNumber,
    string Description, string Reference, DateOnly IssuedOn, decimal Total, int Version, bool ActivityRecorded, bool Cancelled, string? CancelReason,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DreLine = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ExpenseCategory = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ExpensePlanId = null);
public sealed record PayablePartRow(int Number, DateOnly DueOn, decimal Amount, decimal Paid, decimal Balance, string Status);
public sealed record PayablePaymentRow(Guid Id, int Number, DateOnly PaidOn, DateTimeOffset Created, decimal Amount, string Method,
    string Reference, string Actor, Guid? ReversesId, bool Reversed, Guid? CashAccountId = null, string? CashAccount = null);
public sealed record PayableDetail(PayableHeader Header, IReadOnlyList<PayablePartRow> Parts, IReadOnlyList<PayablePaymentRow> Payments);
public sealed record PayableListRow(PayableHeader Header, PayablePartRow Part, int Parts, DateOnly? LastPayment, string? Method);

public sealed class WorkshopPayables(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Prefix = "PG";
    public const string Open = "A pagar";
    public const string Partial = "Parcial";
    public const string Overdue = "Vencida";
    public const string Settled = "Quitada";
    public const string Cancelled = "Cancelada";
    public const int MaximumParts = 24;
    public static IReadOnlyList<string> Statuses { get; } = [Open, Partial, Overdue, Settled, Cancelled];
    public static IReadOnlyList<string> Methods { get; } = ["Pix", "Boleto", "Transferência", "Dinheiro", "Cartão", "Outro"];
    public static DateOnly Today => DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)).DateTime);
    public bool MayManage => access.Unit.Administrator && access.Unit.Can(Permission.Finance);
    public bool CanVisitPurchase => access.Unit.Can(Permission.Operations) && (!IsRental || access.RentalModuleEnabled(RentalModules.Purchasing));
    public bool IsWorkshop => product.Slug == "extintores";
    public bool IsWater => product.Slug == "agua-e-gas";
    public bool IsRental => product.Slug == "locacao";
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    public void Require(bool manage = false)
    {
        if (product.Slug is not ("extintores" or "agua-e-gas" or "locacao")) throw new MissingRecord();
        access.Require(Permission.Finance);
        if (manage) access.RequireAdmin();
    }

    private IQueryable<WorkshopPayable> Titles => db.WorkshopPayables.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<WorkshopPayablePart> Parts => db.WorkshopPayableParts.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<WorkshopPayablePayment> Payments => db.WorkshopPayablePayments.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<WorkshopPurchase> Purchases => db.WorkshopPurchases.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<WaterPurchase> WaterPurchases => db.WaterPurchases.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<WaterSupplier> WaterSuppliers => db.WaterSuppliers.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private async Task<Dictionary<Guid, ushort>> PurchaseNumbersAsync(Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        if (IsRental) return await db.RentalPurchases.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch
            && ids.Contains(row.Id)).Select(row => new { row.Id, row.SequenceNumber }).ToDictionaryAsync(row => row.Id, row => row.SequenceNumber, ct);
        return IsWater ? await WaterPurchases.Where(row => ids.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.SequenceNumber, ct)
            : await Purchases.Where(row => ids.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.SequenceNumber, ct);
    }

    public async Task<IReadOnlyList<WorkshopSupplierOption>> SuppliersAsync(CancellationToken ct)
    {
        Require(manage: true);
        return IsWater
            ? await WaterSuppliers.Where(row => row.Active).OrderBy(row => row.Name).ThenBy(row => row.Id)
                .Select(row => new WorkshopSupplierOption(row.Id, row.Name)).ToListAsync(ct)
            : await db.WorkshopSuppliers.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch && row.Active)
                .OrderBy(row => row.Name).ThenBy(row => row.Id).Select(row => new WorkshopSupplierOption(row.Id, row.Name)).ToListAsync(ct);
    }

    public async Task<Guid?> FindPurchasePayableAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Titles.Where(row => row.PurchaseId == id).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
    }

    public async Task<PayableSource> PurchaseSourceAsync(Guid id, CancellationToken ct)
    {
        Require(manage: true);
        var source = await ReadPurchaseAsync(id, false, ct);
        return source with { ExistingPayableId = await FindPurchasePayableAsync(id, ct) };
    }

    private async Task<PayableSource> ReadPurchaseAsync(Guid id, bool locked, CancellationToken ct)
    {
        if (IsRental)
        {
            access.Require(Permission.Operations);
            var source = await db.RentalPurchases.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == Company && row.BranchId == Branch
                && row.Id == id, ct) ?? throw new MissingRecord();
            if (!RentalPurchasing.MayBill(source.Status, source.ReceivedTotal) || source.LastReceivedOn is not DateOnly day)
                throw new InvalidData("Conclua o recebimento da compra antes de criar a conta a pagar.");
            return new(source.Id, RecordCode.Format(source.SequenceNumber, RentalPurchasing.Prefix), source.SupplierId, source.Supplier, day,
                source.ReceivedTotal, null, source.DueOn);
        }
        if (IsWater)
        {
            var purchase = await WaterPurchases.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
            if (purchase.Received is not DateOnly received || purchase.Value is not > 0)
                throw new InvalidData("Use uma compra recebida com valor positivo para lançar a conta a pagar.");
            return new(purchase.Id, RecordCode.Format(purchase.SequenceNumber, WaterPurchasing.Prefix), purchase.SupplierId,
                purchase.SupplierName, received, purchase.Value.Value, null);
        }
        var row = locked ? await DbScope.WorkshopPurchaseForUpdateAsync(db, Company, Branch, id, ct)
            : await Purchases.SingleOrDefaultAsync(purchase => purchase.Id == id, ct);
        if (row is null) throw new MissingRecord();
        return new(row.Id, RecordCode.Format(row.SequenceNumber, WorkshopPurchasing.Prefix), row.SupplierId, row.SupplierName,
            row.OrderedOn, PurchaseAmount(row), null);
    }

    public async Task<IReadOnlyList<PayableListRow>> ListAsync(string? search, string? status, DateOnly? from, DateOnly? to,
        int page, int size, bool export, CancellationToken ct, bool lookAhead = false)
    {
        Require();
        if (!string.IsNullOrWhiteSpace(status) && !Statuses.Contains(status) || to < from)
            throw new InvalidData("Confira a situação e o período de vencimento.");
        var today = Today;
        var query = Schedule(search, from, to);
        query = status switch
        {
            Open => query.Where(row => row.Title.CancelledAt == null && row.Part.Paid == 0 && row.Part.DueOn >= today),
            Partial => query.Where(row => row.Title.CancelledAt == null && row.Part.Paid > 0 && row.Part.Paid < row.Part.Amount && row.Part.DueOn >= today),
            Overdue => query.Where(row => row.Title.CancelledAt == null && row.Part.Paid < row.Part.Amount && row.Part.DueOn < today),
            Settled => query.Where(row => row.Title.CancelledAt == null && row.Part.Paid >= row.Part.Amount),
            Cancelled => query.Where(row => row.Title.CancelledAt != null),
            _ => query
        };
        var limit = export ? 10001 : Math.Clamp(size, 1, 100);
        var offset = export ? 0 : (Math.Clamp(page, 1, 10000) - 1) * limit;
        var activePayments = Payments.Where(entry => entry.Amount > 0 && !Payments.Any(reversal => reversal.ReversesId == entry.Id))
            .OrderByDescending(entry => entry.PaidOn).ThenByDescending(entry => entry.Created).ThenByDescending(entry => entry.Id);
        var rows = await query.OrderBy(row => row.Part.DueOn).ThenBy(row => row.Title.SequenceNumber).ThenBy(row => row.Part.Number)
            .Skip(offset).Take(limit + (!export && lookAhead ? 1 : 0))
            .Select(row => new
            {
                row.Title, row.Part, TotalParts = Parts.Count(part => part.PayableId == row.Title.Id),
                LastPayment = activePayments.Where(entry => entry.PayableId == row.Title.Id && entry.Number == row.Part.Number)
                    .Select(entry => (DateOnly?)entry.PaidOn).FirstOrDefault(),
                Method = activePayments.Where(entry => entry.PayableId == row.Title.Id && entry.Number == row.Part.Number)
                    .Select(entry => entry.Method).FirstOrDefault()
            }).ToListAsync(ct);
        if (export && rows.Count > 10000) throw new InvalidData("Reduza os filtros para exportar até 10.000 parcelas.");
        var purchaseNumbers = await PurchaseNumbersAsync(rows.Select(row => row.Title.PurchaseId).OfType<Guid>().Distinct().ToArray(), ct);
        audit.Log(Guid.Empty, export ? "oficina.contas_pagar_exportar" : "oficina.contas_pagar_consultar");
        await db.SaveChangesAsync(ct);
        return rows.Select(row => new PayableListRow(Header(row.Title,
                row.Title.PurchaseId is Guid id && purchaseNumbers.TryGetValue(id, out var number) ? number : null),
            Part(row.Part, row.Title.CancelledAt.HasValue, today), row.TotalParts, row.LastPayment, row.Method)).ToArray();
    }

    private sealed class PayableScheduleRow
    {
        public required WorkshopPayablePart Part { get; init; }
        public required WorkshopPayable Title { get; init; }
    }

    private IQueryable<PayableScheduleRow> Schedule(string? search, DateOnly? from, DateOnly? to)
    {
        var text = CompanyService.Text(search, "Busca", 150, false);
        var titles = Titles;
        if (text.Length > 0)
        {
            var number = RecordCode.Parse(text, Prefix).GetValueOrDefault();
            titles = titles.Where(row => row.SequenceNumber == number || row.SupplierName.Contains(text)
                || row.Description.Contains(text) || row.Reference.Contains(text));
        }
        var query = from part in Parts
                    join title in titles on part.PayableId equals title.Id
                    select new PayableScheduleRow { Part = part, Title = title };
        if (from.HasValue) query = query.Where(row => row.Part.DueOn >= from);
        if (to.HasValue) query = query.Where(row => row.Part.DueOn <= to);
        return query;
    }

    internal IQueryable<WaterOpenPart> WaterOpenParts(string? search, DateOnly? from, DateOnly? to)
    {
        if (!IsWater) throw new MissingRecord();
        Require();
        return Schedule(search, from, to).Where(row => row.Title.CancelledAt == null && row.Part.Paid < row.Part.Amount)
            .Select(row => new WaterOpenPart
            {
                Id = row.Title.Id, Number = row.Title.SequenceNumber, Part = row.Part.Number, Counterparty = row.Title.SupplierName,
                Description = row.Title.Description, Due = row.Part.DueOn, Amount = row.Part.Amount, Settled = row.Part.Paid
            });
    }

    public async Task<PayableDetail> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        var title = await Titles.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        ushort? purchase = null;
        if (title.PurchaseId is Guid source && (await PurchaseNumbersAsync([source], ct)).TryGetValue(source, out var number)) purchase = number;
        var parts = await Parts.Where(row => row.PayableId == id).OrderBy(row => row.Number).ToListAsync(ct);
        var paymentRows = await (from payment in Payments
            where payment.PayableId == id
            join actor in db.Accounts.AsNoTracking() on payment.ActorId equals actor.Id
            orderby payment.Created descending, payment.Id
            select new { Payment = payment, Actor = actor.Name }).ToListAsync(ct);
        var reversed = paymentRows.Select(row => row.Payment.ReversesId).OfType<Guid>().ToHashSet();
        var accounts = IsRental && paymentRows.Count > 0
            ? (await RentalCashAccounts.ChoicesAsync(db, Company, Branch, true, ct)).ToDictionary(row => row.Id, row => row.Name) : null;
        var history = paymentRows.Select(row => new PayablePaymentRow(row.Payment.Id, row.Payment.Number, row.Payment.PaidOn, row.Payment.Created,
            row.Payment.Amount, row.Payment.Method, row.Payment.Reference, row.Actor, row.Payment.ReversesId, reversed.Contains(row.Payment.Id),
            row.Payment.CashAccountId, accounts?.GetValueOrDefault(row.Payment.CashAccountId.GetValueOrDefault()))).ToArray();
        audit.Log(id, "oficina.conta_pagar_consultar");
        await db.SaveChangesAsync(ct);
        return new(Header(title, purchase), parts.Select(row => Part(row, title.CancelledAt.HasValue, Today)).ToArray(), history);
    }

    public Task<Guid> SaveAsync(Guid? id, PayableInput input, CancellationToken ct) => SaveCoreAsync(id, input, null, ct);

    internal Task<Guid> IssueExpenseAsync(WorkshopExpensePlan plan, DateOnly due, CancellationToken ct) =>
        SaveCoreAsync(null, new(plan.SupplierId, null, plan.Description, plan.Reference, due, [new(due, plan.Amount)],
            ExpenseCategory: plan.Category), plan, ct);

    private async Task<Guid> SaveCoreAsync(Guid? id, PayableInput input, WorkshopExpensePlan? plan, CancellationToken ct)
    {
        Require(manage: true);
        var description = CompanyService.Text(input.Description, "Descrição", 250);
        var reference = CompanyService.Text(input.Reference, "Referência", 150, false);
        var parts = ValidateParts(input);
        var total = parts.Sum(row => row.Amount);
        if (total > 999_999_999m) throw new InvalidData("O total da conta supera o limite de registro.");
        if (plan is null) await LockAsync(ct);
        else if (!IsWorkshop || plan.CompanyId != Company || plan.BranchId != Branch) throw new AccessDenied();
        var title = id.HasValue ? await LoadAsync(id.Value, ct) : new WorkshopPayable { CompanyId = Company, BranchId = Branch };
        var expenseCategory = title.ExpenseCategory;
        if (input.ExpenseCategory is not null)
        {
            if (!IsWorkshop || input.PurchaseId.HasValue) throw new InvalidData("A categoria de despesa é usada nos lançamentos avulsos de Extintores.");
            var category = CompanyService.Text(input.ExpenseCategory, "Categoria de despesa", 80, false);
            expenseCategory = category.Length == 0 ? null : plan is not null ? category
                : await WorkshopAuxiliaries.ResolveNameAsync(db, access, WorkshopAuxiliaries.ExpenseCategories, category, title.ExpenseCategory, false, ct);
        }
        if (plan is not null)
        {
            title.ExpensePlanId = plan.Id;
            title.ExpenseDueOn = parts[0].DueOn;
        }
        var dreLine = RentalDreLines.Normalize(input.DreLine ?? title.DreLine, income: false);
        if (dreLine is not null && !IsRental)
            throw new InvalidData("A classificação do DRE está disponível nas contas de Locação.");
        if (IsRental && id is null)
        {
            if (input.Operation is not Guid operation || operation == Guid.Empty)
                throw new InvalidData("Identifique o cadastro da conta a pagar.");
            if (await Titles.SingleOrDefaultAsync(row => row.Id == operation, ct) is { } existing)
            {
                var saved = await Parts.Where(row => row.PayableId == operation).OrderBy(row => row.Number)
                    .Select(row => new PayablePartInput(row.DueOn, row.Amount)).ToArrayAsync(ct);
                if (existing.SupplierId != input.SupplierId || existing.PurchaseId != input.PurchaseId || existing.Description != description
                    || existing.Reference != reference || existing.IssuedOn != input.IssuedOn || existing.DreLine != dreLine || !saved.SequenceEqual(parts))
                    throw new ConcurrentEdit("Identificador já usado em outra conta a pagar.");
                return operation;
            }
            title.Id = operation;
        }
        if (id.HasValue)
        {
            Check(title, input.Version);
            if (title.ActivityRecorded) throw new InvalidData("A conta já tem pagamentos registrados. Consulte o histórico da parcela.");
            if (title.ExpensePlanId.HasValue) throw new InvalidData("Atualize o plano de despesa para alterar os próximos lançamentos.");
            if (title.PurchaseId != input.PurchaseId) throw new InvalidData("O vínculo com a compra é definido no cadastro.");
        }

        if (input.PurchaseId is Guid key)
        {
            var purchase = await ReadPurchaseAsync(key, true, ct);
            if (total != purchase.Amount || input.SupplierId != purchase.SupplierId || input.IssuedOn < purchase.IssuedOn)
                throw new InvalidData(IsRental ? "Use o fornecedor da compra, a data do recebimento ou posterior e o valor dos itens realmente recebidos."
                    : IsWater ? "Use o fornecedor, a data de recebimento ou posterior e o valor total da compra nas parcelas."
                    : "Use o fornecedor, a data da compra ou posterior e o valor total da compra nas parcelas.");
            if (await Titles.AnyAsync(row => row.PurchaseId == key && row.Id != title.Id, ct))
                throw new ConcurrentEdit("Já existe uma conta vinculada a esta compra.");
            title.SupplierId = purchase.SupplierId;
            title.SupplierName = purchase.Supplier;
            title.PurchaseId = purchase.Id;
        }
        else
        {
            title.SupplierName = plan is null ? await SupplierNameAsync(input.SupplierId, title.SupplierId, ct)
                : await WorkshopExpenseSupplierAsync(input.SupplierId, ct);
            title.SupplierId = input.SupplierId;
        }
        if (id.HasValue) title.Version++;
        else db.WorkshopPayables.Add(title);
        title.IssuedOn = input.IssuedOn;
        title.Description = description;
        title.Reference = reference;
        title.ExpenseCategory = expenseCategory;
        title.Total = total;
        var previousLine = title.DreLine;
        title.DreLine = dreLine;
        var previous = id.HasValue ? await LockedPartsAsync(title.Id, ct) : [];
        var byNumber = previous.ToDictionary(row => row.Number);
        for (var index = 0; index < parts.Length; index++)
        {
            var number = index + 1;
            if (!byNumber.Remove(number, out var row))
            {
                row = new WorkshopPayablePart { CompanyId = Company, BranchId = Branch, PayableId = title.Id, Number = number };
                db.WorkshopPayableParts.Add(row);
            }
            row.Amount = parts[index].Amount;
            row.DueOn = parts[index].DueOn;
        }
        db.WorkshopPayableParts.RemoveRange(byNumber.Values);
        audit.Log(title.Id, id.HasValue ? "oficina.conta_pagar_editar" : "oficina.conta_pagar_criar",
            detail: previousLine == dreLine ? null : $"{RentalDreLines.Label(previousLine)} → {RentalDreLines.Label(dreLine)}");
        await db.SaveChangesAsync(ct);
        return title.Id;
    }

    public async Task ClassifyDreAsync(Guid id, int version, string? line, CancellationToken ct)
    {
        if (!IsRental) throw new MissingRecord();
        Require(manage: true);
        if (line is null) throw new InvalidData("Selecione a classificação do DRE.");
        var selected = RentalDreLines.Normalize(line, income: false);
        await LockAsync(ct);
        var title = await LoadAsync(id, ct);
        Check(title, version);
        if (title.DreLine == selected) return;
        var previous = title.DreLine;
        title.DreLine = selected;
        title.Version++;
        audit.Log(id, "locacao.conta_pagar_classificar_dre",
            detail: $"{RentalDreLines.Label(previous)} → {RentalDreLines.Label(selected)}");
        await db.SaveChangesAsync(ct);
    }

    public async Task CancelAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        Require(manage: true);
        var note = CompanyService.Text(reason, "Motivo do cancelamento", 350);
        await LockAsync(ct);
        var title = await LoadAsync(id, ct);
        Check(title, version);
        if ((await LockedPartsAsync(id, ct)).Any(row => row.Paid > 0))
            throw new InvalidData("Registre o estorno dos pagamentos antes de cancelar a conta.");
        title.CancelledAt = DateTimeOffset.UtcNow;
        title.CancelReason = note;
        title.Version++;
        audit.Log(id, "oficina.conta_pagar_cancelar");
        await db.SaveChangesAsync(ct);
    }

    public async Task RestoreAsync(Guid id, int version, CancellationToken ct)
    {
        Require(manage: true);
        await LockAsync(ct);
        var title = await LoadAsync(id, ct);
        if (title.Version != version) throw new ConcurrentEdit();
        if (!title.CancelledAt.HasValue) throw new InvalidData("A conta já está ativa.");
        title.CancelledAt = null;
        title.Version++;
        audit.Log(id, "oficina.conta_pagar_restaurar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<PayableOperation> PayAsync(Guid id, int number, PayablePaymentInput input, CancellationToken ct)
    {
        Require(manage: true);
        if (input.Operation == Guid.Empty || input.Method is null || !Methods.Contains(input.Method))
            throw new InvalidData("Informe a forma e os dados do pagamento.");
        ValidateMoney(input.Amount);
        var reference = CompanyService.Text(input.Reference, "Comprovante ou referência", 150, false);
        var account = IsRental ? RentalCashAccounts.Normalize(input.CashAccountId) : null;
        await LockAsync(ct);
        var title = await LoadAsync(id, ct);
        if (await DbScope.WorkshopPaymentForShareAsync(db, Company, Branch, input.Operation, ct) is { } replay)
        {
            CheckReplay(replay, id, number, input.PaidOn, input.Amount, input.Method, reference, null, account);
            return new(replay.Id, true);
        }
        Check(title, input.Version);
        if (input.PaidOn < title.IssuedOn || input.PaidOn > Today)
            throw new InvalidData("A data do pagamento deve estar entre a emissão da conta e hoje.");
        var part = (await LockedPartsAsync(id, ct)).SingleOrDefault(row => row.Number == number) ?? throw new MissingRecord();
        if (input.Amount > part.Amount - part.Paid)
            throw new InvalidData("O pagamento supera o saldo da parcela.");
        if (IsRental) await RentalCashAccounts.NameAsync(db, Company, Branch, account, true, ct);
        return await RecordAsync(title, part, input.Operation, input.PaidOn, input.Amount, input.Method, reference, null, account, ct);
    }

    public async Task<PayableOperation> ReverseAsync(Guid id, Guid payment, PayableReversalInput input, CancellationToken ct)
    {
        Require(manage: true);
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique o registro do estorno.");
        var reason = CompanyService.Text(input.Reason, "Motivo do estorno", 350);
        await LockAsync(ct);
        var title = await LoadAsync(id, ct);
        var original = await DbScope.WorkshopPaymentForShareAsync(db, Company, Branch, payment, ct);
        if (original is null || original.PayableId != id || original.ReversesId.HasValue) throw new MissingRecord();
        if (await DbScope.WorkshopPaymentForShareAsync(db, Company, Branch, input.Operation, ct) is { } replay)
        {
            CheckReplay(replay, id, original.Number, replay.PaidOn, -original.Amount, original.Method, reason, original.Id, original.CashAccountId);
            return new(replay.Id, true);
        }
        Check(title, input.Version);
        if (await DbScope.WorkshopPaymentReversedAsync(db, Company, Branch, payment, ct))
            throw new ConcurrentEdit("Este pagamento já foi estornado.");
        var part = (await LockedPartsAsync(id, ct)).Single(row => row.Number == original.Number);
        return await RecordAsync(title, part, input.Operation, Today, -original.Amount, original.Method, reason, original.Id, original.CashAccountId, ct);
    }

    private async Task<PayableOperation> RecordAsync(WorkshopPayable title, WorkshopPayablePart part, Guid entry, DateOnly day, decimal amount,
        string method, string reference, Guid? original, Guid? account, CancellationToken ct)
    {
        await WorkshopCash.RequireOpenDayAsync(db, Company, Branch, day, ct);
        part.Paid += amount;
        title.ActivityRecorded = true;
        title.Version++;
        db.WorkshopPayablePayments.Add(new WorkshopPayablePayment { Id = entry, CompanyId = Company, BranchId = Branch,
            PayableId = title.Id, Number = part.Number, ActorId = access.User.Id, PaidOn = day, Created = DateTimeOffset.UtcNow,
            Amount = amount, Method = method, Reference = reference, ReversesId = original, CashAccountId = account });
        audit.Log(title.Id, original.HasValue ? "oficina.conta_pagar_estornar" : "oficina.conta_pagar_registrar");
        await db.SaveChangesAsync(ct);
        return new(entry, false);
    }

    private void CheckReplay(WorkshopPayablePayment row, Guid id, int number, DateOnly day, decimal amount, string method, string reference,
        Guid? original, Guid? account)
    {
        if (row.PayableId != id || row.Number != number || row.ActorId != access.User.Id || row.PaidOn != day || row.Amount != amount
            || row.Method != method || row.Reference != reference || row.ReversesId != original || row.CashAccountId != account)
            throw new ConcurrentEdit("Identificador de pagamento já utilizado.");
    }

    private PayableHeader Header(WorkshopPayable row, ushort? purchase) => new(row.Id, RecordCode.Format(row.SequenceNumber, Prefix), row.SupplierId,
        row.SupplierName, row.PurchaseId, purchase.HasValue
            ? RecordCode.Format(purchase.Value, IsRental ? RentalPurchasing.Prefix : IsWater ? WaterPurchasing.Prefix : WorkshopPurchasing.Prefix) : null, row.Description,
        row.Reference, row.IssuedOn, row.Total, row.Version, row.ActivityRecorded, row.CancelledAt.HasValue, row.CancelReason,
        IsRental ? row.DreLine ?? RentalDreLines.Unclassified : null, row.ExpenseCategory, row.ExpensePlanId);

    private static PayablePartRow Part(WorkshopPayablePart row, bool cancelled, DateOnly today) => new(row.Number, row.DueOn, row.Amount, row.Paid,
        cancelled ? 0 : row.Amount - row.Paid, cancelled ? Cancelled : row.Paid == row.Amount ? Settled : row.DueOn < today ? Overdue : row.Paid > 0 ? Partial : Open);

    internal async Task<string> WorkshopExpenseSupplierAsync(Guid id, CancellationToken ct) =>
        await db.WorkshopSuppliers.AsNoTracking().Where(row => row.Id == id && row.CompanyId == Company && row.BranchId == Branch && row.Active)
            .Select(row => row.Name).SingleOrDefaultAsync(ct) ?? throw new InvalidData("Selecione um fornecedor ativo da filial.");

    private async Task<string> SupplierNameAsync(Guid id, Guid existing, CancellationToken ct)
    {
        if (IsWater)
        {
            return await WaterSuppliers.Where(row => row.Id == id && (row.Active || row.Id == existing)).Select(row => row.Name).SingleOrDefaultAsync(ct)
                ?? throw new InvalidData("Selecione um fornecedor ativo da filial.");
        }
        var supplier = await DbScope.WorkshopSupplierForUpdateAsync(db, Company, Branch, id, ct);
        if (supplier is null || !supplier.Active && supplier.Id != existing) throw new InvalidData("Selecione um fornecedor ativo da filial.");
        return supplier.Name;
    }

    private static decimal PurchaseAmount(WorkshopPurchase row) =>
        row.Status == WorkshopPurchasing.Received && row.Total is > 0 ? row.Total.Value :
            throw new InvalidData("Para gerar a conta, conclua o recebimento da compra e informe um valor total positivo.");

    private static PayablePartInput[] ValidateParts(PayableInput input)
    {
        if (input.IssuedOn.Year < 1000 || input.IssuedOn > Today || input.Parts is not { Count: >= 1 and <= MaximumParts }
            || input.Parts.Any(row => row is null))
            throw new InvalidData($"Informe a data de emissão até hoje e entre 1 e {MaximumParts} parcelas.");
        var parts = input.Parts.OrderBy(row => row.DueOn).ToArray();
        foreach (var row in parts)
        {
            ValidateMoney(row.Amount);
            if (row.DueOn < input.IssuedOn) throw new InvalidData("O vencimento deve ser na data da emissão ou depois.");
        }
        return parts;
    }

    private static void ValidateMoney(decimal amount)
    {
        if (amount is <= 0 or > 999_999_999m || amount != decimal.Round(amount, 2))
            throw new InvalidData("Informe um valor positivo com até duas casas decimais.");
    }

    private static void Check(WorkshopPayable title, int version)
    {
        if (title.Version != version) throw new ConcurrentEdit();
        if (title.CancelledAt.HasValue) throw new InvalidData("A conta está cancelada.");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private async Task<WorkshopPayable> LoadAsync(Guid id, CancellationToken ct) =>
        await DbScope.WorkshopPayableForUpdateAsync(db, Company, Branch, id, ct) ?? throw new MissingRecord();

    private Task<List<WorkshopPayablePart>> LockedPartsAsync(Guid id, CancellationToken ct) =>
        DbScope.WorkshopPayablePartsForUpdateAsync(db, Company, Branch, id, ct);
}
