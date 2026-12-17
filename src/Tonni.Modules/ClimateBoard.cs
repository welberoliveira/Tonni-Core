namespace Tonni.Modules;

public sealed class ClimateBoard : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid SensorId { get; set; }
    public string Hardware { get; set; } = "";
    public string Model { get; set; } = "";
    public string Serial { get; set; } = "";
    public bool Active { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ProvisionedAt { get; set; }
    public Guid? OwnerId { get; set; }
    public string? KeyHash { get; set; }
    public DateTimeOffset? LastContactAt { get; set; }
    public string? Firmware { get; set; }
    public int? SignalDbm { get; set; }
    public int Version { get; set; } = 1;
}
