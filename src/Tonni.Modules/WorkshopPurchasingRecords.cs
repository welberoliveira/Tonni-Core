namespace Tonni.Modules;

public sealed class WorkshopSupplier : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public string? TaxId { get; set; }
    public string Category { get; set; } = "";
    public string Phone { get; set; } = "";
    public string WhatsApp { get; set; } = "";
    public string Email { get; set; } = "";
    public string City { get; set; } = "";
    public string Address { get; set; } = "";
    public string Note { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class WorkshopPurchase : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid SupplierId { get; set; }
    public string SupplierName { get; set; } = "";
    public ushort SequenceNumber { get; set; }
    public DateOnly OrderedOn { get; set; }
    public DateOnly? ExpectedOn { get; set; }
    public DateOnly? LastReceivedOn { get; set; }
    public decimal? Total { get; set; }
    public decimal? Freight { get; set; }
    public string? Payment { get; set; }
    public string Status { get; set; } = "Pendente";
    public string? CancelReason { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class WorkshopPurchaseLine : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PurchaseId { get; set; }
    public Guid MaterialId { get; set; }
    public string MaterialName { get; set; } = "";
    public decimal Ordered { get; set; }
    public decimal Received { get; set; }
}

public sealed class WorkshopPurchaseReceipt : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PurchaseId { get; set; }
    public Guid ActorId { get; set; }
    public ushort SequenceNumber { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public DateTimeOffset Created { get; set; }
    public string Reference { get; set; } = "";
    public string Fingerprint { get; set; } = "";
}
