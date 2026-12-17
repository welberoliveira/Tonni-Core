namespace Tonni.Modules;

public sealed class SecurityQuote : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid SiteId { get; set; }
    public string Client { get; set; } = "";
    public string Site { get; set; } = "";
    public string Address { get; set; } = "";
    public string Reference { get; set; } = "";
    public string Services { get; set; } = "";
    public decimal? Total { get; set; }
    public DateOnly? ValidUntil { get; set; }
    public string Status { get; set; } = "";
    public Guid CreatedBy { get; set; }
    public DateTimeOffset Created { get; set; }
    public Guid Operation { get; set; }
    public string CreateStamp { get; set; } = "";
    public Guid? OrderId { get; set; }
    public Guid? ConversionOperation { get; set; }
    public string? ConversionStamp { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SecurityQuoteEquipment : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid QuoteId { get; set; }
    public Guid SiteId { get; set; }
    public Guid SystemId { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
}

public sealed class SecurityQuoteEvent : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid QuoteId { get; set; }
    public int Version { get; set; }
    public DateTimeOffset Created { get; set; }
    public Guid ActorId { get; set; }
    public string Author { get; set; } = "";
    public string Status { get; set; } = "";
    public string Note { get; set; } = "";
}
