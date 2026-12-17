namespace Tonni.Modules;

public sealed class WaterVesselType : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class WaterVesselProduct : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ProductId { get; set; }
    public Guid TypeId { get; set; }
}

public sealed class WaterVesselMovement : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort SequenceNumber { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid TypeId { get; set; }
    public string Kind { get; set; } = "";
    public int Quantity { get; set; }
    public int PendingDelta { get; set; }
    public int LoanDelta { get; set; }
    public string Condition { get; set; } = "";
    public DateTimeOffset Recorded { get; set; }
    public Guid ActorId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? EventId { get; set; }
    public Guid? LoanId { get; set; }
    public Guid? Operation { get; set; }
    public string? InputStamp { get; set; }
}

public sealed class WaterVesselLoan : IWaterBrandDocument
{
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    [System.Text.Json.Serialization.JsonIgnore]
    public int? WaterBrandVersion { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort SequenceNumber { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid TypeId { get; set; }
    public string ClientName { get; set; } = "";
    public string TypeName { get; set; } = "";
    public int Quantity { get; set; }
    public int Returned { get; set; }
    public DateOnly DeliveryDay { get; set; }
    public DateOnly Due { get; set; }
    public string Responsible { get; set; } = "";
    public decimal? ReplacementValue { get; set; }
    public string Terms { get; set; } = "";
    public DateTimeOffset? Issued { get; set; }
    public DateTimeOffset? Cancelled { get; set; }
    public string CancelReason { get; set; } = "";
    public Guid CreatedBy { get; set; }
    public Guid CreateOperation { get; set; }
    public string CreateStamp { get; set; } = "";
    public int Version { get; set; } = 1;
}
