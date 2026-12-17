namespace Tonni.Modules;

public sealed class RentalRate : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AssetId { get; set; }
    public ushort Number { get; set; }
    public DateOnly StartsOn { get; set; }
    public decimal? Daily { get; set; }
    public decimal? Weekly { get; set; }
    public decimal? Fortnightly { get; set; }
    public decimal? Monthly { get; set; }
    public decimal Freight { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
    [System.Text.Json.Serialization.JsonIgnore]
    public string CreateHash { get; set; } = "";
}

public sealed class RentalQuote : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid OwnerId { get; set; }
    public Guid? OrderId { get; set; }
    public ushort Number { get; set; }
    public int Version { get; set; } = 1;
    public string Title { get; set; } = "";
    public string Site { get; set; } = "";
    public DateOnly Starts { get; set; }
    public DateOnly Ends { get; set; }
    public string Notes { get; set; } = "";
    public bool Invoice { get; set; }
    public decimal Total { get; set; }
    public string Snapshot { get; set; } = "";
    public string State { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public string? Respondent { get; set; }
    public string? DecisionNote { get; set; }
    public DateTimeOffset? Decided { get; set; }
    public bool Archived { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string CreateHash { get; set; } = "";
}
