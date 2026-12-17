namespace Tonni.Modules;

public sealed class WorkshopReceivable : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? BillingEventId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string ClientName { get; set; } = "";
    public string Description { get; set; } = "";
    public string Reference { get; set; } = "";
    public string ExpectedMethod { get; set; } = "";
    public DateOnly IssuedOn { get; set; }
    public DateOnly DueOn { get; set; }
    public decimal Amount { get; set; }
    public decimal Received { get; set; }
    public string? RentalChargeTerms { get; set; }
    public decimal ClosedPrincipalCharges { get; set; }
    public bool ActivityRecorded { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancelReason { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class WorkshopReceivablePart : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ReceivableId { get; set; }
    public int Number { get; set; }
    public DateOnly DueOn { get; set; }
    public decimal Amount { get; set; }
    public decimal Received { get; set; }
    public decimal ClosedPrincipalCharges { get; set; }
}

public sealed class WorkshopReceiptPayment : IWaterBrandDocument
{
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    [System.Text.Json.Serialization.JsonIgnore]
    public int? WaterBrandVersion { get; set; }
    public Guid? CashAccountId { get; set; }
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ReceivableId { get; set; }
    public int PartNumber { get; set; } = 1;
    public Guid ActorId { get; set; }
    public ushort SequenceNumber { get; set; }
    public Guid? ReversesId { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public DateTimeOffset Created { get; set; }
    public decimal Amount { get; set; }
    public decimal? PrincipalAmount { get; set; }
    public decimal? PenaltyAmount { get; set; }
    public decimal? LateInterestAmount { get; set; }
    public string Method { get; set; } = "";
    public string Reference { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string BranchName { get; set; } = "";
    public string ActorName { get; set; } = "";
    public string? ReceiptFooter { get; set; }
}

public sealed class RentalLateChargePolicy : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public decimal PenaltyRate { get; set; }
    public decimal MonthlyInterestRate { get; set; }
    public int Version { get; set; } = 1;
}
