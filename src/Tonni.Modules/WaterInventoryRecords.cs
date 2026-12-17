namespace Tonni.Modules;

public sealed class WaterStockMovement : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public ushort SequenceNumber { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ProductId { get; set; }
    public string Kind { get; set; } = "";
    public int Quantity { get; set; }
    public int Delta { get; set; }
    public int Before { get; set; }
    public int After { get; set; }
    public string Note { get; set; } = "";
    public DateOnly Day { get; set; }
    public DateTimeOffset Recorded { get; set; }
    public Guid? ActorId { get; set; }
    public Guid? OperationId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? EventId { get; set; }
    public Guid? PurchaseId { get; set; }
}

public sealed class WaterStockCost : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ActorId { get; set; }
    public decimal Total { get; set; }
    public string Note { get; set; } = "";
    public DateTimeOffset Recorded { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class WaterSupplier : IBranchRecord
{
    public const string CodePrefix = "FO";
    public Guid Id { get; set; } = Guid.NewGuid();
    public ushort SequenceNumber { get; set; }
    public string Code => RecordCode.Format(SequenceNumber, CodePrefix);
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? TaxId { get; set; }
    public string? WhatsApp { get; set; }
    public string? BusinessArea { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class WaterPurchase : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public ushort SequenceNumber { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ProductId { get; set; }
    public Guid SupplierId { get; set; }
    public string SupplierName { get; set; } = "";
    public int Quantity { get; set; }
    public decimal? Value { get; set; }
    public DateOnly? Expected { get; set; }
    public DateOnly? Received { get; set; }
    public DateTimeOffset? Cancelled { get; set; }
    public Guid CreatedBy { get; set; }
    public Guid CreateOperation { get; set; }
    public string CreateStamp { get; set; } = "";
    public string CancelReason { get; set; } = "";
    public int Version { get; set; } = 1;
}
