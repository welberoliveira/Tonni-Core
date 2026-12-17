using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterCounterInput(Guid Operation, Guid Product, Guid? Client, int Quantity, string? UnitPrice, string? Method,
    DateOnly? DueOn, string? Confirmation = null);
public sealed record WaterCounterPreview(string Product, string Client, int Quantity, int Before, int After, decimal UnitPrice,
    decimal Total, string Method, DateOnly Day, DateOnly? DueOn, string Signature);
public sealed record WaterCounterRow(Guid Id, string Code, Guid ProductId, string ProductCode, string Product, Guid? ClientId, string Client,
    int Quantity, decimal UnitPrice, decimal Total, string Method, DateOnly Day, DateOnly? DueOn, string Actor, DateTimeOffset Posted,
    Guid? ReceivableId, Guid MovementId, DateTimeOffset? Cancelled, Guid? ReturnMovementId, string CancelActor, string CancelReason, int Version);
public sealed record WaterCounterPage(IReadOnlyList<WaterCounterRow> Items, bool More);
public sealed record WaterCounterFilter(string? Search, DateOnly? From, DateOnly? To, string? Status, int Page = 1);
public sealed record CounterSaleReference(Guid Id, string Code, bool CanOpen = true);

public sealed class WaterCounterSales(TonniDb db, Access access, AccessService audit, WaterInventory inventory, WaterVessels vessels)
{
    public const string Title = "Vendas de balcão";
    public const string Prefix = "VB";
    public const string Credit = "A prazo";
    public const string Completed = "Confirmada";
    public const string Cancelled = "Cancelada";
    public const string Anonymous = "Consumidor sem cadastro";
    public bool MayCancel => access.Unit.Administrator && access.Unit.Can(Permission.Operations) && access.Unit.Can(Permission.Finance);
    private IQueryable<WaterCounterSale> Rows => inventory.Local(db.WaterCounterSales)
        .Where(row => access.Unit.Administrator || row.ActorId == access.User.Id);

    public void Require()
    {
        inventory.Require();
        access.Require(Permission.Finance);
    }

    public async Task<WaterCounterPage> ListAsync(WaterCounterFilter filter, CancellationToken ct)
    {
        Require();
        if (filter.From > filter.To) throw new InvalidData("Confira as datas da consulta.");
        var text = CompanyService.Text(filter.Search, "Busca", 150, false);
        var rows = Rows.AsNoTracking();
        if (text.Length > 0)
        {
            var number = RecordCode.Parse(text, Prefix).GetValueOrDefault();
            rows = rows.Where(row => row.SequenceNumber == number || row.ClientName.Contains(text)
                || row.ProductName.Contains(text) || row.ProductCode.Contains(text));
        }
        if (filter.From.HasValue) rows = rows.Where(row => row.Day >= filter.From);
        if (filter.To.HasValue) rows = rows.Where(row => row.Day <= filter.To);
        rows = filter.Status switch
        {
            Completed => rows.Where(row => row.Cancelled == null),
            Cancelled => rows.Where(row => row.Cancelled != null),
            null or "" => rows,
            _ => throw new InvalidData("Selecione uma situação de venda válida.")
        };
        var result = await rows.OrderByDescending(row => row.Day).ThenByDescending(row => row.SequenceNumber)
            .Skip(WaterVessels.Offset(filter.Page)).Take(WaterInventory.PageSize + 1).ToListAsync(ct);
        audit.Log(Guid.Empty, "agua.balcao_lista");
        await db.SaveChangesAsync(ct);
        return new(result.Take(WaterInventory.PageSize).Select(View).ToArray(), result.Count > WaterInventory.PageSize);
    }

