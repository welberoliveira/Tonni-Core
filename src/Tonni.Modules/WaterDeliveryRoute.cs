namespace Tonni.Modules;

public sealed class WaterDeliveryRoute : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort SequenceNumber { get; set; }
    public DateOnly Day { get; set; }
    public Guid CourierId { get; set; }
    public string Courier { get; set; } = "";
    public string Vehicle { get; set; } = "";
    public decimal? Distance { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? Dispatched { get; set; }
    public DateTimeOffset? Completed { get; set; }
    public DateTimeOffset? Cancelled { get; set; }
    public string CancelReason { get; set; } = "";
    public Guid OperationId { get; set; }
    public string Submission { get; set; } = "";
    public string DispatchConfirmation { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class WaterDeliveryStop : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RouteId { get; set; }
    public Guid OrderId { get; set; }
    public Guid? ActiveOrderId { get; set; }
    public int Position { get; set; }
    public string Address { get; set; } = "";
    public string District { get; set; } = "";
    public string Window { get; set; } = "";
    public Guid SeparationEventId { get; set; }
    public DateTimeOffset? FailedAt { get; set; }
    public Guid? FailureOperation { get; set; }
    public Guid? FailureActorId { get; set; }
    public string? FailureAuthor { get; set; }
    public string? FailureReason { get; set; }
}
