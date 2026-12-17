namespace Tonni.Modules;

public sealed class SecurityOrderAsset : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid AssetId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string Name { get; set; } = "";
    public string? Serial { get; set; }
    public string Site { get; set; } = "";
    public DateTimeOffset IncludedAt { get; set; }
    public DateTimeOffset? RemovedAt { get; set; }
}
