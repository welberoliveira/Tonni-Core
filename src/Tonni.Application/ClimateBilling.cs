using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateBillInput(Guid Operation, Guid? ClientId, Guid? ContractId, Guid? OrderId, string Kind,
    string Description, DateOnly DueOn, decimal Amount, int Version = 0, Guid? CategoryId = null, Guid? SupplierId = null, Guid? CostCenterId = null,
    string? Note = null, int Installments = 1, ClimateBillInitialPayment? InitialPayment = null);
public sealed record ClimatePaymentInput(Guid Operation, int Version, DateOnly Date, decimal Amount, string Method, string? Note, Guid? AccountId = null);
public sealed record ClimateBillRow(Guid Id, string Number, Guid? ClientId, string Client, Guid? ContractId, Guid? OrderId, Guid? EventId,
    DateOnly? Competence, string Kind, string Description, DateOnly IssuedOn, DateOnly DueOn, decimal Amount,
    decimal Settled, bool Automatic, string Status, string? CancelReason, bool Editable, int Version, Guid? RecurrenceId, string Category,
    Guid? CommissionCostId, Guid? ContractRenewalId, Guid? CategoryId, Guid? SupplierId, string SupplierName, Guid? CostCenterId, string CostCenterName, bool CanSetCostCenter,
    string? Note = null, int? InstallmentNumber = null, int? InstallmentCount = null)
{
    public decimal Balance => Amount - Settled;
    public string? InstallmentLabel => InstallmentNumber is int number ? $"Parcela {number} de {InstallmentCount}" : null;
    public string Origin => CommissionCostId.HasValue ? "comissao" : RecurrenceId.HasValue ? "recorrencia"
        : Category == ClimateBilling.ClosingCategory ? "fechamento" : OrderId.HasValue ? "ordem" : ContractId.HasValue ? "contrato" : "manual";
    public string OriginLabel => ClimateBilling.Origins[Origin];
}
public sealed record ClimatePaymentRow(Guid Id, string Number, DateOnly Date, DateTimeOffset Created, decimal Amount, string Method,
    string Note, string Actor, Guid? ReversesId, bool Reversed, Guid? AccountId, string Account);
public sealed record ClimateBillView(ClimateBillRow Bill, IReadOnlyList<ClimatePaymentRow> Payments, bool MaySettle, ClimateClosingView? Closing = null, IReadOnlyList<ClimateChoice>? Accounts = null, IReadOnlyList<ClimateCostCenterRow>? CenterChoices = null, IReadOnlyList<ClimateBillInstallment>? Installments = null);
public sealed record ClimateBillingStatus(DateOnly? Next, string State, DateTimeOffset? RetryAt, decimal? NextAmount);

