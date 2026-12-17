using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterSupplierInput(string? Name, string? Phone, int Version = 0,
    string? TaxId = null, string? WhatsApp = null, string? BusinessArea = null);
public sealed record WaterPurchaseInput(Guid Operation, Guid SupplierId, Guid ProductId, int Quantity, string? Value, DateOnly? Expected, int Version = 0);
public sealed record WaterReceiptInput(Guid Operation, int Version, DateOnly Day, string? Confirmation = null);
public sealed record WaterPurchaseRow
{
    public required WaterPurchase Purchase { get; init; }
    public required string ProductCode { get; init; }
    public required string ProductName { get; init; }
    public Guid? MovementId { get; init; }
    public string Code => RecordCode.Format(Purchase.SequenceNumber, WaterPurchasing.Prefix);
    public string Status => Purchase.Received.HasValue ? WaterPurchasing.Received : Purchase.Cancelled.HasValue ? WaterPurchasing.Cancelled : WaterPurchasing.Pending;
}
public sealed record WaterPurchasePage(IReadOnlyList<WaterPurchaseRow> Items, bool More);
public sealed record WaterSupplierPage(IReadOnlyList<WaterSupplier> Items, bool More, int Total);

public sealed class WaterPurchasing(TonniDb db, Access access, AccessService audit, WaterInventory inventory)
{
    public const string Prefix = "CP";
    public const string Pending = "A receber";
    public const string Received = "Recebida";
    public const string Cancelled = "Cancelada";
    public static IReadOnlyList<string> Statuses { get; } = [Pending, Received, Cancelled];
    public bool MayManage => inventory.MayAdjust && access.Unit.Can(Permission.Finance);

    private IQueryable<WaterSupplier> Suppliers => inventory.Local(db.WaterSuppliers);
    private IQueryable<WaterPurchase> Purchases => inventory.Local(db.WaterPurchases);
    private IQueryable<WaterPurchaseRow> PurchaseRows =>
        from purchase in Purchases.AsNoTracking()
        join stock in inventory.Local(db.Stock).AsNoTracking() on purchase.ProductId equals stock.Id
        join movement in inventory.Local(db.WaterMovements).AsNoTracking() on purchase.Id equals movement.PurchaseId into movements
        from movement in movements.DefaultIfEmpty()
        select new WaterPurchaseRow { Purchase = purchase, ProductCode = stock.Code, ProductName = stock.Name,
            MovementId = movement == null ? null : movement.Id };

    public void Require(bool manage = false)
    {
        inventory.Require(manage);
        access.Require(Permission.Finance);
    }

