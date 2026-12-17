using System.Text.Json.Serialization;

namespace Tonni.Modules;

public sealed class SolarMetaLead : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public string FacebookPage { get; set; } = "";
    public string ExternalId { get; set; } = "";
    public string FormId { get; set; } = "";
    public string FormName { get; set; } = "";
    public string Name { get; set; } = "";
    [JsonIgnore] public string Contact { get; set; } = "";
    public DateTimeOffset Submitted { get; set; }
    public DateTimeOffset Imported { get; set; }
    public Guid ImportedBy { get; set; }
    public bool Archived { get; set; }
    public Guid? OpportunityId { get; set; }
    public int Version { get; set; } = 1;
}