public sealed partial class ClimateBilling(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Monthly = "Mensalidade";
    public const string Income = "Recebimento";
    public const string Expense = "Despesa";
    public const string Prefix = "MC";
    public const string MovementPrefix = "BX";
    public static IReadOnlyList<string> States { get; } = ["Em aberto", "Parcial", "Vencido", "Quitado", "Cancelado"];
    public static IReadOnlyList<string> Methods => WorkshopPayables.Methods;
    internal static DateOnly Today => ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
    public bool Manage => ClimatePermissions.CanManageFinance(access.Unit);
    public bool MayViewOrders => access.Unit.Administrator && access.Unit.Can(Permission.Operations);
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    public void Require(bool manager = false)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        access.Require(Permission.Finance);
        if (manager && !Manage) throw new AccessDenied();
    }

    private IQueryable<T> Scope<T>(IQueryable<T> query) where T : class, IBranchRecord =>
        query.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    public Task<IReadOnlyList<ClimateBillRow>> ListAsync(string? search, string? kind, string? status, Guid? contract, Guid? order,
        DateOnly? from, DateOnly? to, int page, bool export, CancellationToken ct, Guid? recurrence = null) =>
        ReadListAsync(new(search, kind, status, contract, order, recurrence, From: from, To: to, Page: page), export, ct);

    public async Task<ClimateBillView> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Scope(db.ClimateBills).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var payments = await Scope(db.ClimateSettlements).AsNoTracking().Where(row => row.BillId == id)
            .OrderByDescending(row => row.Created).ThenByDescending(row => row.SequenceNumber).ToListAsync(ct);
        var reversed = payments.Select(row => row.ReversesId).OfType<Guid>().ToHashSet();
        var accountIds = payments.Select(row => row.CashAccountId).OfType<Guid>().Distinct().ToArray();
        var accounts = await Scope(db.ClimateCashAccounts).AsNoTracking().Where(account => accountIds.Contains(account.Id))
            .ToDictionaryAsync(account => account.Id, account => account.Name, ct);
        var maySettle = row.CommissionCostId is not Guid commission || await new ClimateCosts(db, access, audit, product).MayPayCommissionAsync(commission, ct);
        audit.Log(id, "clima.financeiro_consultar");
        await db.SaveChangesAsync(ct);
        return new(View(row, Today), payments.Select(pay => new ClimatePaymentRow(pay.Id, RecordCode.Format(pay.SequenceNumber, MovementPrefix),
            pay.PaidOn, pay.Created, pay.Amount, pay.Method, pay.Note, pay.Actor, pay.ReversesId, reversed.Contains(pay.Id), pay.CashAccountId,
            pay.CashAccountId is Guid account ? accounts[account] : ClimateCashAccounts.Unassigned)).ToArray(), maySettle,
            await ReadClosingAsync(id, ct), Manage && maySettle && row.Settled < row.Amount && row.Cancelled is null
                ? await ClimateCashAccounts.OptionsAsync(db, Company, Branch, ct) : [],
            Manage && !row.HasMovement && row.Cancelled is null
                ? await ClimateCostCenters.ChoicesAsync(db, Company, Branch, false, row.CostCenterId, ct) : [],
            await InstallmentsAsync(row, ct));
    }

    public async Task<IReadOnlyList<ClimateChoice>> ClientsAsync(CancellationToken ct, Guid? existing = null)
    {
        Require(true);
        return await (from unit in Scope(db.ClientUnits).AsNoTracking() join client in db.Clients on unit.ClientId equals client.Id
                      where unit.Active || unit.Id == existing orderby client.Name
                      select new ClimateChoice(unit.Id, client.Name)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ClimateChoice>> ContractsAsync(CancellationToken ct, Guid? existing = null)
    {
        Require(true);
        return await Scope(db.ClimateContracts).AsNoTracking().Where(row => row.Active || row.Id == existing).OrderBy(row => row.Name)
            .Select(row => new ClimateChoice(row.Id, row.Name)).ToListAsync(ct);
    }

    public async Task<Guid> ContractClientAsync(Guid contract, CancellationToken ct)
    {
        Require(true);
        return await Scope(db.ClimateContracts).AsNoTracking().Where(row => row.Id == contract && row.Active)
            .Select(row => (Guid?)row.ClientUnitId).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
    }

    public async Task<Guid> SaveAsync(Guid? id, ClimateBillInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        ValidateMoney(input.Amount);
        ValidateInstallments(id, input);
        if (input.DueOn.Year < 1000 || input.Kind is not (Income or Expense) || input.ContractId.HasValue && input.OrderId.HasValue)
            throw new InvalidData("Confira o tipo, o vencimento e o vínculo do lançamento.");
        var description = CompanyService.Text(input.Description, "Descrição", 250);
        var note = CompanyService.Text(input.Note, "Observação", 1000, false);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique o envio do lançamento.");
        var clientId = input.ClientId == Guid.Empty ? null : input.ClientId;
        var fingerprint = input.Installments > 1 || input.InitialPayment is not null ? SubmissionFingerprint(input, clientId, description, note) : null;
        var bill = await Scope(db.ClimateBills).SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id.HasValue && bill is null) throw new MissingRecord();
        if (!id.HasValue && bill is not null)
        {
            if (bill.SubmissionHash is not null || fingerprint is not null)
            {
                if (bill.SubmissionHash == fingerprint) return key;
                throw new ConcurrentEdit("Este envio de lançamento já foi utilizado.");
            }
            if (bill.InstallmentRootId is null && (bill.Note ?? "") == note && bill.ClientUnitId == clientId && bill.SupplierId == ClimateSuppliers.NewSelection(input.SupplierId) && bill.Kind == input.Kind && bill.Description == description && bill.DueOn == input.DueOn
                && bill.Amount == input.Amount && bill.ContractId == input.ContractId && bill.OrderId == input.OrderId
                && bill.FinancialCategoryId == (input.CategoryId == Guid.Empty ? null : input.CategoryId)
                && bill.CostCenterId == ClimateCostCenters.Normalize(input.CostCenterId)
                && bill.EventId == null && bill.RecurrenceId == null && bill.CommissionCostId == null && bill.Category != ClosingCategory) return key;
            throw new ConcurrentEdit();
        }
        if (bill is not null && (!View(bill, Today).Editable || bill.Version != input.Version)) throw new ConcurrentEdit("Este lançamento foi alterado ou mantém os dados de origem.");
        var supplier = await ClimateSuppliers.ResolveAsync(db, Company, Branch, input.Kind, input.SupplierId, bill?.SupplierId, bill?.SupplierName, ct);
        if (bill?.InstallmentNumber is not null && (bill.Kind != input.Kind || bill.ClientUnitId != clientId
            || bill.ContractId != input.ContractId || bill.OrderId != input.OrderId || bill.SupplierId != supplier.Id))
            throw new InvalidData("O tipo e os vínculos de origem das parcelas devem ser mantidos.");
        if (!clientId.HasValue && (input.OrderId.HasValue || input.ContractId.HasValue))
            throw new InvalidData("Selecione o cliente da ordem ou do contrato vinculado.");
        if (!clientId.HasValue && input.Kind == Expense && !supplier.Id.HasValue)
            throw new InvalidData("Selecione um cliente da filial ou registre a despesa avulsa com fornecedor.");
        var originalContract = bill?.ContractId;
        if (input.ContractId.HasValue && !await Scope(db.ClimateContracts).AnyAsync(row => row.Id == input.ContractId
            && row.ClientUnitId == clientId && (row.Active || row.Id == originalContract), ct))
            throw new InvalidData("Escolha um contrato ativo do cliente.");
        if (input.OrderId.HasValue)
        {
            access.Require(Permission.Operations);
            if (!await Scope(db.Orders).AnyAsync(row => row.Id == input.OrderId && row.ClientUnitId == clientId, ct)) throw new MissingRecord();
            if (input.Kind == Income && await ClosingBillForOrderAsync(input.OrderId.Value, ct) is not null)
                throw new ConcurrentEdit("A ordem já tem cobrança no fechamento do mês.");
        }
        var client = clientId is Guid customer ? await ClientNameAsync(db, Company, Branch, customer, bill?.ClientUnitId == customer, ct) : "Sem cliente";
        var center = await ClimateCostCenters.ResolveAsync(db, Company, Branch, input.CostCenterId, bill?.CostCenterId, bill?.CostCenterName, null, ct);
        var category = await ClimateFinancialCategories.ResolveAsync(db, Company, Branch, input.Kind, input.CategoryId,
            bill?.FinancialCategoryId, bill?.Kind, bill?.Category, null, ct);
        var today = Today;
        if (input.InitialPayment is { } payment)
            await ValidateInitialPaymentAsync(payment, today, ct);
        if (bill is not null)
        {
            Apply(bill, input.Amount, input.DueOn);
            bill.Version++;
            audit.Log(key, "clima.financeiro_editar");
        }
        else
        {
            for (var index = 0; index < input.Installments; index++)
            {
                var item = new ClimateBill { Id = index == 0 ? key : Guid.NewGuid(), CompanyId = Company, BranchId = Branch,
                    IssuedOn = today, SubmissionHash = index == 0 ? fingerprint : null };
                if (input.Installments > 1)
                {
                    item.InstallmentRootId = index == 0 ? null : key;
                    item.InstallmentNumber = (byte)(index + 1);
                    item.InstallmentCount = (byte)input.Installments;
                }
                Apply(item, InstallmentAmount(input.Amount, input.Installments, index), input.DueOn.AddMonths(index));
                db.ClimateBills.Add(item);
                audit.Log(item.Id, "clima.financeiro_criar",
                    detail: input.Installments > 1 ? $"Parcela {index + 1} de {input.Installments}" : null);
                if (input.InitialPayment is { } initial)
                    AddMovement(item, Guid.NewGuid(), null, item.Amount, initial.Date, initial.Method, "Baixa no cadastro", InitialAccount(initial));
            }
        }
        await db.SaveChangesAsync(ct);
        return key;

        void Apply(ClimateBill item, decimal amount, DateOnly due)
        {
            item.ClientUnitId = clientId;
            item.ClientName = client;
            item.SupplierId = supplier.Id;
            item.SupplierName = supplier.Name;
            item.CostCenterId = center.Id;
            item.CostCenterName = center.Name;
            item.ContractId = input.ContractId;
            item.OrderId = input.OrderId;
            item.Kind = input.Kind;
            item.FinancialCategoryId = category.Id;
            item.Category = category.Label;
            item.Description = description;
            item.DueOn = due;
            item.Amount = amount;
            if (input.Note is not null) item.Note = note.Length == 0 ? null : note;
        }
    }

    public async Task SetCostCenterAsync(Guid id, int version, Guid centerId, CancellationToken ct)
    {
        await LockAsync(ct);
        var bill = await FindAsync(id, ct);
        if (bill.Version != version) throw new ConcurrentEdit();
        if (bill.HasMovement || bill.Cancelled.HasValue)
            throw new InvalidData("O centro de custo só pode ser alterado antes da primeira baixa e com o lançamento ativo.");
        var center = await ClimateCostCenters.ResolveAsync(db, Company, Branch, centerId, bill.CostCenterId, bill.CostCenterName, null, ct);
        if (bill.CostCenterId == center.Id) return;
        bill.CostCenterId = center.Id;
        bill.CostCenterName = center.Name;
        bill.Version++;
        audit.Log(id, "clima.financeiro_classificar_centro");
        await db.SaveChangesAsync(ct);
    }

    public async Task CancelAsync(Guid id, int version, bool cancel, string? reason, CancellationToken ct)
    {
        await LockAsync(ct);
        var bill = await FindAsync(id, ct);
        if (bill.Version != version) throw new ConcurrentEdit();
        if (bill.Settled != 0) throw new InvalidData("Estorne as baixas ativas antes de cancelar o lançamento.");
        if (bill.Cancelled.HasValue == cancel) return;
        if (!cancel && bill.CommissionCostId is Guid commission)
            await new ClimateCosts(db, access, audit, product).EnsureCommissionPayableAsync(commission, ct);
        await ReconcileClosingStateAsync(id, cancel, ct);
        bill.Cancelled = cancel ? DateTimeOffset.UtcNow : null;
        if (cancel) bill.CancelReason = CompanyService.Text(reason, "Motivo do cancelamento", 350);
        bill.Version++;
        audit.Log(id, cancel ? "clima.financeiro_cancelar" : "clima.financeiro_restaurar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> PayAsync(Guid id, ClimatePaymentInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var bill = await FindAsync(id, ct);
        ValidateMoney(input.Amount);
        if (!Methods.Contains(input.Method)) throw new InvalidData("Selecione a forma de baixa.");
        var note = CompanyService.Text(input.Note, "Observação", 250, false);
        if (await ReplayAsync(bill, input.Operation, null, input.Amount, input.Date, input.Method, note, input.AccountId, ct)) return input.Operation;
        CheckPay(bill, input.Version);
        if (bill.CommissionCostId is Guid commission)
            await new ClimateCosts(db, access, audit, product).EnsureCommissionPayableAsync(commission, ct);
        var first = bill.IssuedOn < bill.DueOn ? bill.IssuedOn : bill.DueOn;
        if (input.Date < first || input.Date > Today || input.Amount > bill.Amount - bill.Settled)
            throw new InvalidData("Confira a data e o valor da baixa em relação ao saldo do lançamento.");
        if (input.AccountId is Guid account)
            await ClimateCashAccounts.ValidateAccountAsync(db, Company, Branch, account, input.Date, ct);
        return await RecordAsync(bill, input.Operation, null, input.Amount, input.Date, input.Method, note, input.AccountId, ct);
    }

    public async Task<Guid> ReverseAsync(Guid id, Guid payment, Guid operation, int version, string? reason, CancellationToken ct)
    {
        await LockAsync(ct);
        var bill = await FindAsync(id, ct);
        var original = await Scope(db.ClimateSettlements).AsNoTracking().SingleOrDefaultAsync(row => row.BillId == id && row.Id == payment && row.Amount > 0, ct)
            ?? throw new MissingRecord();
        var note = CompanyService.Text(reason, "Motivo do estorno", 250);
        if (await ReplayAsync(bill, operation, payment, -original.Amount, null, original.Method, note, original.CashAccountId, ct)) return operation;
        CheckPay(bill, version);
        if (await Scope(db.ClimateSettlements).AnyAsync(row => row.ReversesId == payment, ct)) throw new ConcurrentEdit("Esta baixa já foi estornada.");
        return await RecordAsync(bill, operation, payment, -original.Amount, Today, original.Method, note, original.CashAccountId, ct);
    }

    private async Task<bool> ReplayAsync(ClimateBill bill, Guid operation, Guid? reverses, decimal amount, DateOnly? date, string method, string note, Guid? account, CancellationToken ct)
    {
        if (operation == Guid.Empty) throw new InvalidData("Identifique o envio da baixa.");
        var row = await Scope(db.ClimateSettlements).AsNoTracking().SingleOrDefaultAsync(row => row.Id == operation, ct);
        if (row is null) return false;
        if (row.BillId != bill.Id || row.ReversesId != reverses || row.Amount != amount || date.HasValue && row.PaidOn != date
            || row.Method != method || row.Note != note || row.CashAccountId != account) throw new ConcurrentEdit("Este identificador de baixa já foi utilizado.");
        return true;
    }

    private async Task<Guid> RecordAsync(ClimateBill bill, Guid operation, Guid? reverses, decimal amount, DateOnly date, string method, string note, Guid? account, CancellationToken ct)
    {
        AddMovement(bill, operation, reverses, amount, date, method, note, account);
        await db.SaveChangesAsync(ct);
        return operation;
    }

    private void AddMovement(ClimateBill bill, Guid operation, Guid? reverses, decimal amount, DateOnly date, string method, string note, Guid? account)
    {
        db.ClimateSettlements.Add(new() { Id = operation, CompanyId = Company, BranchId = Branch, BillId = bill.Id, ReversesId = reverses,
            CashAccountId = account, Amount = amount, PaidOn = date, Method = method, Note = note,
            Created = DateTimeOffset.UtcNow, Actor = access.User.Name });
        bill.Settled += amount;
        bill.HasMovement = true;
        bill.Version++;
        audit.Log(bill.Id, reverses.HasValue ? "clima.financeiro_estornar" : "clima.financeiro_baixar");
    }

    public async Task<ClimateBillingStatus> StatusAsync(Guid contractId, CancellationToken ct)
    {
        Require();
        var contract = await Scope(db.ClimateContracts).AsNoTracking().SingleOrDefaultAsync(row => row.Id == contractId, ct) ?? throw new MissingRecord();
        var next = await ClimateMonthlyBills.NextAsync(db, contract, ct);
        var job = contract.BillingJobId is Guid id ? await Scope(db.Jobs).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) : null;
        var state = !contract.Active ? "Arquivado" : next is null ? await ClimateMonthlyBills.HasPositiveAmountAsync(db, contract, ct) ? "Fora da vigência" : "Sem valor mensal"
            : !contract.BillingOwnerId.HasValue ? "Manual" : job?.Failed != null ? "Requer revisão" : job?.Attempts > 0 ? "Nova tentativa programada" : "Agendado";
        return new(next?.Due, state, job is { Attempts: > 0, Failed: null } ? job.Available : null, next?.Amount);
    }

    public async Task<Guid> GenerateMonthlyAsync(Guid contractId, DateOnly due, CancellationToken ct)
    {
        await LockAsync(ct);
        var contract = await Scope(db.ClimateContracts).SingleOrDefaultAsync(row => row.Id == contractId, ct) ?? throw new MissingRecord();
        return await GenerateMonthAsync(contract, due, false, ct);
    }

    internal async Task<Guid> GenerateMonthAsync(ClimateContract contract, DateOnly due, bool automatic, CancellationToken ct)
    {
        Require(true);
        var month = new DateOnly(due.Year, due.Month, 1);
        var existing = await Scope(db.ClimateBills).AsNoTracking().Where(row => row.ContractId == contract.Id && row.Competence == month)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
        if (existing.HasValue) return existing.Value;
        var next = await ClimateMonthlyBills.NextAsync(db, contract, ct);
        if (next is null || next.Due != due)
            throw new InvalidData("Confira o valor mensal, a vigência e o próximo vencimento do contrato.");
        if (!await DbScope.ActiveClientAsync(db, Company, Branch, contract.ClientUnitId, ct, shared: automatic))
            throw new InvalidData("O cliente do contrato está arquivado.");
        var bill = new ClimateBill { CompanyId = Company, BranchId = Branch, ClientUnitId = contract.ClientUnitId,
            ContractId = contract.Id, ContractRenewalId = next.RenewalId, Competence = month, Kind = Monthly,
            ClientName = await ClientNameAsync(db, Company, Branch, contract.ClientUnitId, false, ct),
            Description = contract.Name, IssuedOn = Today, DueOn = due, Amount = next.Amount, Automatic = automatic };
        db.ClimateBills.Add(bill);
        audit.Log(bill.Id, automatic ? "clima.mensalidade_automatica" : "clima.mensalidade_gerar");
        await db.SaveChangesAsync(ct);
        await ClimateMonthlyBills.ScheduleAsync(db, contract, ct);
        await db.SaveChangesAsync(ct);
        return bill.Id;
    }

    public async Task<Guid?> ByOrderAsync(Guid orderId, CancellationToken ct)
    {
        Require();
        return await ClosingBillForOrderAsync(orderId, ct) ??
            await Scope(db.ClimateBills).AsNoTracking().Where(row => row.OrderId == orderId && row.EventId != null)
                .OrderByDescending(row => row.SequenceNumber).Select(row => (Guid?)row.Id).FirstOrDefaultAsync(ct);
    }

    public async Task<Guid> RegisterOrderAsync(Guid id, CancellationToken ct)
    {
        await LockAsync(ct);
        access.Require(Permission.Operations);
        if (await ByOrderAsync(id, ct) is Guid existing) return existing;
        var order = await Scope(db.Orders).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var entry = await Scope(db.WorkEvents).AsNoTracking().Where(row => row.OrderId == id && row.Stage == "recebimentos" && !row.Held)
            .OrderByDescending(row => row.ResultVersion).FirstOrDefaultAsync(ct) ?? throw new InvalidData("A ordem ainda não registrou a cobrança.");
        if (order.Closed == null || order.Amount <= 0) throw new InvalidData("A ordem precisa estar encerrada com cobrança positiva.");
        var values = WorkService.Parse(entry.Values);
        if (values.GetValueOrDefault(ClimateBillingMode.Field) == ClimateBillingMode.Deferred)
            throw new InvalidData("Inclua esta ordem no fechamento do mês.");
        var bill = await AddOrderAsync(db, order, entry, values, ct);
        audit.Log(bill, "clima.financeiro_ordem");
        await db.SaveChangesAsync(ct);
        return bill;
    }

    internal static async Task<Guid> AddOrderAsync(TonniDb db, WorkOrder order, WorkEvent entry, IReadOnlyDictionary<string, string> values, CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(values.GetValueOrDefault("vencimento"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var due) || due.Year < 1000)
            throw new InvalidData("Informe um vencimento válido para a cobrança.");
        ValidateMoney(order.Amount);
        var row = new ClimateBill { CompanyId = order.CompanyId, BranchId = order.BranchId, ClientUnitId = order.ClientUnitId,
            OrderId = order.Id, EventId = entry.Id, Kind = Income, ClientName = await ClientNameAsync(db, order.CompanyId, order.BranchId, order.ClientUnitId, true, ct),
            Description = order.Title, IssuedOn = ClimateAgenda.LocalDay(entry.Created), DueOn = due, Amount = order.Amount };
        db.ClimateBills.Add(row);
        return row.Id;
    }

    private static async Task<string> ClientNameAsync(TonniDb db, Guid company, Guid branch, Guid client, bool includeInactive, CancellationToken ct)
        => await (from unit in db.ClientUnits.AsNoTracking() join row in db.Clients.AsNoTracking() on unit.ClientId equals row.Id
                  where unit.Id == client && unit.CompanyId == company && unit.BranchId == branch && (unit.Active || includeInactive) select row.Name)
            .SingleOrDefaultAsync(ct) ?? throw new InvalidData("Selecione um cliente da filial.");

    private async Task<ClimateBill> FindAsync(Guid id, CancellationToken ct) =>
        await Scope(db.ClimateBills).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task LockAsync(CancellationToken ct)
    {
        Require(true);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private static void CheckPay(ClimateBill row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Cancelled.HasValue) throw new InvalidData("Restaure o lançamento antes de registrar ou estornar uma baixa.");
    }

    private static void ValidateMoney(decimal value)
    {
        if (value is <= 0 or > 999999999999.99m || value != decimal.Round(value, 2)) throw new InvalidData("Informe um valor positivo com até duas casas decimais.");
    }

    private static ClimateBillRow View(ClimateBill row, DateOnly today) => new(row.Id, RecordCode.Format(row.SequenceNumber, Prefix), row.ClientUnitId,
        row.ClientName, row.ContractId, row.OrderId, row.EventId, row.Competence, row.Kind, row.Description, row.IssuedOn, row.DueOn, row.Amount,
        row.Settled, row.Automatic, row.Cancelled.HasValue ? "Cancelado" : row.Settled == row.Amount ? "Quitado" : row.DueOn < today ? "Vencido" :
        row.Settled > 0 ? "Parcial" : "Em aberto", row.CancelReason,
        !row.Cancelled.HasValue && !row.HasMovement && !row.Competence.HasValue && !row.EventId.HasValue && !row.RecurrenceId.HasValue && !row.CommissionCostId.HasValue && row.Category != ClosingCategory,
        row.Version, row.RecurrenceId, row.Category, row.CommissionCostId, row.ContractRenewalId, row.FinancialCategoryId, row.SupplierId, row.SupplierName, row.CostCenterId, row.CostCenterName,
        !row.HasMovement && row.Cancelled is null, row.Note, row.InstallmentNumber, row.InstallmentCount);
}