    public async Task<WaterCounterRow> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Rows.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        audit.Log(id, "agua.balcao_consultar");
        await db.SaveChangesAsync(ct);
        return View(row);
    }

    public async Task<WaterCounterPreview> PreviewAsync(WaterCounterInput input, CancellationToken ct)
    {
        Require();
        var stock = await inventory.FindActiveStockAsync(input.Product, ct);
        return await PrepareAsync(input, stock, Submission(input), ct);
    }

    public async Task<Guid> ConfirmAsync(WaterCounterInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var submission = Submission(input);
        var existing = await Rows.AsNoTracking().SingleOrDefaultAsync(row => row.ActorId == access.User.Id && row.OperationId == input.Operation, ct);
        if (existing is not null)
        {
            if (existing.Submission != submission) throw new ConcurrentEdit("Identificador já usado em outra venda de balcão.");
            return existing.Id;
        }
        if (string.IsNullOrWhiteSpace(input.Confirmation)) throw new InvalidData("Calcule a prévia para confirmar a venda.");
        var stock = await inventory.FindActiveStockAsync(input.Product, ct);
        var preview = await PrepareAsync(input, stock, submission, ct);
        if (preview.Signature != input.Confirmation) throw new ConcurrentEdit("O preço, o saldo ou os dados da venda mudaram. Calcule uma nova prévia.");
        if (!preview.DueOn.HasValue) await WorkshopCash.RequireOpenDayAsync(db, access.CompanyId, access.BranchId, preview.Day, ct);
        var movement = WaterInventory.Apply(db, stock, WaterInventory.CounterSale, input.Quantity, -input.Quantity,
            access.User.Id, "Saída por venda no balcão", preview.Day);
        var settings = await WorkshopCommercialSettings.ReadAsync(db, access, ct);
        var row = new WaterCounterSale
        {
            CompanyId = access.CompanyId, BranchId = access.BranchId, ProductId = stock.Id, ProductCode = stock.Code,
            ProductName = preview.Product, ClientUnitId = input.Client, ClientName = preview.Client, Quantity = preview.Quantity,
            UnitPrice = preview.UnitPrice, Total = preview.Total, Method = preview.Method, Day = preview.Day, DueOn = preview.DueOn,
            ActorId = access.User.Id, Actor = access.User.Name, OperationId = input.Operation, Submission = submission,
            Posted = DateTimeOffset.UtcNow, StockMovementId = movement.Id, ReceiptFooter = settings.ReceiptFooter,
            WaterBrandVersion = await WaterDocumentBrand.CurrentVersionAsync(db, access.CompanyId, ct)
        };
        if (row.DueOn.HasValue) row.ReceivableId = WorkshopReceivables.AddCounterSale(db, row);
        db.WaterCounterSales.Add(row);
        audit.Log(row.Id, "agua.balcao_confirmar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task CancelAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        await LockAsync(ct);
        access.RequireAdmin();
        var why = CompanyService.Text(reason, "Motivo do cancelamento", 300);
        var row = await Rows.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Cancelled.HasValue && row.CancelReason == why) return;
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Cancelled.HasValue) throw new InvalidData("A venda já foi cancelada.");
        var today = WaterPricing.Today;
        if (!row.DueOn.HasValue) await WorkshopCash.RequireOpenDayAsync(db, row.CompanyId, row.BranchId, today, ct);
        var stock = await inventory.Local(db.Stock).SingleAsync(item => item.Id == row.ProductId, ct);
        if (row.ReceivableId is Guid receivableId)
        {
            var receivable = await DbScope.WorkshopReceivableForUpdateAsync(db, row.CompanyId, row.BranchId, receivableId, false, ct)
                ?? throw new MissingRecord();
            if (receivable.Received != 0) throw new InvalidData("Estorne as baixas do recebível antes de cancelar a venda.");
            receivable.CancelledAt = DateTimeOffset.UtcNow;
            receivable.CancelReason = why;
            receivable.Version++;
            audit.Log(receivable.Id, "oficina.recebivel_cancelar");
        }
        var movement = WaterInventory.Apply(db, stock, WaterInventory.CounterReturn, row.Quantity, row.Quantity,
            access.User.Id, "Retorno por cancelamento da venda", today);
        row.Cancelled = DateTimeOffset.UtcNow;
        row.CancelDay = today;
        row.CancelReason = why;
        row.CancelActor = access.User.Name;
        row.ReturnMovementId = movement.Id;
        row.Version++;
        audit.Log(id, "agua.balcao_cancelar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<(byte[] Content, string Name)> ReceiptAsync(Guid id, CancellationToken ct)
    {
        Require();
        var saved = await Rows.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var row = View(saved);
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        var lines = new List<string> { access.Unit.Company + " · " + access.Unit.Branch, $"Venda {row.Code}", $"Data: {row.Day:dd/MM/yyyy}",
            $"Cliente: {row.Client}", $"Produto: {row.ProductCode} · {row.Product}", $"Quantidade: {row.Quantity}",
            $"Valor unitário: {row.UnitPrice.ToString("C", pt)}", $"Total: {row.Total.ToString("C", pt)}", $"Forma prevista: {row.Method}",
            $"Responsável: {row.Actor}" };
        if (row.DueOn is DateOnly due) lines.Add($"Vencimento na abertura: {due:dd/MM/yyyy}");
        if (row.Cancelled.HasValue) lines.Add($"Venda cancelada · {row.CancelReason}");
        if (saved.ReceiptFooter is { Length: > 0 } footer) lines.Add(footer);
        audit.Log(id, "agua.balcao_recibo");
        await db.SaveChangesAsync(ct);
        var brand = await WaterDocumentBrand.ForVersionAsync(db, saved.CompanyId, saved.WaterBrandVersion, access.Unit.Company, ct);
        return (PdfReport.Create("Comprovante de venda de balcão", lines, brand: brand), row.Code + ".pdf");
    }

    private async Task<WaterCounterPreview> PrepareAsync(WaterCounterInput input, StockItem stock, string submission, CancellationToken ct)
    {
        if (input.Quantity <= 0 || input.Quantity > stock.Balance) throw new InvalidData("Informe uma quantidade positiva dentro do estoque disponível.");
        var method = CompanyService.Text(input.Method, "Forma de pagamento", 30);
        if (!WaterOrderFields.Payments.Contains(method)) throw new InvalidData("Selecione uma forma de pagamento da lista.");
        var day = WaterPricing.Today;
        if (method == Credit && (!input.Client.HasValue || !input.DueOn.HasValue || input.DueOn < day))
            throw new InvalidData("Para venda a prazo, informe um cliente da filial e um vencimento a partir de hoje.");
        if (method != Credit && input.DueOn.HasValue) throw new InvalidData("Use vencimento somente em vendas a prazo.");
        var client = input.Client is Guid id ? await vessels.ClientAsync(id, true, ct) : Anonymous;
        var price = string.IsNullOrWhiteSpace(input.UnitPrice) ? stock.Price : WaterPricing.Money(input.UnitPrice, "Preço de balcão");
        if (price <= 0) throw new InvalidData("Informe um preço unitário positivo.");
        var total = WaterPricing.Totals(price, 0, input.Quantity).Total;
        var name = stock.Name.Length == 0 ? stock.Code : stock.Name;
        var signature = WaterVessels.Hash(new { submission, day, stock.Id, stock.Version, stock.Balance, stock.Code, name, client, price });
        return new(name, client, input.Quantity, stock.Balance, stock.Balance - input.Quantity, price, total, method, day, input.DueOn, signature);
    }

    private static string Submission(WaterCounterInput input)
    {
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique a operação de balcão.");
        return WaterVessels.Hash(input with { Confirmation = null });
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    internal static string Code(ushort sequence) => RecordCode.Format(sequence, Prefix);

    private static WaterCounterRow View(WaterCounterSale row) => new(row.Id, Code(row.SequenceNumber), row.ProductId, row.ProductCode, row.ProductName,
        row.ClientUnitId, row.ClientName, row.Quantity, row.UnitPrice, row.Total, row.Method, row.Day, row.DueOn, row.Actor, row.Posted,
        row.ReceivableId, row.StockMovementId, row.Cancelled, row.ReturnMovementId, row.CancelActor, row.CancelReason, row.Version);
}
