using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterSupplyInput(Guid Operation, Guid Client, Guid Product, Guid? Loan, int Quantity,
    string? UnitPrice, string? DeliveryFee, string? PeriodAmount, string? BillingPeriod, DateOnly FirstBilling,
    DateOnly StartsOn, DateOnly EndsOn, string? Terms, int Version = 0);
public sealed record WaterSupplyChoice(Guid Id, string Code, string Client, Guid ClientId, DateOnly StartsOn, DateOnly EndsOn);
public sealed record WaterSupplyView(WaterSupplyContract Item, string Status, DateOnly? NextBilling, WaterPriceTotals Delivery)
{
    public string Code => WaterSupplyContracts.Code(Item);
}
public sealed record WaterSupplyPage(IReadOnlyList<WaterSupplyView> Items, bool More);
public sealed record WaterSupplyOrderRow(Guid Id, string Number, DateOnly DeliveryDay, int ContractVersion, bool Archived, DateTimeOffset? Closed);
public sealed record WaterSupplyOrderPage(IReadOnlyList<WaterSupplyOrderRow> Items, bool More);

public sealed partial class WaterSupplyContracts(TonniDb db, Access access, AccessService audit, WaterInventory inventory, WaterVessels vessels)
{
    public const string Title = "Contratos de fornecimento";
    public const string Prefix = "CF";
    public const string Draft = "Rascunho";
    public const string Future = "Programado";
    public const string Active = "Vigente";
    public const string Expired = "Vencido";
    public const string Closed = "Encerrado";
    public const string Weekly = "Semanal";
    public const string Fortnightly = "Quinzenal";
    public const string Monthly = "Mensal";
    public static IReadOnlyList<string> Statuses { get; } = [Draft, Future, Active, Expired, Closed];
    public static IReadOnlyList<string> Periods { get; } = [Weekly, Fortnightly, Monthly];
    private IQueryable<WaterSupplyContract> Rows => inventory.Local(db.WaterSupplyContracts);

    public void Require()
    {
        inventory.Require(manage: true);
        access.Require(Permission.Finance);
    }

