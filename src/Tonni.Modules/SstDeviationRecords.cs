namespace Tonni.Modules;

public sealed class SstDeviationCategory : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid? ParentId { get; set; }
    public ushort Number { get; set; }
    public string Name { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstDeviationGoal : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AuditorId { get; set; }
    public Guid? LeaderId { get; set; }
    public Guid? EstablishmentId { get; set; }
    public int Year { get; set; }
    public string Route { get; set; } = "";
    public string InspectionTargets { get; set; } = "[]";
    public string DeviationTargets { get; set; } = "[]";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}
