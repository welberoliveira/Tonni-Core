namespace Tonni.Modules;

public sealed class WaterRouteSettlement : IWaterBrandDocument
{
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    [System.Text.Json.Serialization.JsonIgnore]
    public int? WaterBrandVersion { get; set; }
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RouteId { get; set; }
    public Guid AuthorId { get; set; }
    public int Revision { get; set; }
    public DateOnly Cutoff { get; set; }
    public DateTimeOffset ClosedAt { get; set; }
    public string Author { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public string Snapshot { get; set; } = "";
    public DateTimeOffset? ReopenedAt { get; set; }
    public Guid? ReopenedById { get; set; }
    public string? ReopenedBy { get; set; }
    public string? ReopenReason { get; set; }
}
