namespace Tonni.Modules;

public sealed class WorkshopPayable : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid SupplierId { get; set; }
    public Guid? PurchaseId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string SupplierName { get; set; } = "";
    public string Description { get; set; } = "";
    public string Reference { get; set; } = "";
    public string? DreLine { get; set; }
    public string? ExpenseCategory { get; set; }
    public Guid? ExpensePlanId { get; set; }
    public DateOnly? ExpenseDueOn { get; set; }
    public DateOnly IssuedOn { get; set; }
    public decimal Total { get; set; }
    public bool ActivityRecorded { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancelReason { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class WorkshopPayablePart : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PayableId { get; set; }
    public int Number { get; set; }
    public DateOnly DueOn { get; set; }
    public decimal Amount { get; set; }
    public decimal Paid { get; set; }
}

public sealed class WorkshopPayablePayment : IBranchRecord
{
    public Guid? CashAccountId { get; set; }
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PayableId { get; set; }
    public int Number { get; set; }
    public Guid ActorId { get; set; }
    public DateOnly PaidOn { get; set; }
    public DateTimeOffset Created { get; set; }
    public decimal Amount { get; set; }
    public string Method { get; set; } = "";
    public string Reference { get; set; } = "";
    public Guid? ReversesId { get; set; }
}
