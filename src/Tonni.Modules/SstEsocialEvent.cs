namespace Tonni.Modules;

public sealed class SstEsocialEvent : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EmployerId { get; set; }
    public Guid SourceId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? AbsenceStartId { get; set; }
    public DateOnly? AbsenceEndOn { get; set; }
    public Guid CreatorId { get; set; }
    public Guid OperationId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string Kind { get; set; } = "";
    public string Environment { get; set; } = "";
    public string Reference { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public int CurrentRevision { get; set; } = 1;
    public int Version { get; set; } = 1;
}

public sealed class SstEsocialEventRevision : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EventId { get; set; }
    public Guid ReviewerId { get; set; }
    public string Reviewer { get; set; } = "";
    public int Number { get; set; } = 1;
    public string SourceSnapshot { get; set; } = "";
    public string WorkerDocument { get; set; } = "";
    public string Reason { get; set; } = "";
    public string PreviousReceipt { get; set; } = "";
    public string XmlId { get; set; } = "";
    public string Xml { get; set; } = "";
    public Guid? SendJobId { get; set; }
    public string Status { get; set; } = "Rascunho";
    public string Protocol { get; set; } = "";
    public string Receipt { get; set; } = "";
    public DateTimeOffset Updated { get; set; }
}

public sealed class SstEsocialEventJob : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RevisionId { get; set; }
}
