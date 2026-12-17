namespace Tonni.Modules;

public sealed class ClimateRecordedVisit : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid RecorderId { get; set; }
    public string Submission { get; set; } = "";
    public DateTimeOffset Performed { get; set; }
    public bool TimeKnown { get; set; }
    public string Kind { get; set; } = "";
    public string Performer { get; set; } = "";
    public bool External { get; set; }
    public string Service { get; set; } = "";
    public string CleaningProduct { get; set; } = "";
    public string Parts { get; set; } = "";
    public string Note { get; set; } = "";
    public string? Temperature { get; set; }
    public string? RepairJson { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ClimateVisitEvidence : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid VisitId { get; set; }
    public string Name { get; set; } = "";
    public string MediaType { get; set; } = "";
    public bool Signature { get; set; }
    public bool Sheet { get; set; }
    public byte[] Content { get; set; } = [];
}
