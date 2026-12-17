namespace Tonni.Modules;

public sealed class WorkshopCashEntry : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AuthorId { get; set; }
    public ushort SequenceNumber { get; set; }
    public DateOnly Day { get; set; }
    public string Kind { get; set; } = "";
    public string Description { get; set; } = "";
    public string Reference { get; set; } = "";
    public string? Category { get; set; }
    public Guid? FinancialCategoryId { get; set; }
    public RentalFinancialCategory? ManagedCategory { get; set; }
    public Guid? SupplierId { get; set; }
    public string? SupplierName { get; set; }
    public Guid? CashAccountId { get; set; }
    public string Author { get; set; } = "";
    public decimal Amount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string Submission { get; set; } = "";
    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancelReason { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class RentalFinancialCategory : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Description { get; set; } = "";
    public string? DreLine { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class RentalDreAdjustment : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort SequenceNumber { get; set; }
    public DateOnly Day { get; set; }
    public string Kind { get; set; } = "";
    public bool Direct { get; set; }
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class RentalCashAccount : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class WorkshopCashClosing : IWaterBrandDocument
{
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    [System.Text.Json.Serialization.JsonIgnore]
    public int? WaterBrandVersion { get; set; }
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AuthorId { get; set; }
    public ushort SequenceNumber { get; set; }
    public DateOnly Month { get; set; }
    public int Revision { get; set; }
    public DateTimeOffset ClosedAt { get; set; }
    public string Author { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string BranchName { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public string Snapshot { get; set; } = "";
    public DateTimeOffset? ReopenedAt { get; set; }
    public string? ReopenedBy { get; set; }
    public string? ReopenReason { get; set; }
}
