namespace Tonni.Modules;

public sealed class ClimateOpportunity : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid? SourceOrderId { get; set; }
    public Guid AuthorId { get; set; }
    public ushort Number { get; set; }
    public string Client { get; set; } = "";
    public string Title { get; set; } = "";
    public string Demand { get; set; } = "";
    public string Origin { get; set; } = "";
    public string Contact { get; set; } = "";
    public string Urgency { get; set; } = "";
    public DateOnly? FollowUp { get; set; }
    public decimal? Estimate { get; set; }
    public string? LossReason { get; set; }
    public DateTimeOffset Created { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ClimateQuote : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid? OpportunityId { get; set; }
    public Guid? EquipmentId { get; set; }
    public Guid? PlaceId { get; set; }
    public Guid? TechnicianId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? ContractId { get; set; }
    public Guid? ConversionOperation { get; set; }
    public ushort Number { get; set; }
    public string Client { get; set; } = "";
    public string Site { get; set; } = "";
    public string Equipment { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Payment { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore]
    public string? PaymentSnapshot { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? PresentationSnapshot { get; set; }
    public string Terms { get; set; } = "";
    public string PaymentTerms { get; set; } = "";
    public string CustomerNotes { get; set; } = "";
    public string InternalNotes { get; set; } = "";
    public string Warranty { get; set; } = "";
    public string Items { get; set; } = "[]";
    public decimal Discount { get; set; }
    public decimal Surcharge { get; set; }
    public decimal Total { get; set; }
    public DateOnly ValidUntil { get; set; }
    public DateOnly? ExecutionDay { get; set; }
    public TimeOnly? ExecutionTime { get; set; }
    public bool AutoOrder { get; set; }
    public string Destination { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ClimateQuoteEvent : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid QuoteId { get; set; }
    public int Version { get; set; }
    public string Status { get; set; } = "";
    public string Note { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}
