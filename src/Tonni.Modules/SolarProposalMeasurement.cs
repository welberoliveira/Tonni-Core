using System.Text.Json.Serialization;

namespace Tonni.Modules;

public sealed class SolarProposalMeasurement : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid RevisionId { get; set; }
    [JsonIgnore] public string LinkHash { get; set; } = "";
    public int SettingsVersion { get; set; }
    public DateTimeOffset ConsentAt { get; set; }
    public DateTimeOffset ValidUntil { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public DateTimeOffset? ViewAt { get; set; }
    public DateTimeOffset? PdfAt { get; set; }
}
