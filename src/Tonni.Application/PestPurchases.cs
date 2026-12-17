using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestPurchaseInput(Guid Operation, int Version, DateOnly? Day, string? Supplier, string? Reference, decimal? Quantity, decimal? UnitCost);
public sealed record PestPurchasePreview(PestMovePreview Balance, decimal Amount, string Unit);
public sealed record PestPurchaseReversal(Guid Operation, int Version, string? Reason);
public sealed record PestPurchaseDetail(PestProductPurchase Purchase, PestStockMovement Movement, int LotVersion, bool LotActive);

public sealed partial class PestInventory
{
    public const string PurchaseReceipt = "Compra recebida";
    public const string PurchaseReversal = "Estorno de compra";
    public bool MayManagePurchase => CanManagePurchase(access.Unit);
    public static bool CanManagePurchase(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Operations) && unit.Can(Permission.Finance);
    private IQueryable<PestProductPurchase> Purchases => Local(db.PestProductPurchases);

    public void RequirePurchases()
    {
        Require(true);
        access.Require(Permission.Finance);
    }

    public async Task<PestPurchaseDetail> PurchaseAsync(Guid lot, Guid id, CancellationToken ct)
    {
        RequirePurchases();
        var row = await (from purchase in Purchases.AsNoTracking()
                         join movement in Movements.AsNoTracking() on purchase.Id equals movement.Id
                         join item in Lots.AsNoTracking() on purchase.LotId equals item.Id
                         where purchase.Id == id && purchase.LotId == lot
                         select new PestPurchaseDetail(purchase, movement, item.Version, item.Active)).SingleOrDefaultAsync(ct)
            ?? throw new MissingRecord();
        audit.Log(id, "dedet.compra_produto_consultar");
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<PestPurchasePreview> PreviewPurchaseAsync(Guid id, PestPurchaseInput input, CancellationToken ct)
    {
        RequirePurchases();
        ValidatePurchase(input);
        return PricePurchase((await GetAsync(id, ct)).Record, input);
    }

    public async Task<Guid> ReceivePurchaseAsync(Guid id, PestPurchaseInput input, CancellationToken ct)
    {
        RequirePurchases();
        await LockAsync(ct);
        var (supplier, reference) = ValidatePurchase(input);
        var previous = await Movements.AsNoTracking().SingleOrDefaultAsync(row => row.OperationId == input.Operation, ct);
        if (previous is not null)
        {
            var saved = await Purchases.AsNoTracking().SingleOrDefaultAsync(row => row.Id == previous.Id && row.LotId == id, ct);
            if (previous.ActorId == access.User.Id && saved is not null && saved.Day == input.Day && saved.Supplier == supplier
                && saved.Reference == reference && saved.UnitCost == input.UnitCost && previous.Quantity == input.Quantity) return saved.Id;
            throw new ConcurrentEdit("O identificador já foi usado em outra movimentação.");
        }
        var lot = await LotAsync(id, ct);
        var preview = PricePurchase(lot, input);
        lot.Balance = preview.Balance.After;
        lot.Version++;
        var movement = Movement(lot, input.Operation, access.User.Id, PurchaseReceipt, await ProductNameAsync(lot.ProductId, ct),
            preview.Balance.Change, "Recebimento de produto");
        db.PestStockMovements.Add(movement);
        db.PestProductPurchases.Add(new PestProductPurchase { Id = movement.Id, LotId = lot.Id, CompanyId = Company, BranchId = Branch,
            Day = input.Day!.Value, Supplier = supplier, Reference = reference, UnitCost = input.UnitCost!.Value, Amount = preview.Amount });
        audit.Log(movement.Id, "dedet.compra_produto_receber");
        await db.SaveChangesAsync(ct);
        return movement.Id;
    }

    public async Task<Guid> ReversePurchaseAsync(Guid lot, Guid id, PestPurchaseReversal input, CancellationToken ct)
    {
        RequirePurchases();
        await LockAsync(ct);
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique a operação do estorno.");
        var reason = CompanyService.Text(input.Reason, "Motivo do estorno", 400);
        var purchase = await Purchases.SingleOrDefaultAsync(row => row.LotId == lot && row.Id == id, ct) ?? throw new MissingRecord();
        var previous = await Movements.AsNoTracking().SingleOrDefaultAsync(row => row.OperationId == input.Operation, ct);
        if (previous is not null)
        {
            if (purchase.ReversalId == previous.Id && previous.ActorId == access.User.Id && previous.Reason == reason) return previous.Id;
            throw new ConcurrentEdit("O identificador já foi usado em outra movimentação.");
        }
        if (purchase.ReversalId.HasValue) throw new ConcurrentEdit("Esta compra já foi estornada.");
        var item = await LotAsync(lot, ct);
        var original = await Movements.AsNoTracking().SingleAsync(row => row.Id == purchase.Id, ct);
        var preview = Calculate(item, new(Exit, original.Quantity, reason, input.Version, input.Operation));
        item.Balance = preview.After;
        item.Version++;
        var entry = Movement(item, input.Operation, access.User.Id, PurchaseReversal, original.Product, preview.Change, reason);
        db.PestStockMovements.Add(entry);
        purchase.ReversalId = entry.Id;
        audit.Log(purchase.Id, "dedet.compra_produto_estornar");
        await db.SaveChangesAsync(ct);
        return entry.Id;
    }

    private static (string Supplier, string Reference) ValidatePurchase(PestPurchaseInput input)
    {
        if (input.Operation == Guid.Empty || input.Day is not { Year: >= 2000 } day || day > PestMonitoring.Today)
            throw new InvalidData("Informe a data de recebimento e identifique a operação.");
        if (input.UnitCost is not > 0 or > 999999999m || decimal.Round(input.UnitCost.Value, 4) != input.UnitCost)
            throw new InvalidData("Informe um custo unitário positivo com até quatro casas decimais.");
        return (CompanyService.Text(input.Supplier, "Fornecedor", 150), CompanyService.Text(input.Reference, "Documento ou referência", 100));
    }

    private static PestPurchasePreview PricePurchase(PestStockLot lot, PestPurchaseInput input)
    {
        var balance = Calculate(lot, new(Entrance, input.Quantity, null, input.Version, input.Operation));
        var value = decimal.Round(balance.Change * input.UnitCost!.Value, 2, MidpointRounding.AwayFromZero);
        if (value is < .01m or > 99999999999999.99m) throw new InvalidData("Confira o valor total da compra.");
        return new(balance, value, lot.Unit);
    }
}