    public async Task<WaterSupplyPage> ListAsync(string? search, Guid? client, string? status, int page, CancellationToken ct)
    {
        Require();
        var rows = Rows.AsNoTracking();
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, Prefix).GetValueOrDefault();
            rows = rows.Where(row => row.SequenceNumber == code || row.ClientName.Contains(term) || row.ProductName.Contains(term));
        }
        if (client.HasValue) rows = rows.Where(row => row.ClientUnitId == client);
        var today = WaterPricing.Today;
        rows = status switch
        {
            Draft => rows.Where(row => row.Published == null && row.Closed == null),
            Future => rows.Where(row => row.Published != null && row.Closed == null && row.StartsOn > today),
            Active => rows.Where(row => row.Published != null && row.Closed == null && row.StartsOn <= today && row.EndsOn >= today),
            Expired => rows.Where(row => row.Published != null && row.Closed == null && row.EndsOn < today),
            Closed => rows.Where(row => row.Closed != null),
            null or "" => rows,
            _ => throw new InvalidData("Selecione uma situação de contrato válida.")
        };
        var items = await rows.OrderByDescending(row => row.SequenceNumber).Skip(WaterVessels.Offset(page)).Take(WaterInventory.PageSize + 1)
            .Select(row => new { Contract = row, LastPeriod = db.WaterSupplyCharges.Where(charge => charge.CompanyId == row.CompanyId
                && charge.BranchId == row.BranchId && charge.ContractId == row.Id).Max(charge => (DateOnly?)charge.Period) }).ToListAsync(ct);
        return new(items.Take(WaterInventory.PageSize).Select(row => View(row.Contract, today, row.LastPeriod)).ToArray(), items.Count > WaterInventory.PageSize);
    }

    public async Task<WaterSupplyView> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await FindAsync(id, ct, tracking: false);
        return View(row, WaterPricing.Today, await WaterSupplyBilling.LastPeriodAsync(db, row, ct));
    }

    public async Task<WaterSupplyOrderPage> OrdersAsync(Guid id, int page, CancellationToken ct)
    {
        Require();
        if (!await Rows.AnyAsync(row => row.Id == id, ct)) throw new MissingRecord();
        var query = from link in inventory.Local(db.WaterSupplyOrders).AsNoTracking()
                    join order in inventory.Local(db.Orders).AsNoTracking() on link.OrderId equals order.Id
                    where link.ContractId == id
                    orderby link.DeliveryDay descending
                    select new { link, order };
        var list = await query.Skip(WaterVessels.Offset(page)).Take(WaterInventory.PageSize + 1).ToListAsync(ct);
        return new(list.Take(WaterInventory.PageSize).Select(row => new WaterSupplyOrderRow(row.order.Id, row.order.Number,
            row.link.DeliveryDay, row.link.ContractVersion, row.order.Archived, row.order.Closed)).ToArray(), list.Count > WaterInventory.PageSize);
    }

    public async Task<WaterSupplyView> PreviewAsync(WaterSupplyInput input, CancellationToken ct)
    {
        Require();
        var row = new WaterSupplyContract();
        await FillAsync(row, input, ct);
        return View(row, WaterPricing.Today);
    }

    public async Task<Guid> SaveAsync(Guid? id, WaterSupplyInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique a operação de cadastro.");
        var stamp = WaterVessels.Hash(input with { Version = 0 });
        if (!id.HasValue)
        {
            var previous = await Rows.AsNoTracking().SingleOrDefaultAsync(row => row.CreatedBy == access.User.Id && row.CreateOperation == input.Operation, ct);
            if (previous is not null)
            {
                if (previous.CreateStamp != stamp) throw new ConcurrentEdit("Identificador já usado para outro contrato.");
                return previous.Id;
            }
        }
        var row = id.HasValue ? await FindAsync(id.Value, ct) : new WaterSupplyContract { CompanyId = access.CompanyId,
            BranchId = access.BranchId, CreatedBy = access.User.Id, CreateOperation = input.Operation, CreateStamp = stamp };
        if (id.HasValue) CheckDraft(row, input.Version);
        await FillAsync(row, input, ct);
        if (id.HasValue) row.Version++;
        else db.WaterSupplyContracts.Add(row);
        audit.Log(row.Id, id.HasValue ? "agua.fornecimento_editar" : "agua.fornecimento_criar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task PublishAsync(Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        CheckDraft(row, version);
        if (row.EndsOn < WaterPricing.Today) throw new InvalidData("Atualize a vigência antes de ativar um contrato vencido.");
        (row.ClientName, row.ProductName) = await ActivePartiesAsync(row.ClientUnitId, row.ProductId, row.LoanId, ct);
        row.Published = DateTimeOffset.UtcNow;
        row.WaterBrandVersion = await WaterDocumentBrand.CurrentVersionAsync(db, row.CompanyId, ct);
        row.Version++;
        audit.Log(id, "agua.fornecimento_ativar");
        await db.SaveChangesAsync(ct);
    }

    public async Task CloseAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Closed.HasValue) throw new InvalidData("Este contrato já foi encerrado.");
        row.CloseReason = CompanyService.Text(reason, "Motivo do encerramento", 300);
        row.Closed = DateTimeOffset.UtcNow;
        row.BillingOwnerId = null;
        row.BillingJobId = null;
        row.Version++;
        audit.Log(id, "agua.fornecimento_encerrar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<(byte[] Content, string Name)> DocumentAsync(Guid id, CancellationToken ct)
    {
        var row = (await GetAsync(id, ct)).Item;
        if (!row.Published.HasValue) throw new InvalidData("Ative o contrato para emitir o documento.");
        var brand = await WaterDocumentBrand.ForVersionAsync(db, row.CompanyId, row.WaterBrandVersion, access.Unit.Company, ct);
        var document = RenderDocument(row, brand);
        audit.Log(id, "agua.fornecimento_documento");
        await db.SaveChangesAsync(ct);
        return document;
    }

    internal static (byte[] Content, string Name) RenderDocument(WaterSupplyContract row, ReportBrand? brand)
    {
        var code = Code(row);
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        var delivery = WaterPricing.Totals(row.UnitPrice, row.DeliveryFee, row.Quantity);
        var content = PdfReport.Create("Contrato de fornecimento",
        [
            $"Contrato {code}", $"Cliente: {row.ClientName}", $"Produto: {row.ProductName}",
            $"Vigência: {row.StartsOn:dd/MM/yyyy} a {row.EndsOn:dd/MM/yyyy}",
            $"Quantidade por entrega: {row.Quantity}", $"Preço unitário: {row.UnitPrice.ToString("C", pt)}",
            $"Taxa por entrega: {row.DeliveryFee.ToString("C", pt)}", $"Total por entrega: {delivery.Total.ToString("C", pt)}",
            $"Faturamento: {row.BillingPeriod}, a partir de {row.FirstBilling:dd/MM/yyyy}",
            $"Valor pactuado por período: {row.PeriodAmount.ToString("C", pt)}", "", row.Terms, "",
            "Assinatura da distribuidora: ____________________", "Assinatura do cliente: ____________________"
        ], brand: brand);
        return (content, code + ".pdf");
    }

    public async Task<IReadOnlyList<WaterLoanView>> LoansAsync(Guid client, CancellationToken ct)
    {
        Require();
        var list = await inventory.Local(db.WaterVesselLoans).AsNoTracking()
            .Where(row => row.ClientUnitId == client && row.Issued != null)
            .OrderBy(row => row.Returned == row.Quantity).ThenByDescending(row => row.SequenceNumber).ToListAsync(ct);
        return list.Select(row => new WaterLoanView(row, row.Returned == row.Quantity ? WaterLoans.Closed
            : row.Due < WaterPricing.Today ? WaterLoans.Late : WaterLoans.Open)).ToArray();
    }

    internal static string Code(WaterSupplyContract row) => RecordCode.Format(row.SequenceNumber, Prefix);

    private static WaterSupplyView View(WaterSupplyContract row, DateOnly today, DateOnly? lastPeriod = null)
    {
        var status = row.Closed.HasValue ? Closed : !row.Published.HasValue ? Draft
            : row.StartsOn > today ? Future : row.EndsOn < today ? Expired : Active;
        var next = status is Active or Future ? NextBilling(row.FirstBilling, row.BillingPeriod, today) : row.FirstBilling;
        if (row.BillingFrom.HasValue) next = WaterSupplyBilling.Next(row, lastPeriod);
        else if (status is Closed or Expired || next > row.EndsOn) next = null;
        return new(row, status, next,
            WaterPricing.Totals(row.UnitPrice, row.DeliveryFee, row.Quantity));
    }

    internal static DateOnly? NextBilling(DateOnly start, string period, DateOnly day)
    {
        if (start >= day) return start;
        if (period == Monthly)
        {
            var months = (day.Year - start.Year) * 12 + day.Month - start.Month;
            var candidate = start.AddMonths(months);
            if (candidate >= day) return candidate;
            return candidate is { Year: 9999, Month: 12 } ? null : start.AddMonths(months + 1);
        }
        var step = period == Weekly ? 7 : 15;
        var offset = (day.DayNumber - start.DayNumber + step - 1) / step * step;
        return offset <= DateOnly.MaxValue.DayNumber - start.DayNumber ? start.AddDays(offset) : null;
    }

    private async Task FillAsync(WaterSupplyContract row, WaterSupplyInput input, CancellationToken ct)
    {
        if (input.StartsOn.Year < 1000 || input.EndsOn < input.StartsOn || input.FirstBilling < input.StartsOn || input.FirstBilling > input.EndsOn)
            throw new InvalidData("Informe a primeira cobrança dentro da vigência do contrato.");
        if (input.Quantity < 1) throw new InvalidData("Informe uma quantidade positiva por entrega.");
        if (input.BillingPeriod is not { } period || !Periods.Contains(period)) throw new InvalidData("Selecione um período de faturamento.");
        var price = WaterPricing.Money(input.UnitPrice, "Preço combinado por unidade");
        if (price == 0) throw new InvalidData("Informe um preço combinado por unidade maior que zero.");
        var fee = WaterPricing.Money(input.DeliveryFee, "Taxa de entrega");
        _ = WaterPricing.Totals(price, fee, input.Quantity);
        var amount = WaterPricing.Money(input.PeriodAmount, "Valor pactuado por período");
        var terms = CompanyService.Text(input.Terms, "Termos", 1500, false);
        (row.ClientName, row.ProductName) = await ActivePartiesAsync(input.Client, input.Product, input.Loan, ct);
        row.ClientUnitId = input.Client;
        row.ProductId = input.Product;
        row.LoanId = input.Loan;
        row.Quantity = input.Quantity;
        row.UnitPrice = price;
        row.DeliveryFee = fee;
        row.PeriodAmount = amount;
        row.BillingPeriod = period;
        row.FirstBilling = input.FirstBilling;
        row.StartsOn = input.StartsOn;
        row.EndsOn = input.EndsOn;
        row.Terms = terms;
    }

    private async Task<(string Client, string Product)> ActivePartiesAsync(Guid client, Guid product, Guid? loan, CancellationToken ct)
    {
        var customer = await vessels.ClientAsync(client, true, ct);
        var stock = await inventory.Local(db.Stock).AsNoTracking().SingleOrDefaultAsync(row => row.Id == product && row.Active, ct)
            ?? throw new InvalidData("Escolha um produto ativo nesta filial.");
        if (loan.HasValue && !await (from item in inventory.Local(db.WaterVesselLoans)
                join type in inventory.Local(db.WaterVesselProducts) on item.TypeId equals type.TypeId
                where item.Id == loan && item.ClientUnitId == client && item.Issued != null && type.ProductId == product
                select item.Id).AnyAsync(ct))
            throw new InvalidData("Escolha um comodato entregue ao mesmo cliente, com o tipo de vasilhame deste produto.");
        return (customer, string.IsNullOrWhiteSpace(stock.Name) ? stock.Code : stock.Name);
    }

    private static void CheckDraft(WaterSupplyContract row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Published.HasValue || row.Closed.HasValue) throw new InvalidData("A edição fica disponível enquanto o contrato estiver em rascunho.");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require();
        await inventory.LockAsync(ct);
    }

    private async Task<WaterSupplyContract> FindAsync(Guid id, CancellationToken ct, bool tracking = true) =>
        await (tracking ? Rows : Rows.AsNoTracking()).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
}
