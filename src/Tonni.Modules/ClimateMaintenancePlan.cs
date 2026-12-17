namespace Tonni.Modules;

public sealed class ClimateMaintenancePlan : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
    public int CurrentRevision { get; set; } = 1;
}

public sealed class ClimateMaintenancePlanRevision : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PlanId { get; set; }
    public int Revision { get; set; }
    public string Name { get; set; } = "";
    public string Frequency { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Types { get; set; } = "[]";
    public int TypeCount { get; set; }
    public string Items { get; set; } = "[]";
    public int ItemCount { get; set; }
    public Guid AuthorId { get; set; }
    public DateTimeOffset Published { get; set; }
}

public sealed class ClimateMaintenanceApplication : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PlanId { get; set; }
    public Guid RevisionId { get; set; }
    public Guid EquipmentId { get; set; }
    public Guid TechnicianId { get; set; }
    public Guid? ContractId { get; set; }
    public DateOnly FirstDay { get; set; }
    public DateTimeOffset Created { get; set; }
    public bool Active { get; set; } = true;
}

public sealed class ClimateMeterReading : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EquipmentId { get; set; }
    public Guid AuthorId { get; set; }
    public decimal Hours { get; set; }
    public DateTimeOffset Created { get; set; }
}

