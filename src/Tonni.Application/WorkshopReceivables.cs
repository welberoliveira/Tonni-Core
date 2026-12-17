using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ReceivableInput(Guid ClientUnitId, string? Description, string? Reference, string? ExpectedMethod,
    DateOnly IssuedOn, DateOnly DueOn, decimal Amount, int Version = 0, IReadOnlyList<PayablePartInput>? Parts = null,
    Guid? ContractOrder = null, DateOnly? Period = null, Guid? Operation = null, Guid? Visit = null, SecurityChargeOrigin? SecurityOrigin = null);
public sealed record ReceivableScheduleInput(int Version, IReadOnlyList<PayablePartInput>? Parts);
public sealed record ReceivablePaymentInput(Guid Operation, int Version, DateOnly ReceivedOn, decimal Amount, string? Method, string? Reference,
    int? PartNumber = null, Guid? CashAccountId = null);
public sealed record WaterSupplyChargeSource(Guid Contract, string Code, DateOnly Period, bool Automatic);
public sealed record ReceivableRow(Guid Id, string Number, Guid ClientUnitId, string Client, Guid? OrderId, string? OrderNumber,
    string Description, string Reference, string ExpectedMethod, DateOnly IssuedOn, DateOnly DueOn,
    decimal Amount, decimal Received, decimal Balance, string Status, bool Cancelled, string? CancelReason, bool ActivityRecorded, int Version,
    DateOnly? LastPayment = null, string? LastMethod = null, int? PartNumber = null, int? PartCount = null,
    PestBillingReference? Origin = null, int DaysLate = 0, CounterSaleReference? CounterSale = null, WaterSupplyChargeSource? SupplyCharge = null,
    SecurityChargeReference? SecurityOrigin = null, SstProjectMonthReference? SstMonth = null);
public sealed record ReceivablePaymentRow(Guid Id, string Number, DateOnly ReceivedOn, decimal Amount, string Method, string Reference, string Actor,
    Guid? ReversesId, bool Reversed, int PartNumber, Guid? CashAccountId = null, string? CashAccount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RentalReceiptAllocation? Allocation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReceiptFooter = null);
public sealed record ReceivablePartRow(int Number, DateOnly DueOn, decimal Amount, decimal Received, decimal Balance, string Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RentalLateChargeBalance? Charges = null);
public sealed record ReceivableDetail(ReceivableRow Header, IReadOnlyList<ReceivablePaymentRow> Payments, IReadOnlyList<ReceivablePartRow> Parts,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RentalLateChargeTerms? ChargeTerms = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BankDeposit = null);
public sealed record ReceivableClient(Guid LocalId, string Name);

