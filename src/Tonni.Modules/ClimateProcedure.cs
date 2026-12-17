namespace Tonni.Modules;

public sealed class ClimateProcedure : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public bool FromMaintenancePlan { get; set; }
    public int CurrentRevision { get; set; } = 1;
    public int Version { get; set; } = 1;
    public bool Active { get; set; } = true;
}

public sealed class ClimateProcedureRevision : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ProcedureId { get; set; }
    public int Revision { get; set; }
    public string Name { get; set; } = "";
    public string Service { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Source { get; set; } = "";
    public string Instructions { get; set; } = "";
    public string Sections { get; set; } = "[]";
    public bool RequirePhoto { get; set; }
    public Guid AuthorId { get; set; }
    public DateTimeOffset Published { get; set; }
}

public sealed class ClimateOrderProcedure : IBranchRecord
{
    public Guid OrderId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RevisionId { get; set; }
}
