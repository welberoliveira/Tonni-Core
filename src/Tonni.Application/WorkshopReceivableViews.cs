using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ReceivableAgingBand(string Name, int Count, decimal Balance,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? LateCharges = null);
public sealed record ReceivablePaymentPreview(int Part, DateOnly ReceivedOn, decimal Amount, decimal CurrentBalance, decimal RemainingBalance, string Method,
    string? CashAccount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RentalLateChargeBalance? Charges = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RentalReceiptAllocation? Allocation = null);
public sealed record ReceivableClientBalance(string Client, decimal Open, decimal Overdue, decimal Received);

public sealed partial class WorkshopReceivables
{
    public static IReadOnlyList<string> Categories { get; } = [PestBilling.Service, PestBilling.Recurring];
    private IQueryable<PestReceivableOrigin> PestOrigins => db.PestReceivableOrigins.AsNoTracking()
        .Where(row => row.CompanyId == Company && row.BranchId == Branch);

    private IQueryable<WaterCounterSale> CounterSales => db.WaterCounterSales.AsNoTracking()
        .Where(row => row.CompanyId == Company && row.BranchId == Branch && row.ReceivableId != null);

    private Task<bool> IsCounterSaleAsync(Guid id, CancellationToken ct) => IsWater
        ? CounterSales.AnyAsync(row => row.ReceivableId == id, ct) : Task.FromResult(false);

    private async Task<Dictionary<Guid, CounterSaleReference>> CounterSalesAsync(Guid[] ids, CancellationToken ct)
    {
        if (!IsWater || ids.Length == 0) return [];
        var rows = await CounterSales.Where(row => ids.Contains(row.ReceivableId!.Value))
            .Select(row => new { row.Id, row.ReceivableId, row.SequenceNumber, row.ActorId }).ToListAsync(ct);
        return rows.ToDictionary(row => row.ReceivableId!.Value, row => new CounterSaleReference(row.Id, WaterCounterSales.Code(row.SequenceNumber),
            MayReadOrders && (access.Unit.Administrator || row.ActorId == access.User.Id)));
    }

    internal static Guid AddCounterSale(TonniDb db, WaterCounterSale sale)
    {
        var due = sale.DueOn!.Value;
        var row = new WorkshopReceivable { CompanyId = sale.CompanyId, BranchId = sale.BranchId, ClientUnitId = sale.ClientUnitId!.Value,
            ClientName = sale.ClientName, Description = CompanyService.Text($"Venda de balcão · {sale.ProductName}", "Descrição", 250),
            Reference = WaterCounterSales.Title, ExpectedMethod = sale.Method, IssuedOn = sale.Day, DueOn = due, Amount = sale.Total };
        db.WorkshopReceivables.Add(row);
        db.WorkshopReceivableParts.Add(NewPart(row, 1, new(due, row.Amount)));
        return row.Id;
    }

    public Task<PestBillingContract[]> PestContractsAsync(CancellationToken ct)
    {
        Require(manage: true);
        if (!IsPest) throw new MissingRecord();
        access.Require(Permission.Operations);
        return PestBilling.ContractsAsync(db, Company, Branch, ct);
    }

