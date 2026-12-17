using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateClosingInput(Guid Operation, Guid Client, DateOnly? From, DateOnly? To, Guid[]? Orders,
    decimal Amount, DateOnly Due, string? Description);
public sealed record ClimateClosingClient(Guid Id, string Name, int Ready);
public sealed record ClimateClosingCandidate(Guid Id, ushort Sequence, string Title, DateTimeOffset Completed, decimal Amount)
{
    public string Code => RecordCode.Format(Sequence, RecordCode.OrderPrefix);
    public DateOnly Day => ClimateAgenda.LocalDay(Completed);
}

internal sealed record ClimateOutstandingOrderBill
{
    public Guid OrderId { get; init; }
    public Guid BillId { get; init; }
    public ushort Number { get; init; }
}

public sealed record ClimateClosingOptions(IReadOnlyList<ClimateClosingClient> Clients, Guid? Client, string? ClientName,
    IReadOnlyList<ClimateClosingCandidate> Orders, bool More);
public sealed record ClimateClosingView(DateOnly? From, DateOnly? To, IReadOnlyList<ClimateClosingCandidate> Orders)
{
    public decimal OriginalTotal => Orders.Sum(row => row.Amount);
}

public sealed partial class ClimateBilling
{
    public const string ClosingPath = "/recebimentos/fechamento";
    public const string ClosingCategory = "Fechamento do mês";
    public const int ClosingLimit = 100;

    public bool MayCloseOrders => Manage && MayViewOrders;

    private void RequireClosing()
    {
        Require(true);
        access.Require(Permission.Operations);
    }

    internal IQueryable<WorkOrder> EligibleOrders(DateOnly? from, DateOnly? to)
    {
        if (from.HasValue && from.Value.Year is < 2000 or > 2100 || to.HasValue && to.Value.Year is < 2000 or > 2100 || to < from)
            throw new InvalidData("Confira as datas de conclusão.");
        var orders = Scope(db.Orders).AsNoTracking().Where(order => !order.Archived && order.Closed != null && order.Amount > 0);
        var written = Scope(db.ClimateBills).AsNoTracking().Where(bill => bill.Kind == Income && bill.OrderId != null);
        var linked = Scope(db.ClimateClosingOrders).AsNoTracking().Where(row => row.Active);
        if (from is DateOnly first)
        {
            var start = ClimateAgenda.StartOfLocalDay(first);
            orders = orders.Where(row => row.Closed >= start);
        }
        if (to is DateOnly last)
        {
            var stop = ClimateAgenda.StartOfLocalDay(last.AddDays(1));
            orders = orders.Where(row => row.Closed < stop);
        }
        var clients = Scope(db.ClientUnits).AsNoTracking().Where(row => row.Active);
        return orders.Where(order => clients.Any(client => client.Id == order.ClientUnitId)
            && !written.Any(bill => bill.OrderId == order.Id) && !linked.Any(link => link.OrderId == order.Id));
    }

    internal IQueryable<ClimateOutstandingOrderBill> OutstandingOrderBills()
    {
        Require();
        var due = Scope(db.ClimateBills).AsNoTracking().Where(row => row.Kind == Income && row.Cancelled == null && row.Settled < row.Amount);
        var individual = due.Where(row => row.OrderId.HasValue).Select(row => new ClimateOutstandingOrderBill
        {
            OrderId = row.OrderId!.Value, BillId = row.Id, Number = row.SequenceNumber
        });
        var closing = from link in Scope(db.ClimateClosingOrders).AsNoTracking()
                      join bill in due on link.BillId equals bill.Id
                      where link.Active
                      select new ClimateOutstandingOrderBill { OrderId = link.OrderId, BillId = bill.Id, Number = bill.SequenceNumber };
        return individual.Concat(closing);
    }

    public async Task<ClimateClosingOptions> ClosingOptionsAsync(Guid? client, DateOnly? from, DateOnly? to, CancellationToken ct,
        Guid[]? selected = null)
    {
        RequireClosing();
        var eligible = EligibleOrders(from, to);
        selected ??= [];
        if (selected.Length > ClosingLimit || selected.Contains(Guid.Empty) || selected.Distinct().Count() != selected.Length)
            throw new InvalidData($"Selecione até {ClosingLimit} ordens sem repetições.");
        var clients = await (from order in eligible
                             join unit in Scope(db.ClientUnits).AsNoTracking() on order.ClientUnitId equals unit.Id
                             join item in db.Clients.AsNoTracking() on unit.ClientId equals item.Id
                             where unit.Active
                             group order by new { unit.Id, item.Name } into rows
                             orderby rows.Key.Name, rows.Key.Id
                             select new ClimateClosingClient(rows.Key.Id, rows.Key.Name, rows.Count())).ToArrayAsync(ct);
        var name = client is Guid id ? await ClientNameAsync(db, Company, Branch, id, false, ct) : null;
        var orders = client is Guid customer
            ? await eligible.Where(row => row.ClientUnitId == customer)
                .OrderByDescending(row => selected.Contains(row.Id)).ThenBy(row => row.Closed).ThenBy(row => row.SequenceNumber).Take(ClosingLimit + 1)
                .Select(row => new ClimateClosingCandidate(row.Id, row.SequenceNumber, row.Title, row.Closed!.Value, row.Amount)).ToArrayAsync(ct)
            : [];
        audit.Log(client ?? Branch, "clima.financeiro_consultar_fechamento");
        await db.SaveChangesAsync(ct);
        return new(clients, client, name, orders.Take(ClosingLimit).ToArray(), orders.Length > ClosingLimit);
    }

