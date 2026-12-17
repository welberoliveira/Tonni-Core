namespace Tonni.Modules;

public sealed class PestFieldResource : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OperationId { get; set; }
    public Guid ResponsibleId { get; set; }
    public ushort Number { get; set; }
    public string Identification { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool Available { get; set; } = true;
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class PestResourceMember : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ResourceId { get; set; }
    public Guid AccountId { get; set; }
}

public sealed class PestRoute : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public DateOnly Day { get; set; }
    public Guid TeamId { get; set; }
    public Guid? VehicleId { get; set; }
    public string Team { get; set; } = "";
    public string Vehicle { get; set; } = "";
    public string Status { get; set; } = "";
    public string Reason { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class PestRouteStop : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RouteId { get; set; }
    public Guid VisitId { get; set; }
    public Guid OrderId { get; set; }
    public int Position { get; set; }
    public string Client { get; set; } = "";
    public string Site { get; set; } = "";
    public string Technician { get; set; } = "";
    public DateTimeOffset Starts { get; set; }
    public DateTimeOffset Ends { get; set; }
}
