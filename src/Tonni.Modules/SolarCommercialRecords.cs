namespace Tonni.Modules;

public sealed class SolarCommercialAsset : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public string Kind { get; set; } = "";
}

public sealed class SolarCommercialRevision : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AssetId { get; set; }
    public int Number { get; set; }
    public int Version { get; set; } = 1;
    public string Name { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Body { get; set; } = "";
    public DateOnly? ReviewOn { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? Published { get; set; }
    public string? Publisher { get; set; }
    public bool Archived { get; set; }
    public string CreateHash { get; set; } = "";
}
