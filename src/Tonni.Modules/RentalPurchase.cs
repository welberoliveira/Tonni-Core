namespace Tonni.Modules;

public sealed class RentalPurchase : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid SupplierId { get; set; }
    public string Supplier { get; set; } = "";
    public Guid AuthorId { get; set; }
    public ushort SequenceNumber { get; set; }
    public DateOnly OrderedOn { get; set; }
    public DateOnly DueOn { get; set; }
    public DateOnly? LastReceivedOn { get; set; }
    public string Reference { get; set; } = "";
    public string Status { get; set; } = "";
    public string? Reason { get; set; }
    public decimal Total { get; set; }
    public decimal ReceivedTotal { get; set; }
    public string Submission { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class RentalPurchaseLine : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PurchaseId { get; set; }
    public int Number { get; set; }
    public string Description { get; set; } = "";
    public int Quantity { get; set; }
    public int Received { get; set; }
    public decimal UnitPrice { get; set; }
    public bool AddToAcervo { get; set; }
}

public sealed class RentalPurchaseReceipt : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PurchaseId { get; set; }
    public Guid LineId { get; set; }
    public Guid AuthorId { get; set; }
    public string Author { get; set; } = "";
    public ushort SequenceNumber { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public DateTimeOffset Created { get; set; }
    public int Quantity { get; set; }
    public string Reference { get; set; } = "";
    public string Submission { get; set; } = "";
}

public sealed class RentalPurchasedAsset : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ReceiptId { get; set; }
    public string Code { get; set; } = "";
}
