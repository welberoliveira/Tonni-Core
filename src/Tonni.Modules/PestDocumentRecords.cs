namespace Tonni.Modules;

public sealed class PestDocument : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ResponsibleId { get; set; }
    public Guid CreatorId { get; set; }
    public Guid OperationId { get; set; }
    public Guid? InspectionId { get; set; }
    public int? InspectionVersion { get; set; }
    public Guid? RevisionId { get; set; }
    public ushort Number { get; set; }
    public string Kind { get; set; } = "";
    public string Mode { get; set; } = "";
    public string Title { get; set; } = "";
    public string Client { get; set; } = "";
    public string Responsible { get; set; } = "";
    public string RevisionLabel { get; set; } = "";
    public string Notes { get; set; } = "";
    public int Version { get; set; } = 1;
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? RegisteredAt { get; set; }
    public string? RegisteredBy { get; set; }
    public bool Archived { get; set; }
}

public sealed class PestDocumentFile : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid DocumentId { get; set; }
    public Guid OperationId { get; set; }
    public Guid ActorId { get; set; }
    public int Revision { get; set; }
    public string Name { get; set; } = "";
    public string Media { get; set; } = "";
    public string ObjectKey { get; set; } = "";
    public string Actor { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}
