using System.Text.Json.Serialization;

namespace Tonni.Modules;

public sealed class SolarMetaConnection : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    [JsonIgnore] public string? Credential { get; set; }
    public string? AssetsJson { get; set; }
    public DateTimeOffset? ConnectedAt { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public int Version { get; set; }
}