    public async Task<WaterSupplierPage> ListSuppliersAsync(string? search, bool archived, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var rows = Suppliers.AsNoTracking().Where(row => row.Active != archived);
        if (term.Length > 0)
        {
            var sequence = RecordCode.Parse(term, WaterSupplier.CodePrefix).GetValueOrDefault();
            var document = string.Concat(term.Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant();
            var digits = term.All(ch => char.IsAsciiDigit(ch) || ch is '+' or '(' or ')' or ' ' or '-' or '.')
                ? string.Concat(term.Where(char.IsAsciiDigit)) : "";
            rows = rows.Where(row => row.SequenceNumber == sequence || row.Name.Contains(term) || row.Phone.Contains(term)
                || (row.BusinessArea != null && row.BusinessArea.Contains(term))
                || (document.Length > 0 && row.TaxId != null && row.TaxId.Contains(document))
                || (digits.Length > 0 && row.WhatsApp != null && row.WhatsApp.Contains(digits)));
        }
        var total = await rows.CountAsync(ct);
        var offset = Offset(page);
        var results = await rows.OrderBy(row => row.Name).ThenBy(row => row.SequenceNumber)
            .Skip(offset).Take(WaterInventory.PageSize).ToListAsync(ct);
        audit.Log(access.BranchId, "agua.fornecedores_consultar");
        await db.SaveChangesAsync(ct);
        return new(results, offset + results.Count < total, total);
    }

    public async Task<IReadOnlyList<WorkshopSupplierOption>> ActiveSuppliersAsync(CancellationToken ct)
    {
        Require();
        return await Suppliers.AsNoTracking().Where(row => row.Active).OrderBy(row => row.Name).ThenBy(row => row.SequenceNumber)
            .Select(row => new WorkshopSupplierOption(row.Id, row.Name)).ToArrayAsync(ct);
    }

    public async Task<WaterSupplier> SupplierAsync(Guid id, CancellationToken ct)
    {
        Require();
        var supplier = await Suppliers.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        audit.Log(id, "agua.fornecedor_consultar");
        await db.SaveChangesAsync(ct);
        return supplier;
    }

    public async Task<Guid> SaveSupplierAsync(Guid? id, WaterSupplierInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var name = CompanyService.Text(input.Name, "Fornecedor", 150);
        var phone = CompanyService.Text(input.Phone, "Telefone", 30, false);
        var row = id.HasValue ? await Suppliers.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord()
            : new WaterSupplier { CompanyId = access.CompanyId, BranchId = access.BranchId };
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (!row.Active) throw new InvalidData("Restaure o fornecedor antes de editar.");
        if (await Suppliers.AnyAsync(item => item.Id != row.Id && item.Name == name, ct))
            throw new ConcurrentEdit("Já existe um fornecedor com esse nome na filial.");
        var taxId = input.TaxId is null ? row.TaxId : SupplierTaxId(input.TaxId);
        var whatsApp = input.WhatsApp is null ? row.WhatsApp : SupplierWhatsApp(input.WhatsApp);
        var businessArea = input.BusinessArea is null ? row.BusinessArea
            : CompanyService.Text(input.BusinessArea, "Ramo de atuação", 150, false);
        row.Name = name;
        row.Phone = phone;
        row.TaxId = taxId;
        row.WhatsApp = whatsApp;
        row.BusinessArea = businessArea is "" ? null : businessArea;
        if (id.HasValue) row.Version++;
        else db.WaterSuppliers.Add(row);
        audit.Log(row.Id, id.HasValue ? "agua.fornecedor_editar" : "agua.fornecedor_criar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    private static string? SupplierTaxId(string value)
    {
        var input = CompanyService.Text(value, "CPF ou CNPJ", 18, false);
        if (input.Length == 0) return null;
        var taxId = BrazilianTaxDocument.Normalize(input);
        if (taxId is null || !BrazilianTaxDocument.HasValidCheckDigits(taxId))
            throw new InvalidData("Informe um CPF ou CNPJ válido, com os dígitos verificadores corretos.");
        return taxId;
    }

    private static string? SupplierWhatsApp(string value)
    {
        var input = WorkshopSuppliers.Phone(value, "WhatsApp");
        if (input.Length == 0) return null;
        var phone = ClientDirectory.WhatsAppPhone(input)
            ?? throw new InvalidData("Informe o WhatsApp com DDD ou com o código do país.");
        return "+" + phone;
    }

    public async Task SetSupplierActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Suppliers.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (!active && await Purchases.AnyAsync(item => item.SupplierId == id && item.Received == null && item.Cancelled == null, ct))
            throw new InvalidData("Receba ou cancele as compras pendentes antes de arquivar o fornecedor.");
        row.Active = active;
        row.Version++;
        audit.Log(id, active ? "agua.fornecedor_restaurar" : "agua.fornecedor_arquivar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<WaterPurchasePage> ListPurchasesAsync(Guid? supplier, Guid? product, string? status, string? search, int page, CancellationToken ct)
    {
        Require();
        var rows = PurchaseRows;
        if (supplier.HasValue) rows = rows.Where(row => row.Purchase.SupplierId == supplier);
        if (product.HasValue) rows = rows.Where(row => row.Purchase.ProductId == product);
        rows = status switch
        {
            Pending => rows.Where(row => row.Purchase.Received == null && row.Purchase.Cancelled == null),
            Received => rows.Where(row => row.Purchase.Received != null),
            Cancelled => rows.Where(row => row.Purchase.Cancelled != null),
            null or "" => rows,
            _ => throw new InvalidData("Selecione uma situação de compra válida.")
        };
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, Prefix).GetValueOrDefault();
            rows = rows.Where(row => row.Purchase.SequenceNumber == number || row.Purchase.SupplierName.Contains(term)
                || row.ProductCode.Contains(term) || row.ProductName.Contains(term));
        }
        var result = await rows.OrderByDescending(row => row.Purchase.SequenceNumber).Skip(Offset(page)).Take(WaterInventory.PageSize + 1).ToListAsync(ct);
        return new(result.Take(WaterInventory.PageSize).ToArray(), result.Count > WaterInventory.PageSize);
    }

    public async Task<WaterPurchaseRow> PurchaseAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await PurchaseRows.SingleOrDefaultAsync(row => row.Purchase.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<Guid> SavePurchaseAsync(Guid? id, WaterPurchaseInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique o cadastro da compra.");
        if (input.Quantity <= 0) throw new InvalidData("Informe uma quantidade positiva.");
        if (input.Expected is { Year: < 1000 }) throw new InvalidData("Informe uma data prevista de recebimento válida.");
        var value = ParseValue(input.Value);
        var stamp = AccessService.Hash(JsonSerializer.Serialize(new { input.SupplierId, input.ProductId, input.Quantity, input.Expected, Value = value }));
        if (!id.HasValue)
        {
            var recorded = await Purchases.AsNoTracking().SingleOrDefaultAsync(row => row.CreatedBy == access.User.Id
                && row.CreateOperation == input.Operation, ct);
            if (recorded is not null)
            {
                if (stamp != recorded.CreateStamp) throw new ConcurrentEdit("Identificador já usado em outra compra.");
                return recorded.Id;
            }
        }
        var item = id.HasValue ? await FindPurchaseAsync(id.Value, ct) : new WaterPurchase
        {
            CompanyId = access.CompanyId, BranchId = access.BranchId, CreatedBy = access.User.Id,
            CreateOperation = input.Operation, CreateStamp = stamp
        };
        if (id.HasValue) RequirePending(item, input.Version);
        var supplier = await Suppliers.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.SupplierId && row.Active, ct)
            ?? throw new InvalidData("Selecione um fornecedor ativo da filial.");
        var stock = await inventory.FindActiveStockAsync(input.ProductId, ct);
        item.SupplierId = supplier.Id;
        item.SupplierName = supplier.Name;
        item.ProductId = stock.Id;
        item.Quantity = input.Quantity;
        item.Value = value;
        item.Expected = input.Expected;
        if (id.HasValue) item.Version++;
        else db.WaterPurchases.Add(item);
        audit.Log(item.Id, id.HasValue ? "agua.compra_editar" : "agua.compra_criar");
        await db.SaveChangesAsync(ct);
        return item.Id;
    }

    public async Task<WaterAdjustmentPreview> PreviewReceiptAsync(Guid id, WaterReceiptInput input, CancellationToken ct)
    {
        Require(manage: true);
        var item = await FindPurchaseAsync(id, ct);
        RequirePending(item, input.Version);
        var stock = await inventory.FindActiveStockAsync(item.ProductId, ct);
        return PrepareReceipt(item, stock, input);
    }

    public async Task<Guid> ReceiveAsync(Guid id, WaterReceiptInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var item = await FindPurchaseAsync(id, ct);
        if (item.Received == input.Day && item.Received.HasValue)
        {
            var prior = await inventory.Local(db.WaterMovements).AsNoTracking()
                .SingleOrDefaultAsync(row => row.PurchaseId == id && row.ActorId == access.User.Id && row.OperationId == input.Operation, ct);
            if (prior is not null) return prior.Id;
        }
        RequirePending(item, input.Version);
        var stock = await inventory.FindActiveStockAsync(item.ProductId, ct);
        var preview = PrepareReceipt(item, stock, input);
        if (string.IsNullOrWhiteSpace(input.Confirmation)) throw new InvalidData("Calcule a prévia antes de confirmar o recebimento.");
        if (input.Confirmation != preview.Signature) throw new ConcurrentEdit("O saldo ou os dados mudaram. Calcule uma nova prévia.");
        var change = WaterInventory.Apply(db, stock, WaterInventory.Purchase, item.Quantity, item.Quantity, access.User.Id,
            "Recebimento da compra", input.Day, purchase: id);
        change.OperationId = input.Operation;
        item.Received = input.Day;
        item.Version++;
        audit.Log(id, "agua.compra_receber");
        await db.SaveChangesAsync(ct);
        return change.Id;
    }

    public async Task CancelAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        await LockAsync(ct);
        var item = await FindPurchaseAsync(id, ct);
        RequirePending(item, version);
        item.CancelReason = CompanyService.Text(reason, "Motivo do cancelamento", 300);
        item.Cancelled = DateTimeOffset.UtcNow;
        item.Version++;
        audit.Log(id, "agua.compra_cancelar");
        await db.SaveChangesAsync(ct);
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require(manage: true);
        await inventory.LockAsync(ct);
    }

    private async Task<WaterPurchase> FindPurchaseAsync(Guid id, CancellationToken ct) =>
        await Purchases.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private static void RequirePending(WaterPurchase item, int version)
    {
        if (item.Version != version) throw new ConcurrentEdit();
        if (item.Received.HasValue || item.Cancelled.HasValue) throw new InvalidData("A compra precisa estar pendente de recebimento.");
    }

    private static WaterAdjustmentPreview PrepareReceipt(WaterPurchase purchase, StockItem stock, WaterReceiptInput input)
    {
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique o recebimento.");
        if (input.Day.Year < 1000 || input.Day > WaterPricing.Today) throw new InvalidData("Informe uma data de recebimento até hoje.");
        var after = WaterInventory.BalanceAfter(stock.Balance, purchase.Quantity);
        var signature = AccessService.Hash(JsonSerializer.Serialize(new { purchase.Id, purchase.Version, StockRevision = stock.Version,
            stock.Balance, input.Day, input.Operation }));
        return new(stock.Balance, after, purchase.Quantity, signature);
    }

    private static decimal? ParseValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!decimal.TryParse(value.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
            || amount < 0 || amount > 999999999999m || amount != decimal.Round(amount, 2))
            throw new InvalidData("Informe um valor não negativo com até duas casas decimais.");
        return amount;
    }

    private static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * WaterInventory.PageSize;
}
