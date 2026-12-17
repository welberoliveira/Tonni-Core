namespace Tonni.Modules;

public sealed class RentalMaintenance : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public Guid AssetId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? InspectionId { get; set; }
    public Guid ResponsibleId { get; set; }
    public DateOnly Starts { get; set; }
    public DateOnly? Expected { get; set; }
    public string Reason { get; set; } = "";
    public string Notes { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public DateOnly? ReleasedOn { get; set; }
    public DateTimeOffset? Finished { get; set; }
    public string Resolution { get; set; } = "";
    public bool Cancelled { get; set; }
    public int Version { get; set; } = 1;
    [System.Text.Json.Serialization.JsonIgnore]
    public string CreateHash { get; set; } = "";
}
