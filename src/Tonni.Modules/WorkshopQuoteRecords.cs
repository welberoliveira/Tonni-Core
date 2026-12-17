namespace Tonni.Modules;

public sealed class WorkshopQuote : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid OperationId { get; set; }
    public string Submission { get; set; } = "";
    public ushort SequenceNumber { get; set; }
    public int Revision { get; set; }
    public int Version { get; set; } = 1;
    public string Client { get; set; } = "";
    public string OrderCode { get; set; } = "";
    public string BatchCode { get; set; } = "";
    public DateOnly ValidUntil { get; set; }
    public string? ContactEmail { get; set; }
    public decimal Total { get; set; }
    public string Status { get; set; } = "Rascunho";
    public DateTimeOffset Created { get; set; }
    public Guid CreatedActorId { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset? Presented { get; set; }
    public string Presenter { get; set; } = "";
    public DateTimeOffset? Decided { get; set; }
    public string Reviewer { get; set; } = "";
    public string Respondent { get; set; } = "";
    public string Method { get; set; } = "";
    public string Note { get; set; } = "";
    public Guid? AppliedEventId { get; set; }
}

public sealed class WorkshopQuoteLine : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid QuoteId { get; set; }
    public int Number { get; set; }
    public Guid? AssetId { get; set; }
    public Guid? CatalogServiceId { get; set; }
    public string? CatalogName { get; set; }
    public string? CatalogTaxCode { get; set; }
    public decimal? CatalogIssRate { get; set; }
    public Guid? InspectionEventId { get; set; }
    public string Serial { get; set; } = "";
    public string InspectionResult { get; set; } = "";
    public string Service { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
}
