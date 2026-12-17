namespace Tonni.Modules;

public sealed class RentalBooking : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid? OwnerId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? QuoteId { get; set; }
    public ushort Number { get; set; }
    public DateOnly Starts { get; set; }
    public DateOnly Ends { get; set; }
    public DateOnly? ValidUntil { get; set; }
    public decimal? AgreedAmount { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? HeldSince { get; set; }
    public DateTimeOffset? Confirmed { get; set; }
    public DateTimeOffset? Cancelled { get; set; }
    public string? Reason { get; set; }
    public string? CancelledBy { get; set; }
    public int Version { get; set; } = 1;
    [System.Text.Json.Serialization.JsonIgnore]
    public string CreateHash { get; set; } = "";
}

public sealed class RentalBookingItem : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid BookingId { get; set; }
    public Guid? AssetId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}
