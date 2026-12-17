namespace Tonni.Modules;

public sealed class ClimateQrLink : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EquipmentId { get; set; }
    public Guid ClientUnitId { get; set; }
    public string KeyHash { get; set; } = "";
    public string? ProtectedKey { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ClimateQrRequest : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid LinkId { get; set; }
    public Guid ClientUnitId { get; set; }
    public ushort SequenceNumber { get; set; }
    public Guid OperationId { get; set; }
    public string Contact { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string Description { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? Decided { get; set; }
    public string? Reason { get; set; }
    public int Version { get; set; } = 1;

    public string Code() => RecordCode.Format(SequenceNumber, "SA");
}