public sealed partial class WorkshopReceivables(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Prefix = "CR";
    public const string ReceiptPrefix = "RR";
    public const string Open = "A receber";
    public static IReadOnlyList<string> Statuses { get; } =
        [Open, WorkshopPayables.Partial, WorkshopPayables.Overdue, WorkshopPayables.Settled, WorkshopPayables.Cancelled];
    public bool MayManage => access.Unit.Administrator && access.Unit.Can(Permission.Finance);
    public bool MayReadOrders => access.Unit.Can(Permission.Operations);
    public bool IsPest => product.Slug == "dedetizacao";
    public bool IsWater => product.Slug == "agua-e-gas";
    public bool IsRental => product.Slug == "locacao";
    public bool IsSst => product.Slug == "sst";
    public bool HasClientBalance => IsWater || IsRental;
    public bool IsAvailable => product.Slug is "extintores" or "dedetizacao" or "agua-e-gas" or "seguranca" or "locacao" or "sst";
    public bool HasPaymentPreview => IsPest || IsWater || IsSecurity || IsRental || IsSst;
    public bool MayCreate => !IsSst && MayManage && (!(IsPest || IsSecurity) || MayReadOrders);
    public string BillingStage => IsPest ? PestBilling.OrderStage : IsWater || IsRental ? "receber" : "cobranca";
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    public void Require(bool manage = false)
    {
        if (!IsAvailable) throw new MissingRecord();
        access.Require(Permission.Finance);
        if (IsSst) access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    private IQueryable<WorkshopReceivable> Titles => db.WorkshopReceivables.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<WorkshopReceivablePart> Parts => db.WorkshopReceivableParts.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<WorkshopReceiptPayment> Payments => db.WorkshopReceiptPayments.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<WaterSupplyCharge> SupplyCharges => db.WaterSupplyCharges.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<WorkOrder> Orders => db.Orders.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);

    public async Task<IReadOnlyList<ReceivableClient>> ClientsAsync(CancellationToken ct)
    {
        Require(manage: true);
        return await (from unit in db.ClientUnits.AsNoTracking()
            where unit.CompanyId == Company && unit.BranchId == Branch && unit.Active
            join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
            orderby client.Name, unit.Id
            select new ReceivableClient(unit.Id, client.Name)).ToListAsync(ct);
    }

    public async Task<Guid?> FindByOrderAsync(Guid order, CancellationToken ct)
    {
        Require();
        return await Titles.Where(row => row.OrderId == order).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
    }

    // A ordem, o evento de cobrança e o recebível são persistidos por SaveOperationAsync.
    public static async Task<Guid> AddFromBillingAsync(TonniDb db, WorkOrder order, WorkEvent entry, IReadOnlyDictionary<string, string> values, CancellationToken ct,
        string? reference = null, bool applyRentalCharges = true)
    {
        if (!values.TryGetValue("vencimento", out var date) || !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var due) || due.Year < 1000)
            throw new InvalidData("Informe uma data de vencimento válida para a cobrança.");
        var method = CompanyService.Text(values.GetValueOrDefault("meio"), "Forma de pagamento prevista", 100, false);
        var name = await ClientNameAsync(db, order.CompanyId, order.BranchId, order.ClientUnitId, allowInactive: true, ct);
        var row = new WorkshopReceivable { CompanyId = order.CompanyId, BranchId = order.BranchId, ClientUnitId = order.ClientUnitId,
            OrderId = order.Id, BillingEventId = entry.Id, ClientName = name, Description = order.Title, Reference = reference ?? order.Number,
            ExpectedMethod = method, IssuedOn = DateOnly.FromDateTime(entry.Created.ToOffset(TimeSpan.FromHours(-3)).DateTime),
            DueOn = due, Amount = order.Amount };
        if (db.ProductSlug == "locacao" && applyRentalCharges)
            row.RentalChargeTerms = await RentalLateCharges.CaptureAsync(db, order.CompanyId, order.BranchId, ct);
        db.WorkshopReceivables.Add(row);
        db.WorkshopReceivableParts.Add(NewPart(row, 1, new(due, row.Amount)));
        if (db.ProductSlug == "dedetizacao") db.PestReceivableOrigins.Add(await PestBilling.InitialAsync(db, order, row.Id, ct));
        return row.Id;
    }

    public async Task<Guid> RegisterLegacyOrderAsync(Guid id, CancellationToken ct)
    {
        if (IsSst) throw new MissingRecord();
        Require(manage: true);
        access.Require(Permission.Operations);
        await LockAsync(ct);
        var order = await DbScope.OrderForUpdateAsync(db, Company, Branch, id, ct) ?? throw new MissingRecord();
        if (await DbScope.WorkshopReceivableForUpdateAsync(db, Company, Branch, id, true, ct) is { } existing) return existing.Id;
        if (order.Closed is null || order.Amount <= 0)
            throw new InvalidData("A ordem precisa ter cobrança positiva e estar encerrada.");
        var bill = await db.WorkEvents.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch
            && row.OrderId == id && row.Stage == BillingStage && !row.Held).OrderByDescending(row => row.ResultVersion).FirstOrDefaultAsync(ct)
            ?? throw new InvalidData("O histórico da ordem não contém uma cobrança concluída.");
        var values = WorkService.Parse(bill.Values);
        if (IsWater)
        {
            var linked = await AddWaterFromOrderAsync(db, access.Unit, order, bill, values, ct, legacy: true);
            audit.Log(linked, "agua.recebivel_da_ordem");
            await db.SaveChangesAsync(ct);
            return linked;
        }
        if (IsRental)
        {
            var linked = await AddFromRentalAsync(db, order, bill, values, ct, legacy: true);
            audit.Log(linked, "locacao.recebivel_da_ordem");
            await db.SaveChangesAsync(ct);
            return linked;
        }
        if (!values.TryGetValue("valor", out var amount) || !decimal.TryParse(amount, NumberStyles.Number, CultureInfo.InvariantCulture, out var billed)
            || billed != order.Amount)
            throw new InvalidData("O valor da ordem diverge da cobrança registrada.");
        var title = await AddFromBillingAsync(db, order, bill, values, ct);
        audit.Log(title, IsPest ? "dedet.recebivel_da_ordem" : "oficina.recebivel_da_ordem");
        await db.SaveChangesAsync(ct);
        return title;
    }

    public async Task<IReadOnlyList<ReceivableRow>> ListAsync(string? search, string? status, DateOnly? from, DateOnly? to,
        int page, int size, bool export, CancellationToken ct, bool byPart = false, string? category = null, Guid? client = null,
        WorkshopChargeFilter? workshop = null, bool lookAhead = false, string? rentalSort = null)
    {
        Require();
        if (!string.IsNullOrEmpty(rentalSort) && (!IsRental || !RentalReceivableOrder.Options.Any(option => option.Value == rentalSort)))
            throw new InvalidData("Selecione uma ordenação válida.");
        var today = WorkshopPayables.Today;
        var schedule = Schedule(search, status, from, to, byPart, category, client, workshop, today);
        var current = Payments.Where(entry => entry.Amount > 0 && !Payments.Any(reversal => reversal.ReversesId == entry.Id))
            .OrderByDescending(entry => entry.ReceivedOn).ThenByDescending(entry => entry.Created).ThenByDescending(entry => entry.SequenceNumber);
        var limit = export ? 10001 : Math.Clamp(size, 1, 100);
        var query = from row in schedule
                    join order in Orders on row.Title.OrderId equals (Guid?)order.Id into linked
                    from order in linked.DefaultIfEmpty()
                    select new { Row = row.Title, Order = order == null ? (ushort?)null : order.SequenceNumber, row.PartNumber, row.DueOn, row.Amount, row.Received,
                        row.ClosedPrincipalCharges,
                        Count = byPart ? Parts.Count(part => part.ReceivableId == row.Title.Id) : (int?)null,
                        Day = current.Where(entry => entry.ReceivableId == row.Title.Id && (row.PartNumber == null || entry.PartNumber == row.PartNumber))
                            .Select(entry => (DateOnly?)entry.ReceivedOn).FirstOrDefault(),
                        Method = current.Where(entry => entry.ReceivableId == row.Title.Id && (row.PartNumber == null || entry.PartNumber == row.PartNumber))
                            .Select(entry => entry.Method).FirstOrDefault() };
        var sorted = rentalSort switch
        {
            RentalReceivableOrder.Payment => query.OrderByDescending(row => row.Day).ThenBy(row => row.DueOn),
            RentalReceivableOrder.Recent => query.OrderByDescending(row => row.Row.IssuedOn).ThenByDescending(row => row.Row.SequenceNumber),
            RentalReceivableOrder.Client => query.OrderBy(row => row.Row.ClientName).ThenBy(row => row.DueOn),
            RentalReceivableOrder.Amount => query.OrderByDescending(row => row.Amount).ThenBy(row => row.DueOn),
            _ => query.OrderBy(row => row.DueOn)
        };
        var result = await sorted.ThenBy(row => row.Row.SequenceNumber).ThenBy(row => row.PartNumber)
            .Skip(export ? 0 : (Math.Clamp(page, 1, 10000) - 1) * limit)
            .Take(limit + (!export && lookAhead ? 1 : 0)).ToListAsync(ct);
        if (export && result.Count > 10000) throw new InvalidData("Reduza os filtros para exportar até 10.000 cobranças.");
        var origins = await OriginsAsync(result.Select(row => row.Row.Id).Distinct().ToArray(), ct);
        var counterSales = await CounterSalesAsync(result.Select(row => row.Row.Id).Distinct().ToArray(), ct);
        var securitySources = await SecurityReferencesAsync(result.Select(row => row.Row.Id).Distinct().ToArray(), ct);
        var sstSources = await SstReferencesAsync(result.Select(row => row.Row.Id).Distinct().ToArray(), ct);
        audit.Log(Guid.Empty, export ? "oficina.recebiveis_exportar" : "oficina.recebiveis_consultar");
        await db.SaveChangesAsync(ct);
        return result.Select(row => View(row.Row, row.Order, today) with
        {
            DueOn = row.DueOn, Amount = row.Amount, Received = row.Received,
            Balance = row.Row.CancelledAt.HasValue ? 0 : row.Amount - row.Received,
            Status = State(row.Row.CancelledAt.HasValue, row.DueOn, row.Amount, row.Received, today, row.ClosedPrincipalCharges),
            Origin = origins.GetValueOrDefault(row.Row.Id),
            DaysLate = !row.Row.CancelledAt.HasValue && (row.Received < row.Amount || row.ClosedPrincipalCharges > 0)
                ? Math.Max(0, today.DayNumber - row.DueOn.DayNumber) : 0,
            PartNumber = row.PartNumber, PartCount = row.Count, LastPayment = row.Day, LastMethod = row.Method,
            CounterSale = counterSales.GetValueOrDefault(row.Row.Id), SecurityOrigin = securitySources.GetValueOrDefault(row.Row.Id),
            SstMonth = sstSources.GetValueOrDefault(row.Row.Id)
        }).ToArray();
    }

    public async Task<ReceivableDetail> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Titles.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var order = row.OrderId.HasValue ? await Orders.Where(item => item.Id == row.OrderId).Select(item => (ushort?)item.SequenceNumber).SingleOrDefaultAsync(ct) : null;
        var parts = await Parts.Where(item => item.ReceivableId == id).OrderBy(item => item.Number).ToListAsync(ct);
        var entries = await Payments.Where(entry => entry.ReceivableId == id).OrderByDescending(entry => entry.Created)
            .ThenByDescending(entry => entry.SequenceNumber).ToListAsync(ct);
        var reversed = entries.Select(entry => entry.ReversesId).OfType<Guid>().ToHashSet();
        var origins = await OriginsAsync([id], ct);
        var counterSales = await CounterSalesAsync([id], ct);
        var securitySources = await SecurityReferencesAsync([id], ct);
        var sstSources = await SstReferencesAsync([id], ct);
        var supply = IsWater ? await (from charge in SupplyCharges
                                      join contract in db.WaterSupplyContracts.AsNoTracking() on charge.ContractId equals contract.Id
                                      where charge.ReceivableId == id && contract.CompanyId == Company && contract.BranchId == Branch
                                      select new { contract.SequenceNumber, charge.ContractId, charge.Period, charge.Automatic }).SingleOrDefaultAsync(ct) : null;
        var source = supply is null ? null : new WaterSupplyChargeSource(supply.ContractId,
            RecordCode.Format(supply.SequenceNumber, WaterSupplyContracts.Prefix), supply.Period, supply.Automatic);
        var accounts = IsRental && entries.Count > 0
            ? (await RentalCashAccounts.ChoicesAsync(db, Company, Branch, true, ct)).ToDictionary(account => account.Id, account => account.Name) : null;
        var terms = IsRental ? RentalLateCharges.ReadSnapshot(row) : null;
        var today = WorkshopPayables.Today;
        var movements = entries.ToLookup(entry => entry.PartNumber);
        var deposit = WorkshopCommercialSettings.Supports(product.Slug) && !row.CancelledAt.HasValue && parts.Any(part => part.Amount > part.Received)
            ? (await WorkshopCommercialSettings.ReadAsync(db, access, ct)).Contacts?.BankDeposit : null;
        audit.Log(id, "oficina.recebivel_consultar");
        await db.SaveChangesAsync(ct);
        return new(View(row, order, today) with { Origin = origins.GetValueOrDefault(id), CounterSale = counterSales.GetValueOrDefault(id),
            SupplyCharge = source, SecurityOrigin = securitySources.GetValueOrDefault(id), SstMonth = sstSources.GetValueOrDefault(id) }, entries.Select(entry => new ReceivablePaymentRow(entry.Id,
            RecordCode.Format(entry.SequenceNumber, ReceiptPrefix), entry.ReceivedOn, entry.Amount, entry.Method, entry.Reference,
            entry.ActorName, entry.ReversesId, reversed.Contains(entry.Id), entry.PartNumber, entry.CashAccountId,
            accounts?.GetValueOrDefault(entry.CashAccountId.GetValueOrDefault()), RentalLateCharges.Breakdown(entry), entry.ReceiptFooter)).ToArray(),
            parts.Select(part => Part(part, row.CancelledAt.HasValue, today) with
            {
                Charges = terms is not null && !row.CancelledAt.HasValue ? RentalLateCharges.Calculate(terms, part, movements[part.Number], today) : null
            }).ToArray(), terms, deposit);
    }

    public async Task<Guid> SaveAsync(Guid? id, ReceivableInput input, CancellationToken ct)
    {
        Require(manage: true);
        if (IsSst) throw new InvalidData("Gere a mensalidade no fechamento do contrato de SST.");
        ValidateCharge(input);
        await LockAsync(ct);
        if (IsPest && !id.HasValue && input.Operation is Guid operation
            && await PestOrigins.Where(row => row.OperationId == operation).Select(row => (Guid?)row.ReceivableId).SingleOrDefaultAsync(ct) is Guid repeated)
        {
            access.Require(Permission.Operations);
            return repeated;
        }
        var row = id.HasValue ? await FindAsync(id.Value, ct) : new WorkshopReceivable { CompanyId = Company, BranchId = Branch };
        if (IsSecurity)
        {
            access.Require(Permission.Operations);
            if (id.HasValue) await CheckSecurityEditAsync(row, input, ct);
            else
            {
                if (input.Operation is not Guid identity || identity == Guid.Empty) throw new InvalidData("Identifique a operação de cadastro da cobrança.");
                var stamp = SecurityStamp(input);
                var previousOrigin = await SecurityOrigins.SingleOrDefaultAsync(item => item.ReceivableId == identity, ct);
                if (previousOrigin is not null)
                {
                    if (previousOrigin.CreatedBy != access.User.Id || previousOrigin.CreateStamp != stamp)
                        throw new ConcurrentEdit("Identificador já usado em outra cobrança.");
                    return identity;
                }
                var (securityOrigin, _) = await NewSecurityOriginAsync(input, ct);
                row.Id = securityOrigin.ReceivableId = identity;
                row.OrderId = input.SecurityOrigin!.OrderId;
                securityOrigin.CreateStamp = stamp;
                db.SecurityReceivableOrigins.Add(securityOrigin);
            }
        }
        if (IsRental && (input.ContractOrder.HasValue || input.Period.HasValue || input.Visit.HasValue || input.SecurityOrigin is not null))
            throw new InvalidData("Gere cobranças de contrato pelo acerto da locação.");
        if ((IsWater || IsRental) && !id.HasValue)
        {
            if (input.Operation is not Guid identity || identity == Guid.Empty) throw new InvalidData("Identifique a operação de cadastro da cobrança.");
            var existing = await Titles.SingleOrDefaultAsync(title => title.Id == identity, ct);
            if (existing is not null)
            {
                var saved = await Parts.Where(part => part.ReceivableId == identity).OrderBy(part => part.Number)
                    .Select(part => new PayablePartInput(part.DueOn, part.Amount)).ToArrayAsync(ct);
                var submitted = ValidateParts(input.Parts ?? [new(input.DueOn, input.Amount)], input.IssuedOn, input.Amount);
                if (existing.OrderId.HasValue || await IsCounterSaleAsync(existing.Id, ct) || await IsSupplyChargeAsync(existing.Id, ct)
                    || existing.ClientUnitId != input.ClientUnitId || existing.IssuedOn != input.IssuedOn
                    || submitted[0].DueOn != input.DueOn || existing.Amount != input.Amount || !saved.SequenceEqual(submitted)
                    || existing.Description != input.Description?.Trim() || existing.Reference != (input.Reference?.Trim() ?? "")
                    || existing.ExpectedMethod != (input.ExpectedMethod?.Trim() ?? ""))
                    throw new ConcurrentEdit("Identificador já usado em outra cobrança.");
                return identity;
            }
            row.Id = identity;
        }
        PestReceivableOrigin? origin = null;
        if (IsPest)
        {
            access.Require(Permission.Operations);
            origin = id.HasValue ? await PestOrigins.SingleAsync(item => item.ReceivableId == id, ct)
                : await PestBilling.OccurrenceAsync(db, Company, Branch, input, row.Id, ct);
            if (id.HasValue && (input.ClientUnitId != row.ClientUnitId || input.ContractOrder != origin.OrderId || input.Period != origin.Period)
                || input.IssuedOn < origin.ServedOn)
                throw new InvalidData("Preserve o cliente, o contrato e a competência da cobrança e confira a data de emissão.");
        }
        List<WorkshopReceivablePart> previous = [];
        if (id.HasValue)
        {
            Check(row, input.Version);
            if (await IsSupplyChargeAsync(row.Id, ct)) throw new InvalidData("A cobrança mantém o valor e a competência do contrato de fornecimento.");
            if (!IsSecurity && row.OrderId.HasValue || row.ActivityRecorded || await IsCounterSaleAsync(row.Id, ct))
                throw new InvalidData("A cobrança da ordem ou com recebimentos registrados mantém os dados de origem.");
            previous = await LockedPartsAsync(row.Id, ct);
            row.Version++;
        }
        else
        {
            if (IsRental) row.RentalChargeTerms = await RentalLateCharges.CaptureAsync(db, Company, Branch, ct);
            db.WorkshopReceivables.Add(row);
            if (origin is not null) db.PestReceivableOrigins.Add(origin);
        }
        row.ClientName = await ClientNameAsync(db, Company, Branch, input.ClientUnitId, row.ClientUnitId == input.ClientUnitId, ct);
        row.ClientUnitId = input.ClientUnitId;
        row.Description = CompanyService.Text(input.Description, "Descrição", 250);
        row.Reference = CompanyService.Text(input.Reference, "Referência", 150, false);
        row.ExpectedMethod = CompanyService.Text(input.ExpectedMethod, "Forma de pagamento prevista", 100, false);
        row.IssuedOn = input.IssuedOn;
        row.Amount = input.Amount;
        IReadOnlyList<PayablePartInput> proposed = input.Parts ?? (previous.Count > 1
            ? previous.Select(part => new PayablePartInput(part.DueOn, part.Amount)).ToArray()
            : [new(input.DueOn, input.Amount)]);
        var schedule = ValidateParts(proposed, row.IssuedOn, row.Amount);
        if (schedule[0].DueOn != input.DueOn) throw new InvalidData("O primeiro vencimento deve coincidir com o vencimento informado na cobrança.");
        ReplaceParts(row, previous, schedule);
        audit.Log(row.Id, id.HasValue ? "oficina.recebivel_editar" : "oficina.recebivel_criar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    private static void ValidateCharge(ReceivableInput input)
    {
        ValidateMoney(input.Amount);
        if (input.IssuedOn.Year < 1000 || input.IssuedOn > WorkshopPayables.Today || input.DueOn < input.IssuedOn)
            throw new InvalidData("Informe uma data de emissão até hoje e um vencimento igual ou posterior.");
    }

    public async Task<IReadOnlyList<PayablePartInput>> PreviewScheduleAsync(Guid id, ReceivableScheduleInput input, CancellationToken ct)
    {
        Require(manage: true);
        if (IsSst) throw new InvalidData("A mensalidade mantém o vencimento confirmado na competência de SST.");
        var row = await Titles.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (await IsSupplyChargeAsync(id, ct)) throw new InvalidData("A cobrança mantém o vencimento do contrato de fornecimento.");
        return Schedule(row, input);
    }

    public async Task SetScheduleAsync(Guid id, ReceivableScheduleInput input, CancellationToken ct)
    {
        Require(manage: true);
        if (IsSst) throw new InvalidData("A mensalidade mantém o vencimento confirmado na competência de SST.");
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (await IsSupplyChargeAsync(id, ct)) throw new InvalidData("A cobrança mantém o vencimento do contrato de fornecimento.");
        var schedule = Schedule(row, input);
        var previous = await LockedPartsAsync(id, ct);
        ReplaceParts(row, previous, schedule);
        row.Version++;
        audit.Log(id, "oficina.recebivel_parcelar", detail: $"Parcelas: {schedule.Length}");
        await db.SaveChangesAsync(ct);
    }

    private Task<bool> IsSupplyChargeAsync(Guid id, CancellationToken ct) => IsWater
        ? SupplyCharges.AnyAsync(row => row.ReceivableId == id, ct) : Task.FromResult(false);

    private static PayablePartInput[] Schedule(WorkshopReceivable row, ReceivableScheduleInput input)
    {
        Check(row, input.Version);
        if (row.ActivityRecorded) throw new InvalidData("A cobrança já tem recebimentos registrados. Consulte o histórico das parcelas.");
        return ValidateParts(input.Parts, row.IssuedOn, row.Amount);
    }

    private static PayablePartInput[] ValidateParts(IReadOnlyList<PayablePartInput>? inputs, DateOnly issued, decimal amount)
    {
        if (inputs is not { Count: >= 1 and <= WorkshopPayables.MaximumParts } || inputs.Any(item => item is null))
            throw new InvalidData($"Informe de 1 a {WorkshopPayables.MaximumParts} parcelas.");
        var schedule = inputs.OrderBy(part => part.DueOn).ToArray();
        foreach (var part in schedule)
        {
            ValidateMoney(part.Amount);
            if (part.DueOn < issued) throw new InvalidData("O vencimento da parcela deve ser na data da emissão ou depois.");
        }
        if (schedule.Sum(part => part.Amount) != amount) throw new InvalidData("A soma das parcelas deve ser igual ao valor da cobrança.");
        return schedule;
    }

    private static WorkshopReceivablePart NewPart(WorkshopReceivable title, int number, PayablePartInput input) => new()
    {
        CompanyId = title.CompanyId, BranchId = title.BranchId, ReceivableId = title.Id, Number = number, DueOn = input.DueOn, Amount = input.Amount
    };

    private void ReplaceParts(WorkshopReceivable title, List<WorkshopReceivablePart> previous, PayablePartInput[] schedule)
    {
        var remaining = previous.ToDictionary(part => part.Number);
        for (var i = 0; i < schedule.Length; i++)
        {
            var input = schedule[i];
            if (remaining.Remove(i + 1, out var part))
            {
                part.DueOn = input.DueOn;
                part.Amount = input.Amount;
            }
            else db.WorkshopReceivableParts.Add(NewPart(title, i + 1, input));
        }
        db.WorkshopReceivableParts.RemoveRange(remaining.Values);
        title.DueOn = schedule[0].DueOn;
    }

    public async Task SetCancelledAsync(Guid id, int version, bool cancel, string? reason, CancellationToken ct)
    {
        Require(manage: true);
        var description = cancel ? CompanyService.Text(reason, "Motivo do cancelamento", 350) : null;
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (await IsCounterSaleAsync(id, ct)) throw new InvalidData("Gerencie o cancelamento pela venda de balcão vinculada.");
        if ((!(IsPest || IsSecurity) && row.OrderId.HasValue) || row.Received != 0
            || (row.RentalChargeTerms is not null && await Payments.Where(payment => payment.ReceivableId == id)
                .SumAsync(payment => (decimal?)payment.Amount, ct) is > 0))
            throw new InvalidData(IsPest || IsSecurity ? "Estorne os recebimentos ativos antes de cancelar ou restaurar a cobrança."
                : "Somente cobranças manuais sem recebimentos ativos podem ser canceladas ou restauradas.");
        if (cancel == row.CancelledAt.HasValue) return;
        row.CancelledAt = cancel ? DateTimeOffset.UtcNow : null;
        if (cancel) row.CancelReason = description;
        row.Version++;
        audit.Log(id, cancel ? "oficina.recebivel_cancelar" : "oficina.recebivel_restaurar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<PayableOperation> ReceiveAsync(Guid id, ReceivablePaymentInput input, CancellationToken ct)
    {
        Require(manage: true);
        var reference = PaymentReference(input);
        var account = IsRental ? RentalCashAccounts.Normalize(input.CashAccountId) : null;
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        var parts = await LockedPartsAsync(id, ct);
        var part = SelectPart(parts, input.PartNumber);
        if (await ReplayAsync(input.Operation, id, part.Number, input.ReceivedOn, input.Amount, input.Method!, reference, null, account, ct))
            return new(input.Operation, true);
        var (charges, allocation) = await CalculatePaymentAsync(row, part, input, ct);
        if (IsRental) await RentalCashAccounts.NameAsync(db, Company, Branch, account, true, ct);
        return await RecordAsync(row, part, parts, input.Operation, input.ReceivedOn, input.Amount, input.Method!, reference, null, account,
            allocation, charges is null ? 0 : charges.Total - input.Amount, ct);
    }

    public async Task<PayableOperation> ReverseAsync(Guid id, Guid payment, PayableReversalInput input, CancellationToken ct)
    {
        Require(manage: true);
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique o lançamento do estorno.");
        var reason = CompanyService.Text(input.Reason, "Motivo do estorno", 350);
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        var original = await DbScope.WorkshopReceivedPaymentForShareAsync(db, Company, Branch, payment, ct);
        if (original is null || original.ReceivableId != id || original.ReversesId.HasValue) throw new MissingRecord();
        if (await ReplayAsync(input.Operation, id, original.PartNumber, null, -original.Amount, original.Method, reason, original.Id, original.CashAccountId, ct))
            return new(input.Operation, true);
        Check(row, input.Version);
        if (await DbScope.WorkshopReceivedPaymentReversedAsync(db, Company, Branch, payment, ct))
            throw new ConcurrentEdit("Esta baixa já foi estornada.");
        var parts = await LockedPartsAsync(id, ct);
        var part = parts.Single(item => item.Number == original.PartNumber);
        var allocation = RentalLateCharges.Breakdown(original)?.Reverse();
        var remaining = part.ClosedPrincipalCharges + original.Amount;
        return await RecordAsync(row, part, parts, input.Operation, WorkshopPayables.Today, -original.Amount, original.Method, reason, original.Id,
            original.CashAccountId, allocation, remaining, ct);
    }

    public async Task<(byte[] Content, string Name, bool Reversed)> ReceiptAsync(Guid id, Guid payment, CancellationToken ct)
    {
        Require();
        var title = await Titles.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var entry = await Payments.SingleOrDefaultAsync(row => row.Id == payment && row.ReceivableId == id && row.ReversesId == null, ct)
            ?? throw new MissingRecord();
        var code = RecordCode.Format(entry.SequenceNumber, ReceiptPrefix);
        var culture = CultureInfo.GetCultureInfo("pt-BR");
        var reversed = await Payments.AnyAsync(row => row.ReversesId == payment, ct);
        var count = await Parts.CountAsync(row => row.ReceivableId == id, ct);
        string[] part = count > 1 ? [$"Parcela: {entry.PartNumber}/{count}"] : [];
        string[] account = IsRental ? ["Conta de caixa: " + await RentalCashAccounts.NameAsync(db, Company, Branch, entry.CashAccountId, false, ct)] : [];
        string[] breakdown = RentalLateCharges.Breakdown(entry) is { } paid
            ? ["Principal: " + paid.Principal.ToString("C", culture), "Multa: " + paid.Penalty.ToString("C", culture),
                "Juros: " + paid.Interest.ToString("C", culture)] : [];
        var origin = IsSecurity ? await SecurityOrigins.SingleAsync(item => item.ReceivableId == id, ct) : null;
        string[] footer = entry.ReceiptFooter is { Length: > 0 } message ? [message] : [];
        audit.Log(id, "oficina.recibo_consultar");
        await db.SaveChangesAsync(ct);
        var brand = IsWater
            ? await WaterDocumentBrand.ForVersionAsync(db, Company, entry.WaterBrandVersion, entry.CompanyName, ct)
            : await WorkshopCompanyAccount.DocumentBrandAsync(db, Company, entry.CompanyName, ct);
        return (PdfReport.Create("Recibo " + code, [entry.CompanyName + " · " + entry.BranchName,
            "Cliente: " + title.ClientName, "Cobrança: " + RecordCode.Format(title.SequenceNumber, Prefix) + " · " + title.Description,
            "Origem: " + (origin is null ? title.Reference : $"{origin.Code} · {origin.Site}"), .. part,
            "Valor recebido: " + entry.Amount.ToString("C", culture), .. breakdown, "Forma: " + entry.Method, .. account,
            "Data: " + entry.ReceivedOn.ToString("dd/MM/yyyy", culture), "Referência: " + entry.Reference, "Registro: " + entry.ActorName, .. footer], brand: brand),
            $"recibo-{code}.pdf", reversed);
    }

    private async Task<bool> ReplayAsync(Guid operation, Guid id, int part, DateOnly? day, decimal amount, string method, string reference,
        Guid? original, Guid? account, CancellationToken ct)
    {
        var entry = await DbScope.WorkshopReceivedPaymentForShareAsync(db, Company, Branch, operation, ct);
        if (entry is null) return false;
        if (entry.ReceivableId != id || entry.PartNumber != part || entry.ActorId != access.User.Id || day.HasValue && entry.ReceivedOn != day || entry.Amount != amount
            || entry.Method != method || entry.Reference != reference || entry.ReversesId != original || entry.CashAccountId != account)
            throw new ConcurrentEdit("Identificador de baixa já utilizado.");
        return true;
    }

    private async Task<PayableOperation> RecordAsync(WorkshopReceivable row, WorkshopReceivablePart part, List<WorkshopReceivablePart> parts,
        Guid operation, DateOnly day, decimal amount, string method,
        string reference, Guid? original, Guid? account, RentalReceiptAllocation? allocation, decimal remaining, CancellationToken ct)
    {
        if (product.Slug is "extintores" or "agua-e-gas" or "locacao") await WorkshopCash.RequireOpenDayAsync(db, Company, Branch, day, ct);
        var principal = allocation?.Principal ?? amount;
        row.Received += principal;
        part.Received += principal;
        if (allocation is not null)
        {
            part.ClosedPrincipalCharges = part.Received == part.Amount ? remaining : 0m;
            row.ClosedPrincipalCharges = parts.Sum(item => item.ClosedPrincipalCharges);
        }
        row.DueOn = parts.Where(item => item.Received < item.Amount || item.ClosedPrincipalCharges > 0).Select(item => (DateOnly?)item.DueOn).Min()
            ?? parts.Max(item => item.DueOn);
        row.ActivityRecorded = true;
        row.Version++;
        var waterReceipt = IsWater && !original.HasValue;
        var footer = waterReceipt ? (await WorkshopCommercialSettings.ReadAsync(db, access, ct)).ReceiptFooter : null;
        var waterBrand = waterReceipt ? await WaterDocumentBrand.CurrentVersionAsync(db, Company, ct) : null;
        db.WorkshopReceiptPayments.Add(new WorkshopReceiptPayment { Id = operation, CompanyId = Company, BranchId = Branch, ReceivableId = row.Id, PartNumber = part.Number,
            ActorId = access.User.Id, ReceivedOn = day, Created = DateTimeOffset.UtcNow, Amount = amount, Method = method, Reference = reference,
            ReversesId = original, CompanyName = access.Unit.Company, BranchName = access.Unit.Branch, ActorName = access.User.Name, CashAccountId = account,
            PrincipalAmount = allocation?.Principal, PenaltyAmount = allocation?.Penalty, LateInterestAmount = allocation?.Interest,
            ReceiptFooter = footer, WaterBrandVersion = waterBrand });
        audit.Log(row.Id, original.HasValue ? "oficina.recebivel_estornar" : "oficina.recebivel_baixar", detail: $"Parcela {part.Number}");
        await db.SaveChangesAsync(ct);
        return new(operation, false);
    }

    private static ReceivableRow View(WorkshopReceivable row, ushort? order, DateOnly today)
    {
        var cancelled = row.CancelledAt.HasValue;
        var status = State(cancelled, row.DueOn, row.Amount, row.Received, today, row.ClosedPrincipalCharges);
        return new(row.Id, RecordCode.Format(row.SequenceNumber, Prefix), row.ClientUnitId, row.ClientName,
            row.OrderId, order.HasValue ? RecordCode.Format(order.Value, RecordCode.OrderPrefix) : null, row.Description, row.Reference,
            row.ExpectedMethod, row.IssuedOn, row.DueOn, row.Amount, row.Received, cancelled ? 0 : row.Amount - row.Received,
            status, cancelled, row.CancelReason, row.ActivityRecorded, row.Version);
    }

    private static ReceivablePartRow Part(WorkshopReceivablePart row, bool cancelled, DateOnly today) => new(row.Number, row.DueOn, row.Amount,
        row.Received, cancelled ? 0 : row.Amount - row.Received, State(cancelled, row.DueOn, row.Amount, row.Received, today, row.ClosedPrincipalCharges));

    private static string State(bool cancelled, DateOnly due, decimal amount, decimal received, DateOnly today, decimal closedPrincipalCharges = 0) =>
        cancelled ? WorkshopPayables.Cancelled : received >= amount && closedPrincipalCharges == 0 ? WorkshopPayables.Settled : due < today ? WorkshopPayables.Overdue :
        received > 0 ? WorkshopPayables.Partial : Open;

    internal static async Task<string> ClientNameAsync(TonniDb db, Guid company, Guid branch, Guid id, bool allowInactive, CancellationToken ct) =>
        await (from unit in db.ClientUnits.AsNoTracking()
               where unit.CompanyId == company && unit.BranchId == branch && unit.Id == id && (allowInactive || unit.Active)
               join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
               select client.Name).SingleOrDefaultAsync(ct) ?? throw new InvalidData("Selecione um cliente da filial.");

    private static void ValidateMoney(decimal value)
    {
        if (value is <= 0 or > 999_999_999_999m || value != decimal.Round(value, 2))
            throw new InvalidData("Informe um valor positivo com até duas casas decimais.");
    }

    private static void Check(WorkshopReceivable row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.CancelledAt.HasValue) throw new InvalidData("A cobrança está cancelada.");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private async Task<WorkshopReceivable> FindAsync(Guid id, CancellationToken ct) =>
        await DbScope.WorkshopReceivableForUpdateAsync(db, Company, Branch, id, false, ct) ?? throw new MissingRecord();

    private Task<List<WorkshopReceivablePart>> LockedPartsAsync(Guid id, CancellationToken ct) =>
        DbScope.WorkshopReceivablePartsForUpdateAsync(db, Company, Branch, id, ct);
}
