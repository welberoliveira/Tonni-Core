namespace Tonni.Modules;

public sealed class SecurityChecklist : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public string SystemKind { get; set; } = "";
    public int CurrentRevision { get; set; } = 1;
    public int Version { get; set; } = 1;
    public bool Active { get; set; } = true;
}

public sealed class SecurityChecklistRevision : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ChecklistId { get; set; }
    public Guid AuthorId { get; set; }
    public int Revision { get; set; }
    public string Name { get; set; } = "";
    public string Questions { get; set; } = "[]";
    [System.Text.Json.Serialization.JsonIgnore]
    public string? Definition { get; set; }
    public bool RequirePhoto { get; set; }
    public bool RequireSignature { get; set; }
    public DateTimeOffset Published { get; set; }
}

public sealed class SecurityMaintenancePlan : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid SiteId { get; set; }
    public Guid SystemId { get; set; }
    public Guid? AssetId { get; set; }
    public Guid ChecklistId { get; set; }
    public Guid TechnicianId { get; set; }
    public string Name { get; set; } = "";
    public int Months { get; set; }
    public int AnchorDay { get; set; }
    public DateOnly NextDate { get; set; }
    public TimeOnly StartTime { get; set; }
    public int Duration { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SecurityVisit : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid SiteId { get; set; }
    public Guid? SystemId { get; set; }
    public Guid? AssetId { get; set; }
    public Guid? PlanId { get; set; }
    public DateOnly? PlanDate { get; set; }
    public Guid? ChecklistRevisionId { get; set; }
    public Guid? TechnicianId { get; set; }
    public Guid? OrderId { get; set; }
    public bool DirectOrder { get; set; }
    public string Kind { get; set; } = "";
    public string Note { get; set; } = "";
    public DateTimeOffset Starts { get; set; }
    public DateTimeOffset Ends { get; set; }
    public int Version { get; set; } = 1;
    public DateTimeOffset? Cancelled { get; set; }
}
