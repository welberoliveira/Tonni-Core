namespace Tonni.Modules;

public sealed class ClimateHardwareOffer
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public int Available { get; set; }
    public bool Published { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ClimateHardwareOfferRevision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OfferId { get; set; }
    public int Version { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public int Available { get; set; }
    public bool Published { get; set; }
    public string Actor { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class ClimateHardwareOrder : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AuthorId { get; set; }
    public ushort Number { get; set; }
    public string CreationFingerprint { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public string Recipient { get; set; } = "";
    public string PostalCode { get; set; } = "";
    public string Street { get; set; } = "";
    public string StreetNumber { get; set; } = "";
    public string Complement { get; set; } = "";
    public string District { get; set; } = "";
    public string City { get; set; } = "";
    public string State { get; set; } = "";
    public decimal Total { get; set; }
    public DateTimeOffset? Paid { get; set; }
    public string? PaymentReference { get; set; }
    public DateTimeOffset? Shipped { get; set; }
    public string? Carrier { get; set; }
    public string? Tracking { get; set; }
    public string? TrackingUrl { get; set; }
    public DateTimeOffset? Delivered { get; set; }
    public DateTimeOffset? Cancelled { get; set; }
    public int Revision { get; set; } = 1;
    public int Version { get; set; } = 1;

    public bool Pending => Paid is null && Cancelled is null;
}

public sealed class ClimateHardwareLine : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid OfferId { get; set; }
    public int Revision { get; set; }
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public int Quantity { get; set; }
    public decimal Amount { get; set; }
}

public sealed class ClimateHardwareEvent : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public DateTimeOffset Created { get; set; }
    public string Action { get; set; } = "";
    public string Actor { get; set; } = "";
}
