namespace Tonni.Modules;

public sealed class SstPpePurchase : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public string Supplier { get; set; } = "";
    public string Reference { get; set; } = "";
    public DateOnly OrderedOn { get; set; }
    public DateOnly? ExpectedOn { get; set; }
    public string Notes { get; set; } = "";
    public string Status { get; set; } = "Em aberto";
    public string CreationHash { get; set; } = "";
    public DateTimeOffset? CanceledAt { get; set; }
    public string? CanceledBy { get; set; }
    public string? CancellationReason { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SstPpePurchaseItem : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PurchaseId { get; set; }
    public string Equipment { get; set; } = "";
    public string Approval { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public int Received { get; set; }
}

public sealed class SstPpePurchaseReceipt : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PurchaseId { get; set; }
    public ushort Number { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public string Reference { get; set; } = "";
    public string InputHash { get; set; } = "";
    public Guid AuthorId { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class SstPpePurchaseReceiptItem : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PurchaseId { get; set; }
    public Guid ReceiptId { get; set; }
    public Guid ItemId { get; set; }
    public Guid LotId { get; set; }
    public Guid MovementId { get; set; }
    public int Quantity { get; set; }
}
