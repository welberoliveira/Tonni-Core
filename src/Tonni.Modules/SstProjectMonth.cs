namespace Tonni.Modules;

public sealed class SstProjectMonth : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ClientUnitId { get; set; }
    public DateOnly Period { get; set; }
    public string Snapshot { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public int ProjectVersion { get; set; }
    public DateTimeOffset Registered { get; set; }
    public Guid ActorId { get; set; }
    public decimal? MonthlyFee { get; set; }
    public Guid? ReceivableId { get; set; }
    public Guid? BillingOperation { get; set; }
    public Guid? ArchiveDocumentId { get; set; }
}
