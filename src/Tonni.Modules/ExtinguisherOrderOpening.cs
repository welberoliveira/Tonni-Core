namespace Tonni.Modules;

public sealed class ExtinguisherOrderOpening : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ClientUnitId { get; set; }
    public string Description { get; set; } = "";
    public int? PromisedMinute { get; set; }
    public Guid? AddressId { get; set; }
    public Guid? ContactId { get; set; }
    public string Address { get; set; } = "";
    public decimal? EstimatedAmount { get; set; }
}
