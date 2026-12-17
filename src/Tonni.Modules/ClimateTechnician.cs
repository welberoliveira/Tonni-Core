using System.Text.Json.Serialization;

namespace Tonni.Modules;

public sealed class ClimateTechnician : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid? AccountId { get; set; }
    public Guid? InvitationId { get; set; }
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Registration { get; set; }
    public string? Specialty { get; set; }
    [JsonIgnore] public string? ProtectedCpf { get; set; }
    [JsonIgnore] public string? CpfEnding { get; set; }
    public DateOnly? HiredOn { get; set; }
    [JsonIgnore] public decimal? PlannedCommission { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}
