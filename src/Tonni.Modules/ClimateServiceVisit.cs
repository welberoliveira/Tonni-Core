namespace Tonni.Modules;

public sealed class ClimateServiceVisit : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid PlaceId { get; set; }
    public Guid? TechnicianId { get; set; }
    public DateOnly PlannedOn { get; set; }
    public DateTimeOffset? Starts { get; set; }
    public DateTimeOffset? Ends { get; set; }
    public DateTimeOffset? Arrived { get; set; }
    public DateTimeOffset? Closed { get; set; }
    public DateTimeOffset? Cancelled { get; set; }
    public Guid? ArrivalActorId { get; set; }
    public Guid? ClosingActorId { get; set; }
    public bool Automatic { get; set; }
    public string Note { get; set; } = "";
    public string? Submission { get; set; }
    public string? Signer { get; set; }
    public string? Conclusion { get; set; }
    public string? ClosingProof { get; set; }
    public byte[]? Report { get; set; }
    public ushort SequenceNumber { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ClimateServiceVisitOrder : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid VisitId { get; set; }
    public Guid OrderId { get; set; }
    public DateTimeOffset? Released { get; set; }
}
