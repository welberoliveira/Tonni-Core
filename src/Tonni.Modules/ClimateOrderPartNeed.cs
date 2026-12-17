namespace Tonni.Modules;

public sealed class ClimateOrderPartNeed : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid? PartId { get; set; }
    public string PartName { get; set; } = "";
    public string Unit { get; set; } = "";
    public decimal Quantity { get; set; }
    public string Note { get; set; } = "";
    public Guid OpenedBy { get; set; }
    public DateTimeOffset Opened { get; set; }
    public Guid? CloseOperationId { get; set; }
    public Guid? ClosedBy { get; set; }
    public DateTimeOffset? Closed { get; set; }
    public string? Outcome { get; set; }
    public string? Resolution { get; set; }
    public int Version { get; set; } = 1;
}
