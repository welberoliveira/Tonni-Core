namespace Tonni.Modules;

public sealed class SstChecklist : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public int Revision { get; set; } = 1;
    public int Version { get; set; } = 1;
    public bool Active { get; set; } = true;
}

public sealed class SstChecklistRevision : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ChecklistId { get; set; }
    public int Revision { get; set; }
    public string Name { get; set; } = "";
    public string Questions { get; set; } = "";
    public bool EvidenceRequired { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class SstInspection : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid? GroupId { get; set; }
    public Guid? ChecklistId { get; set; }
    public int? ChecklistRevision { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public Guid ResponsibleId { get; set; }
    public string Responsible { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Location { get; set; } = "";
    public DateOnly? Day { get; set; }
    public string Answers { get; set; } = "{}";
    public string Deviation { get; set; } = "";
    public Guid? DeviationCategoryId { get; set; }
    public string? ObservedEmployment { get; set; }
    public Guid? ObservedContractorId { get; set; }
    public DateTimeOffset? Completed { get; set; }
    public Guid? CompletionOperation { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstInspectionEvidence : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid InspectionId { get; set; }
    public Guid OperationId { get; set; }
    public string Name { get; set; } = "";
    public string MediaType { get; set; } = "";
    public string ObjectKey { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}
