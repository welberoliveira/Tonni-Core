namespace Tonni.Modules;

public sealed class PestAsset : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid? AddressId { get; set; }
    public Guid? AreaId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Category { get; set; } = "";
    public string Name { get; set; } = "";
    public string Reference { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class PestInspection : IPestServicePlaceRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid? PlaceId { get; set; }
    public Guid AreaId { get; set; }
    public Guid PointId { get; set; }
    public Guid? PestId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid RecorderId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Client { get; set; } = "";
    public string Site { get; set; } = "";
    public string Area { get; set; } = "";
    public string Point { get; set; } = "";
    public string Pest { get; set; } = "";
    public string Recorder { get; set; } = "";
    public string Evidence { get; set; } = "";
    public string Action { get; set; } = "";
    public string Status { get; set; } = "";
    public string Review { get; set; } = "";
    public string Reviewer { get; set; } = "";
    public string CancellationReason { get; set; } = "";
    public DateOnly InspectedOn { get; set; }
    public DateTimeOffset? RegisteredAt { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public int Version { get; set; } = 1;
}
