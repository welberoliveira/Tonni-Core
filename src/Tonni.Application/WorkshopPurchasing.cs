using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopPurchaseQuantity(string? Code, decimal Quantity, decimal? UnitCost = null);
public sealed record WorkshopPurchaseInput(Guid SupplierId, DateOnly OrderedOn, DateOnly? ExpectedOn, IReadOnlyList<WorkshopPurchaseQuantity>? Items,
    decimal? Total = null, decimal? Freight = null, string? Payment = null, int Version = 0);
public sealed record WorkshopReceiptInput(Guid Operation, DateOnly ReceivedOn, IReadOnlyList<WorkshopPurchaseQuantity>? Items,
    string? Reference = null, int Version = 0);
public sealed record WorkshopPurchaseRow(Guid Id, string Number, Guid SupplierId, string Supplier, DateOnly OrderedOn, DateOnly? ExpectedOn,
    DateOnly? LastReceivedOn, string Status, int Version, decimal? Total, decimal? Freight, string? Payment, string? CancelReason);
public sealed record WorkshopPurchaseItem(Guid MaterialId, string Code, string Material, string Batch, string Unit, decimal Ordered, decimal Received,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? PurchasePrice = null)
{
    public decimal Pending => Ordered - Received;
}
public sealed record WorkshopReceiptRow(Guid Id, string Number, DateOnly ReceivedOn, string Actor, string Reference);
public sealed record WorkshopPurchaseDetail(WorkshopPurchaseRow Header, IReadOnlyList<WorkshopPurchaseItem> Items, IReadOnlyList<WorkshopReceiptRow> Receipts);
public sealed record WorkshopReceiptPreview(string Code, string Material, string Batch, string Unit, decimal Pending, decimal Receiving, decimal Current,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? UnitCost = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CostAmount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? StockValueAfter = null)
{
    public decimal Result => Current + Receiving;
}
public sealed record WorkshopReceiptResult(Guid Id, bool Repeated);

public sealed class WorkshopPurchasing(TonniDb db, Access access, AccessService audit, WorkshopInventory stock)
{
    public const string Prefix = "CP";
    public const string ReceiptPrefix = "RC";
    public const string ReceiptMovement = "Recebimento de compra";
    public const string Pending = "Pendente";
    public const string Partial = "Parcial";
    public const string Received = "Recebida";
    public const string Cancelled = "Cancelada";
    public const int MaximumItems = 40;
    public static IReadOnlyList<string> Statuses { get; } = [Pending, Partial, Received, Cancelled];
    public bool ShowFinance => access.Unit.Can(Permission.Finance);
    public bool MayManage => stock.MayManage;

    private IQueryable<WorkshopPurchase> InBranch => db.WorkshopPurchases.AsNoTracking()
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private IQueryable<WorkshopMaterial> Materials => db.WorkshopMaterials.AsNoTracking()
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private WorkshopPurchaseRow View(WorkshopPurchase row) => new(row.Id, RecordCode.Format(row.SequenceNumber, Prefix), row.SupplierId, row.SupplierName,
        row.OrderedOn, row.ExpectedOn, row.LastReceivedOn, row.Status, row.Version, ShowFinance ? row.Total : null, ShowFinance ? row.Freight : null,
        ShowFinance ? row.Payment : null, row.CancelReason);