    public async Task<PestVisitCharge?> PestVisitChargeAsync(Guid visitId, CancellationToken ct)
    {
        if (!IsPest || !MayCreate) return null;
        var visit = await db.PestVisits.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == Company && row.BranchId == Branch
            && row.Id == visitId && row.Kind == PestVisits.Recurring && row.Completed != null && row.Cancelled == null && row.IntervalDays != null, ct);
        if (visit is null) return null;
        var order = await Orders.SingleOrDefaultAsync(row => row.Id == visit.OrderId && row.Closed != null && !row.Archived, ct);
        if (order is null) return null;
        var servedOn = ClimateAgenda.LocalDay(visit.Starts);
        var through = await PestRecurringContracts.EndDateAsync(db, Company, Branch, visit.OrderId, ct);
        if (through.HasValue && servedOn > through.Value) return null;
        var period = PestBilling.Month(servedOn);
        var existing = await PestOrigins.Where(row => row.OrderId == order.Id && row.Period == period)
            .Select(row => (Guid?)row.ReceivableId).SingleOrDefaultAsync(ct);
        var quote = await PestCommercial.ForOrderAsync(db, order, ct);
        return new(visit.Id, order.Id, visit.ClientUnitId, visit.Client, visit.Contract, visit.Site, period, existing, quote?.Amount);
    }

    private IQueryable<WorkshopReceivable> FilteredTitles(string? search, string? category)
    {
        if (!string.IsNullOrWhiteSpace(category) && (!IsPest || !Categories.Contains(category)))
            throw new InvalidData("Selecione uma categoria válida.");
        var text = CompanyService.Text(search, "Busca", 150, false);
        var rows = Titles;
        if (text.Length > 0)
        {
            var number = RecordCode.Parse(text, Prefix).GetValueOrDefault();
            var order = RecordCode.Parse(text, RecordCode.OrderPrefix).GetValueOrDefault();
            if (IsPest)
                rows = rows.Where(row => row.SequenceNumber == number || row.ClientName.Contains(text) || row.Description.Contains(text) || row.Reference.Contains(text)
                || (from origin in PestOrigins join operation in Orders on origin.OrderId equals operation.Id
                              where origin.ReceivableId == row.Id && (origin.Contract.Contains(text) || operation.SequenceNumber == order)
                              select origin).Any());
            else if (IsWater && RecordCode.Parse(text, WaterCounterSales.Prefix) is ushort counter)
                rows = rows.Where(row => CounterSales.Any(sale => sale.ReceivableId == row.Id && sale.SequenceNumber == counter));
            else if (IsRental) rows = RentalSearch(rows, text, number, order);
            else if (IsSecurity)
                rows = rows.Where(row => row.SequenceNumber == number || row.ClientName.Contains(text) || row.Description.Contains(text) || row.Reference.Contains(text)
                    || SecurityOrigins.Any(origin => origin.ReceivableId == row.Id && (origin.Code == text || origin.Site.Contains(text))));
            else rows = rows.Where(row => row.SequenceNumber == number || row.ClientName.Contains(text) || row.Description.Contains(text) || row.Reference.Contains(text));
        }
        if (category == PestBilling.Service) rows = rows.Where(row => !PestOrigins.Any(source => source.ReceivableId == row.Id && source.Period != null));
        if (category == PestBilling.Recurring) rows = rows.Where(row => PestOrigins.Any(source => source.ReceivableId == row.Id && source.Period != null));
        return rows;
    }

    private async Task<Dictionary<Guid, PestBillingReference>> OriginsAsync(Guid[] titles, CancellationToken ct)
    {
        if (!IsPest || titles.Length == 0) return [];
        var rows = await PestOrigins.Where(row => titles.Contains(row.ReceivableId)).ToArrayAsync(ct);
        return rows.ToDictionary(row => row.ReceivableId, row => new PestBillingReference(row.OrderId, row.Contract, row.ServedOn, row.Period, row.VisitId));
    }

    public async Task<IReadOnlyList<ReceivableAgingBand>> AgingAsync(string? search, string? category, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        Require();
        if (!IsPest && !IsRental) throw new MissingRecord();
        if (to < from) throw new InvalidData("Confira o período de vencimento.");
        var today = WorkshopPayables.Today;
        var recent = today.AddDays(-30);
        var middle = today.AddDays(-60);
        var old = today.AddDays(-90);
        var titles = FilteredTitles(search, category).Where(row => row.CancelledAt == null);
        var parts = IsRental ? Parts.Where(row => row.Received < row.Amount || row.ClosedPrincipalCharges > 0)
            : Parts.Where(row => row.Received < row.Amount);
        parts = parts.Where(row => row.DueOn < today);
        if (from.HasValue) parts = parts.Where(row => row.DueOn >= from);
        if (to.HasValue) parts = parts.Where(row => row.DueOn <= to);
        var stats = await (from part in parts join title in titles on part.ReceivableId equals title.Id
                           group part by part.DueOn >= recent ? 0 : part.DueOn >= middle ? 1 : part.DueOn >= old ? 2 : 3 into bands
                           select new { Index = bands.Key, Count = bands.Count(), Balance = bands.Sum(part => part.Amount - part.Received) })
            .ToDictionaryAsync(row => row.Index, ct);
        var chargesByBand = new decimal[4];
        if (IsRental)
        {
            var charged = await (from part in parts join title in titles on part.ReceivableId equals title.Id
                                 where title.RentalChargeTerms != null select new { Part = part, Title = title }).ToListAsync(ct);
            foreach (var batch in charged.GroupBy(item => item.Title.Id).Chunk(300))
            {
                var ids = batch.Select(group => group.Key).ToArray();
                var movements = (await Payments.Where(payment => ids.Contains(payment.ReceivableId)).ToListAsync(ct))
                    .ToLookup(payment => (payment.ReceivableId, payment.PartNumber));
                foreach (var group in batch)
                {
                    var terms = RentalLateCharges.ReadSnapshot(group.First().Title)!;
                    foreach (var item in group)
                    {
                        var part = item.Part;
                        var current = RentalLateCharges.Calculate(terms, part, movements[(part.ReceivableId, part.Number)], today);
                        var index = part.DueOn >= recent ? 0 : part.DueOn >= middle ? 1 : part.DueOn >= old ? 2 : 3;
                        chargesByBand[index] += current.Penalty + current.Interest;
                    }
                }
            }
        }
        string[] names = ["1 a 30 dias", "31 a 60 dias", "61 a 90 dias", "Mais de 90 dias"];
        return names.Select((name, index) => new ReceivableAgingBand(name, stats.GetValueOrDefault(index)?.Count ?? 0,
            stats.GetValueOrDefault(index)?.Balance ?? 0, IsRental ? chargesByBand[index] : null)).ToArray();
    }

    public async Task<ReceivablePaymentPreview> PreviewPaymentAsync(Guid id, ReceivablePaymentInput input, CancellationToken ct)
    {
        Require(manage: true);
        PaymentReference(input);
        var row = await Titles.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var parts = await Parts.Where(item => item.ReceivableId == id).ToListAsync(ct);
        var part = SelectPart(parts, input.PartNumber);
        var (charges, allocation) = await CalculatePaymentAsync(row, part, input, ct);
        if (IsWater || IsRental) await WorkshopCash.RequireOpenDayAsync(db, Company, Branch, input.ReceivedOn, ct);
        var current = charges?.Total ?? (part.Amount - part.Received);
        var account = IsRental ? await RentalCashAccounts.NameAsync(db, Company, Branch, input.CashAccountId, true, ct) : null;
        return new(part.Number, input.ReceivedOn, input.Amount, current, current - input.Amount, input.Method!, account, charges, allocation);
    }

    public async Task<ReceivableClientBalance> ClientBalanceAsync(Guid client, CancellationToken ct)
    {
        Require();
        if (!HasClientBalance) throw new MissingRecord();
        var name = await ClientNameAsync(db, Company, Branch, client, allowInactive: true, ct);
        var today = WorkshopPayables.Today;
        var result = await (from title in Titles
            join part in Parts on title.Id equals part.ReceivableId
            where title.ClientUnitId == client && title.CancelledAt == null
            group part by title.ClientUnitId into all
            select new { Open = all.Sum(row => row.Amount - row.Received),
                Overdue = all.Sum(row => row.DueOn < today ? row.Amount - row.Received : 0m), Received = all.Sum(row => row.Received) })
            .SingleOrDefaultAsync(ct);
        audit.Log(client, IsRental ? "locacao.recebiveis_cliente" : "agua.recebiveis_cliente");
        await db.SaveChangesAsync(ct);
        return new(name, result?.Open ?? 0, result?.Overdue ?? 0, result?.Received ?? 0);
    }

    private static string PaymentReference(ReceivablePaymentInput input)
    {
        ValidateMoney(input.Amount);
        if (input.Operation == Guid.Empty || input.Method is null || !WorkshopPayables.Methods.Contains(input.Method))
            throw new InvalidData("Informe a forma e os dados do recebimento.");
        return CompanyService.Text(input.Reference, "Referência do recebimento", 150, false);
    }

    private static WorkshopReceivablePart SelectPart(List<WorkshopReceivablePart> parts, int? number)
    {
        if (!number.HasValue && parts.Count != 1) throw new InvalidData("Selecione a parcela do recebimento.");
        return parts.SingleOrDefault(item => item.Number == (number ?? 1)) ?? throw new MissingRecord();
    }

    private async Task<(RentalLateChargeBalance? Charges, RentalReceiptAllocation? Allocation)> CalculatePaymentAsync(
        WorkshopReceivable row, WorkshopReceivablePart part, ReceivablePaymentInput input, CancellationToken ct)
    {
        Check(row, input.Version);
        if (input.ReceivedOn < row.IssuedOn || input.ReceivedOn > WorkshopPayables.Today)
            throw new InvalidData("A data da baixa deve estar entre a emissão da cobrança e hoje.");
        if (!IsRental || RentalLateCharges.ReadSnapshot(row) is not { } terms)
        {
            if (input.Amount > part.Amount - part.Received) throw new InvalidData("O recebimento supera o saldo da parcela.");
            return (null, null);
        }
        var movements = await Payments.Where(payment => payment.ReceivableId == row.Id && payment.PartNumber == part.Number).ToListAsync(ct);
        if (movements.Any(payment => payment.ReceivedOn > input.ReceivedOn))
            throw new InvalidData("Informe uma data igual ou posterior ao último movimento da parcela.");
        var charges = RentalLateCharges.Calculate(terms, part, movements, input.ReceivedOn);
        return (charges, RentalLateCharges.Allocate(charges, input.Amount));
    }
}
