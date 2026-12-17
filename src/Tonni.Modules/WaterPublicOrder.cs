namespace Tonni.Modules;

public sealed class WaterPublicLink : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string Key { get; set; } = "";
    public string Reference { get; set; } = "";
    public string Placement { get; set; } = "";
    public Guid? ClientUnitId { get; set; }
    public long Visits { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class WaterPublicLinkProduct : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid LinkId { get; set; }
    public Guid ProductId { get; set; }
}

public sealed class WaterPublicRequest : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort SequenceNumber { get; set; }
    public Guid LinkId { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public Guid OperationId { get; set; }
    public string Submission { get; set; } = "";
    public string Customer { get; set; } = "";
    public string Phone { get; set; } = "";
    public string PostalCode { get; set; } = "";
    public string Street { get; set; } = "";
    public string Number { get; set; } = "";
    public string District { get; set; } = "";
    public string City { get; set; } = "";
    public string State { get; set; } = "";
    public int Quantity { get; set; }
    public string Mode { get; set; } = "";
    public string Payment { get; set; } = "";
    public Guid PriceId { get; set; }
    public int PriceVersion { get; set; }
    public DateOnly PriceStartsOn { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Fee { get; set; }
    public decimal Total { get; set; }
    public Guid? ClientUnitId { get; set; }
    public Guid? AddressId { get; set; }
    public Guid? OrderId { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? Decided { get; set; }
    public Guid? DecidedBy { get; set; }
    public string Reason { get; set; } = "";
    public int Version { get; set; } = 1;
}
