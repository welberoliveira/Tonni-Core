namespace Tonni.Modules;

public sealed class ClimateRecordedVisitBatch : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PlaceId { get; set; }
    public Guid RecorderId { get; set; }
    public string Submission { get; set; } = "";
}

public sealed class ClimateRecordedVisitBatchOrder : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid BatchId { get; set; }
    public Guid OrderId { get; set; }
}
