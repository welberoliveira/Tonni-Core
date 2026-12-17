namespace Tonni.Modules;

public sealed class PestVisit : IPestServicePlaceRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid? PlaceId { get; set; }
    public Guid TechnicianId { get; set; }
    public Guid? PreviousId { get; set; }
    public Guid? InspectionId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Kind { get; set; } = "";
    public string Client { get; set; } = "";
    public string Site { get; set; } = "";
    public string Contract { get; set; } = "";
    public int? IntervalDays { get; set; }
    public string Reason { get; set; } = "";
    public string PreviousResult { get; set; } = "";
    public string Result { get; set; } = "";
    public string Cancellation { get; set; } = "";
    public DateTimeOffset Starts { get; set; }
    public DateTimeOffset Ends { get; set; }
    public DateTimeOffset? Completed { get; set; }
    public decimal? TreatedArea { get; set; }
    public DateTimeOffset? Cancelled { get; set; }
    public int Version { get; set; } = 1;
}
