namespace Tonni.Modules;

public sealed class ExtinguisherRoute : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort SequenceNumber { get; set; }
    public Guid OperationId { get; set; }
    public string Submission { get; set; } = "";
    public DateOnly Day { get; set; }
    public Guid TechnicianId { get; set; }
    public string Technician { get; set; } = "";
    public decimal? Distance { get; set; }
    public Guid? CarrierId { get; set; }
    public string? CarrierName { get; set; }
    public string? CarrierPhone { get; set; }
    public int Version { get; set; } = 1;
    public DateTimeOffset? Dispatched { get; set; }
    public DateTimeOffset? Completed { get; set; }
    public DateTimeOffset? Cancelled { get; set; }
    public string CancelReason { get; set; } = "";
}

public sealed class ExtinguisherRouteStop : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RouteId { get; set; }
    public Guid OrderId { get; set; }
    public Guid? ActiveOrderId { get; set; }
    public int Position { get; set; }
    public string Stage { get; set; } = "";
    public string Client { get; set; } = "";
    public string Address { get; set; } = "";
    public string Window { get; set; } = "";
    public Guid? EventId { get; set; }
    public DateOnly? ConfirmedOn { get; set; }
}
