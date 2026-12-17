namespace Tonni.Modules;

public sealed class RentalPlan : ICompanyRecord
{
    public Guid CompanyId { get; set; }
    public string Name { get; set; } = "";
    public DateOnly StartsOn { get; set; }
    public DateOnly? EndsOn { get; set; }
    public string UpdatedBy { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class RentalPlanInvoice : ICompanyRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public ushort Number { get; set; }
    public string Reference { get; set; } = "";
    public string PlanName { get; set; } = "";
    public DateOnly Period { get; set; }
    public DateOnly DueOn { get; set; }
    public decimal Amount { get; set; }
    public decimal Received { get; set; }
    public string PixReceiver { get; set; } = "";
    public string PixCity { get; set; } = "";
    public string ProtectedPixKey { get; set; } = "";
    public string IssuedBy { get; set; } = "";
    public DateTimeOffset IssuedAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string CancelledBy { get; set; } = "";
    public string CancellationReason { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class RentalPlanPayment : ICompanyRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid InvoiceId { get; set; }
    public string Reference { get; set; } = "";
    public decimal Amount { get; set; }
    public string Method { get; set; } = "";
    public DateOnly PaidOn { get; set; }
    public string RecordedBy { get; set; } = "";
    public DateTimeOffset RecordedAt { get; set; }
    public DateTimeOffset? ReversedAt { get; set; }
    public string ReversedBy { get; set; } = "";
    public string ReversalReason { get; set; } = "";
}
