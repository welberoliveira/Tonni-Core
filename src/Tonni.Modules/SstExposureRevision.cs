namespace Tonni.Modules;

public sealed class SstExposureRevision : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RecordId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid OperationId { get; set; }
    public Guid ActorId { get; set; }
    public DateOnly From { get; set; }
    public DateOnly Through { get; set; }
    public decimal Hours { get; set; }
    public int? LostDays { get; set; }
    public int? DebitedDays { get; set; }
    public string Reference { get; set; } = "";
    public bool Archived { get; set; }
    public int Version { get; set; }
    public DateTimeOffset Created { get; set; }
}