    public async Task<Guid> CloseOrdersAsync(ClimateClosingInput input, CancellationToken ct)
    {
        RequireClosing();
        await LockAsync(ct);
        ValidateMoney(input.Amount);
        var selected = input.Orders ?? [];
        if (input.Operation == Guid.Empty || input.Client == Guid.Empty || input.Due.Year is < 2000 or > 2100)
            throw new InvalidData("Informe o cliente, o vencimento e a identificação do envio.");
        if (selected.Length is 0 or > ClosingLimit || selected.Contains(Guid.Empty) || selected.Distinct().Count() != selected.Length)
            throw new InvalidData($"Selecione de 1 a {ClosingLimit} ordens sem repetições.");
        var description = CompanyService.Text(input.Description, "Descrição", 180, false);
        if (description.Length == 0) description = ClosingCategory;
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            input.Client, input.From, input.To, Amount = input.Amount.ToString("0.00", CultureInfo.InvariantCulture),
            input.Due, Description = description, Orders = selected.Order().ToArray()
        })));
        var previous = await Scope(db.ClimateClosings).AsNoTracking().SingleOrDefaultAsync(row => row.BillId == input.Operation, ct);
        if (previous is not null)
        {
            if (previous.Submission == fingerprint) return previous.BillId;
            throw new ConcurrentEdit("Este identificador já foi usado em outro fechamento.");
        }
        if (await Scope(db.ClimateBills).AnyAsync(row => row.Id == input.Operation, ct))
            throw new ConcurrentEdit("Este identificador já foi usado em outro lançamento.");

        var name = await ClientNameAsync(db, Company, Branch, input.Client, false, ct);
        var orders = await EligibleOrders(input.From, input.To).Where(row => row.ClientUnitId == input.Client && selected.Contains(row.Id)).ToArrayAsync(ct);
        if (orders.Length != selected.Length)
            throw new ConcurrentEdit("Uma ou mais ordens saíram da seleção disponível. Consulte as ordens concluídas deste cliente.");
        var id = input.Operation;
        db.ClimateBills.Add(new ClimateBill
        {
            Id = id, CompanyId = Company, BranchId = Branch, ClientUnitId = input.Client, ClientName = name,
            Kind = Income, Category = ClosingCategory, Description = description, Amount = input.Amount, DueOn = input.Due, IssuedOn = Today
        });
        db.ClimateClosings.Add(new ClimateClosing { BillId = id, CompanyId = Company, BranchId = Branch, From = input.From,
            To = input.To, Submission = fingerprint });
        foreach (var order in orders)
        {
            db.ClimateClosingOrders.Add(new ClimateClosingOrder { CompanyId = Company, BranchId = Branch, BillId = id,
                OrderId = order.Id, SequenceNumber = order.SequenceNumber, Title = order.Title, Completed = order.Closed!.Value,
                OriginalAmount = order.Amount });
        }
        audit.Log(id, "clima.financeiro_fechar_ordens");
        await db.SaveChangesAsync(ct);
        return id;
    }

    public async Task<Guid?> ClosingBillForOrderAsync(Guid order, CancellationToken ct)
    {
        Require();
        return await Scope(db.ClimateClosingOrders).AsNoTracking().Where(row => row.OrderId == order && row.Active)
            .Select(row => (Guid?)row.BillId).SingleOrDefaultAsync(ct);
    }

    private async Task<ClimateClosingView?> ReadClosingAsync(Guid bill, CancellationToken ct)
    {
        var closing = await Scope(db.ClimateClosings).AsNoTracking().SingleOrDefaultAsync(row => row.BillId == bill, ct);
        if (closing is null) return null;
        var orders = await Scope(db.ClimateClosingOrders).AsNoTracking().Where(row => row.BillId == bill)
            .OrderBy(row => row.Completed).ThenBy(row => row.SequenceNumber)
            .Select(row => new ClimateClosingCandidate(row.OrderId, row.SequenceNumber, row.Title, row.Completed, row.OriginalAmount)).ToArrayAsync(ct);
        return new(closing.From, closing.To, orders);
    }

    private async Task ReconcileClosingStateAsync(Guid bill, bool cancel, CancellationToken ct)
    {
        var rows = await Scope(db.ClimateClosingOrders).Where(row => row.BillId == bill).ToArrayAsync(ct);
        if (rows.Length == 0) return;
        access.Require(Permission.Operations);
        if (cancel && await Scope(db.FiscalDrafts).AnyAsync(row => row.ReceivableId == bill && row.ArchivedAt == null, ct))
            throw new InvalidData("Arquive a preparação fiscal vinculada antes de cancelar este fechamento.");
        var orders = rows.Select(row => row.OrderId).ToArray();
        if (!cancel && (await Scope(db.ClimateClosingOrders).AnyAsync(row => row.Active && row.BillId != bill && orders.Contains(row.OrderId), ct)
            || await Scope(db.ClimateBills).AnyAsync(row => row.Kind == Income && row.OrderId.HasValue && orders.Contains(row.OrderId.Value), ct)))
            throw new ConcurrentEdit("Uma das ordens já foi usada em outra cobrança.");
        foreach (var row in rows) row.Active = !cancel;
    }
}