    public async Task<IReadOnlyList<WorkshopPurchaseRow>> ListAsync(string? search, string? status, Guid? supplier, DateOnly? start, DateOnly? end,
        int page, int size, CancellationToken ct)
    {
        stock.Require();
        if (!string.IsNullOrWhiteSpace(status) && !Statuses.Contains(status) || end < start)
            throw new InvalidData("Confira a situação e o período da compra.");
        var rows = InBranch;
        var text = CompanyService.Text(search, "Busca", 150, false);
        if (text.Length > 0)
        {
            var number = RecordCode.Parse(text, Prefix).GetValueOrDefault();
            rows = rows.Where(row => row.SequenceNumber == number || row.SupplierName.Contains(text));
        }
        if (!string.IsNullOrWhiteSpace(status)) rows = rows.Where(row => row.Status == status);
        if (supplier.HasValue) rows = rows.Where(row => row.SupplierId == supplier);
        if (start.HasValue) rows = rows.Where(row => row.OrderedOn >= start);
        if (end.HasValue) rows = rows.Where(row => row.OrderedOn <= end);
        var limit = Math.Clamp(size, 1, 100);
        return (await rows.OrderByDescending(row => row.OrderedOn).ThenByDescending(row => row.SequenceNumber)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * limit).Take(limit).ToListAsync(ct)).Select(View).ToArray();
    }

    public async Task<WorkshopPurchaseDetail> GetAsync(Guid id, CancellationToken ct)
    {
        stock.Require();
        var purchase = await InBranch.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var items = await ItemsAsync(id, ct);
        var receipts = await (from row in db.WorkshopPurchaseReceipts.AsNoTracking()
            where row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.PurchaseId == id
            join actor in db.Accounts.AsNoTracking() on row.ActorId equals actor.Id
            orderby row.Created descending, row.SequenceNumber descending
            select new WorkshopReceiptRow(row.Id, RecordCode.Format(row.SequenceNumber, ReceiptPrefix), row.ReceivedOn, actor.Name, row.Reference)).ToListAsync(ct);
        if (items.Any(row => row.PurchasePrice.HasValue))
        {
            audit.Log(purchase.Id, "oficina.compra_precos_consultar");
            await db.SaveChangesAsync(ct);
        }
        return new(View(purchase), items, receipts);
    }

    public async Task<Guid> SaveAsync(Guid? id, WorkshopPurchaseInput input, CancellationToken ct)
    {
        stock.Require(manage: true);
        var lines = Quantities(input.Items);
        if (lines.Any(line => line.UnitCost.HasValue)) throw new InvalidData("Informe o custo unitário no recebimento da compra.");
        if (input.OrderedOn.Year < 1000 || input.ExpectedOn < input.OrderedOn)
            throw new InvalidData("A previsão deve ser na data da compra ou depois.");
        if (!ShowFinance && (input.Total.HasValue || input.Freight.HasValue || !string.IsNullOrWhiteSpace(input.Payment)))
            access.Require(Permission.Finance);
        ValidateMoney(input.Total, "Valor total");
        ValidateMoney(input.Freight, "Frete");
        var payment = CompanyService.Text(input.Payment, "Forma de pagamento", 100, false);
        await LockAsync(ct);
        var supplier = await DbScope.WorkshopSupplierForUpdateAsync(db, access.CompanyId, access.BranchId, input.SupplierId, ct);
        if (supplier is not { Active: true }) throw new InvalidData("Selecione um fornecedor ativo na filial.");
        var row = id.HasValue ? await LoadAsync(id.Value, ct) : new WorkshopPurchase { CompanyId = access.CompanyId, BranchId = access.BranchId };
        if (id.HasValue)
        {
            if (row.Version != input.Version) throw new ConcurrentEdit();
            if (row.Status != Pending) throw new InvalidData("A compra só pode ser editada antes do primeiro recebimento.");
            if (row.SupplierId != input.SupplierId && await db.WorkshopInboundInvoices.AnyAsync(note => note.CompanyId == row.CompanyId
                && note.BranchId == row.BranchId && note.PurchaseId == row.Id, ct))
                throw new InvalidData("Desvincule as NF-e recebidas antes de trocar o fornecedor da compra.");
            row.Version++;
        }
        else db.WorkshopPurchases.Add(row);
        row.SupplierId = supplier.Id;
        row.SupplierName = supplier.Name;
        row.OrderedOn = input.OrderedOn;
        row.ExpectedOn = input.ExpectedOn;
        if (ShowFinance)
        {
            row.Total = input.Total;
            row.Freight = input.Freight;
            row.Payment = payment;
        }
        var old = id.HasValue ? await DbScope.WorkshopPurchaseLinesForUpdateAsync(db, row.CompanyId, row.BranchId, row.Id, ct) : [];
        var byMaterial = old.ToDictionary(line => line.MaterialId);
        foreach (var item in lines)
        {
            var lot = await LoadMaterialAsync(item, ct);
            if (!byMaterial.Remove(lot.Id, out var line))
            {
                line = new WorkshopPurchaseLine { CompanyId = row.CompanyId, BranchId = row.BranchId, PurchaseId = row.Id, MaterialId = lot.Id };
                db.WorkshopPurchaseLines.Add(line);
            }
            line.MaterialName = lot.Name;
            line.Ordered = item.Quantity;
        }
        db.WorkshopPurchaseLines.RemoveRange(byMaterial.Values);
        audit.Log(row.Id, id.HasValue ? "oficina.compra_editar" : "oficina.compra_cadastrar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task CancelAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        stock.Require(manage: true);
        var note = CompanyService.Text(reason, "Motivo do cancelamento", 350);
        await LockAsync(ct);
        var row = await LoadAsync(id, ct);
        CheckOpen(row, version);
        row.Status = Cancelled;
        row.CancelReason = note;
        row.Version++;
        audit.Log(id, "oficina.compra_cancelar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<WorkshopReceiptPreview>> PreviewAsync(Guid id, WorkshopReceiptInput input, CancellationToken ct)
    {
        stock.Require(manage: true);
        var row = await InBranch.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        CheckOpen(row, input.Version);
        CheckDate(row, input.ReceivedOn);
        var lines = Quantities(input.Items);
        foreach (var line in lines) stock.ValidateCost(line.UnitCost);
        var ordered = (await ItemsAsync(id, ct)).ToDictionary(line => line.Code);
        var codes = lines.Select(line => line.Code).ToArray();
        var materials = await Materials.Where(lot => codes.Contains(lot.Code)).ToDictionaryAsync(lot => lot.Code, ct);
        return lines.Select(line =>
        {
            var lot = CheckMaterial(materials.GetValueOrDefault(line.Code!), line);
            var remaining = ordered.GetValueOrDefault(lot.Code)?.Pending ?? 0;
            CheckReceiptQuantity(lot, line.Quantity, remaining);
            var cost = WorkshopInventory.CostForQuantity(line.UnitCost, line.Quantity);
            var value = lot.Balance == 0 ? cost.Amount : lot.StockValue + cost.Amount;
            return new WorkshopReceiptPreview(lot.Code, lot.Name, lot.Batch, lot.Unit, remaining, line.Quantity, lot.Balance, cost.Rate, cost.Amount,
                stock.MayReadCosts ? value : null);
        }).ToArray();
    }

    public async Task<WorkshopReceiptResult> ReceiveAsync(Guid id, WorkshopReceiptInput input, CancellationToken ct)
    {
        stock.Require(manage: true);
        var lines = Quantities(input.Items);
        foreach (var line in lines) stock.ValidateCost(line.UnitCost);
        var reference = CompanyService.Text(input.Reference, "Documento ou observação da entrega", 200, false);
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique a operação de recebimento.");
        var fingerprint = Fingerprint(input.ReceivedOn, reference, lines);
        await LockAsync(ct);
        var row = await LoadAsync(id, ct);
        if (await DbScope.WorkshopPurchaseReceiptForShareAsync(db, access.CompanyId, access.BranchId, input.Operation, ct) is { } replay)
        {
            if (replay.PurchaseId != id || replay.ActorId != access.User.Id || replay.Fingerprint != fingerprint)
                throw new ConcurrentEdit("Identificador de recebimento já utilizado.");
            return new(replay.Id, true);
        }
        CheckOpen(row, input.Version);
        CheckDate(row, input.ReceivedOn);
        var order = (await DbScope.WorkshopPurchaseLinesForUpdateAsync(db, row.CompanyId, row.BranchId, id, ct)).ToDictionary(item => item.MaterialId);
        var receipt = new WorkshopPurchaseReceipt { Id = input.Operation, CompanyId = row.CompanyId, BranchId = row.BranchId, PurchaseId = id,
            ActorId = access.User.Id, ReceivedOn = input.ReceivedOn, Created = DateTimeOffset.UtcNow, Reference = reference, Fingerprint = fingerprint };
        db.WorkshopPurchaseReceipts.Add(receipt);
        foreach (var inputLine in lines)
        {
            var lot = await LoadMaterialAsync(inputLine, ct);
            if (!order.TryGetValue(lot.Id, out var line))
                throw new InvalidData($"O lote {lot.Code} não pertence a esta compra.");
            CheckReceiptQuantity(lot, inputLine.Quantity, line.Ordered - line.Received);
            line.Received += inputLine.Quantity;
            var movement = WorkshopInventory.RecordMovement(lot, Guid.NewGuid(), receipt.ActorId, ReceiptMovement, inputLine.Quantity,
                "Compra " + RecordCode.Format(row.SequenceNumber, Prefix), WorkshopInventory.CostForQuantity(inputLine.UnitCost, inputLine.Quantity));
            movement.PurchaseReceiptId = receipt.Id;
            db.WorkshopMaterialMovements.Add(movement);
        }
        row.Status = order.Values.All(item => item.Received == item.Ordered) ? Received : Partial;
        if (row.LastReceivedOn is null || input.ReceivedOn > row.LastReceivedOn) row.LastReceivedOn = input.ReceivedOn;
        row.Version++;
        audit.Log(id, "oficina.compra_receber");
        await db.SaveChangesAsync(ct);
        return new(receipt.Id, false);
    }

    private Task<List<WorkshopPurchaseItem>> ItemsAsync(Guid id, CancellationToken ct) => (from row in db.WorkshopPurchaseLines.AsNoTracking()
        where row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.PurchaseId == id
        join lot in Materials on row.MaterialId equals lot.Id
        orderby lot.Code
        select new WorkshopPurchaseItem(lot.Id, lot.Code, row.MaterialName, lot.Batch, lot.Unit, row.Ordered, row.Received,
            ShowFinance ? lot.PurchasePrice : null)).ToListAsync(ct);

    private static WorkshopPurchaseQuantity[] Quantities(IReadOnlyList<WorkshopPurchaseQuantity>? items)
    {
        if (items is null || items.Count is < 1 or > MaximumItems || items.Any(row => row is null))
            throw new InvalidData($"Informe de 1 a {MaximumItems} lotes.");
        var lines = items.Select(row => row with { Code = WorkshopInventory.Code(row.Code) }).OrderBy(row => row.Code, StringComparer.Ordinal).ToArray();
        if (lines.Select(row => row.Code).Distinct(StringComparer.Ordinal).Count() != lines.Length)
            throw new InvalidData("Informe cada lote uma única vez.");
        foreach (var line in lines) WorkshopInventory.ValidQuantity(line.Quantity, 0.001m, $"Quantidade do lote {line.Code}");
        return lines;
    }

    private static WorkshopMaterial CheckMaterial(WorkshopMaterial? lot, WorkshopPurchaseQuantity input)
    {
        if (lot is not { Active: true }) throw new InvalidData($"Lote {input.Code}. Selecione um lote ativo da filial.");
        if (lot.Category == "Selo" && input.Quantity != decimal.Truncate(input.Quantity))
            throw new InvalidData($"Lote {lot.Code}. Informe selos em unidades inteiras.");
        return lot;
    }

    private static void CheckOpen(WorkshopPurchase row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Status is not (Pending or Partial)) throw new InvalidData("A compra está encerrada.");
    }

    private static void CheckDate(WorkshopPurchase row, DateOnly day)
    {
        if (day < row.OrderedOn) throw new InvalidData("A entrada deve ocorrer na data da compra ou depois.");
    }

    private static void CheckReceiptQuantity(WorkshopMaterial lot, decimal amount, decimal pending)
    {
        if (amount > pending) throw new InvalidData($"Lote {lot.Code}. A quantidade supera o saldo pendente da compra.");
        if (lot.Balance + amount > WorkshopInventory.MaxBalance)
            throw new InvalidData($"Lote {lot.Code}. A entrada supera o limite do estoque.");
    }

    private static void ValidateMoney(decimal? value, string label)
    {
        if (value is decimal amount && (amount < 0 || amount > 999_999_999m || amount != decimal.Round(amount, 2)))
            throw new InvalidData($"{label}. Informe um valor não negativo com até duas casas decimais.");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task<WorkshopPurchase> LoadAsync(Guid id, CancellationToken ct) =>
        await DbScope.WorkshopPurchaseForUpdateAsync(db, access.CompanyId, access.BranchId, id, ct) ?? throw new MissingRecord();

    private async Task<WorkshopMaterial> LoadMaterialAsync(WorkshopPurchaseQuantity item, CancellationToken ct) =>
        CheckMaterial(await DbScope.WorkshopMaterialForUpdateAsync(db, access.CompanyId, access.BranchId, null, item.Code, ct), item);

    private static string Fingerprint(DateOnly day, string reference, WorkshopPurchaseQuantity[] lines)
    {
        var value = JsonSerializer.Serialize(new { day, reference, items = lines.Select(item =>
            new ReceiptFingerprintLine(item.Code, item.Quantity.ToString("0.###", CultureInfo.InvariantCulture),
                item.UnitCost?.ToString("0.####", CultureInfo.InvariantCulture))) });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    }

    private sealed record ReceiptFingerprintLine(string? Code, [property: JsonPropertyName("quantity")] string Quantity,
        [property: JsonPropertyName("unitCost"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Cost);
}
