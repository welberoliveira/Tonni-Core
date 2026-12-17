namespace Tonni.Modules;

public sealed class ExtinguisherAssetProfile : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public string Agent { get; set; } = "";
    public string Capacity { get; set; } = "";
    public string? FireClass { get; set; }
    public string? SealNumber { get; set; }
    public string? Manufacturer { get; set; }
    public DateOnly? InitialReview { get; set; }
    public string? QrReference { get; set; }
    public string? Notes { get; set; }
}
