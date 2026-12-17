namespace Tonni.Modules;

public sealed class SolarCatalogItem : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public string Category { get; set; } = "";
    public string Name { get; set; } = "";
    public string Manufacturer { get; set; } = "";
    public string Model { get; set; } = "";
    public string Supplier { get; set; } = "";
    public decimal? PowerWatts { get; set; }
    public decimal? AreaSquareMeters { get; set; }
    public decimal? ReferencePrice { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
    public string CreateHash { get; set; } = "";
}

public sealed class SolarGenerationReference : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public string Location { get; set; } = "";
    public string Provider { get; set; } = "";
    public string SourceVersion { get; set; } = "";
    public string Note { get; set; } = "";
    public decimal Latitude { get; set; }
    public decimal Longitude { get; set; }
    public decimal Tilt { get; set; }
    public decimal Azimuth { get; set; }
    public decimal Loss { get; set; }
    public decimal SpecificYield { get; set; }
    public decimal Irradiation { get; set; }
    public int? DataFromYear { get; set; }
    public int? DataUntilYear { get; set; }
    public DateOnly ReferenceDay { get; set; }
    public DateTimeOffset Checked { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
    public string CreateHash { get; set; } = "";
}

public sealed class SolarSizingScenario : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ModuleId { get; set; }
    public Guid ResourceId { get; set; }
    public ushort Number { get; set; }
    public string Name { get; set; } = "";
    public decimal AvailableArea { get; set; }
    public int? ModuleCountOverride { get; set; }
    public string Snapshot { get; set; } = "";
    public DateTimeOffset? Confirmed { get; set; }
    public bool Active { get; set; } = true;
    public bool Selected { get; set; }
    public int Version { get; set; } = 1;
    public string CreateHash { get; set; } = "";
}

public sealed class SolarLayout : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid SizingId { get; set; }
    public Guid InverterId { get; set; }
    public ushort Number { get; set; }
    public string Name { get; set; } = "";
    public string Snapshot { get; set; } = "";
    public string? PlanName { get; set; }
    public string? PlanMedia { get; set; }
    public byte[]? PlanContent { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? ApprovedBy { get; set; }
    public bool Active { get; set; } = true;
    public bool Selected { get; set; }
    public int Version { get; set; } = 1;
    public string CreateHash { get; set; } = "";
}

public sealed class SolarComparison : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid? ChosenSizingId { get; set; }
    public ushort Number { get; set; }
    public string Name { get; set; } = "";
    public string Snapshot { get; set; } = "";
    public bool Active { get; set; } = true;
    public bool Selected { get; set; }
    public DateTimeOffset? Confirmed { get; set; }
    public int Version { get; set; } = 1;
    public string CreateHash { get; set; } = "";
}
