namespace Tonni.Modules;

public sealed class SolarHandover : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ProjectId { get; set; }
    public ushort Number { get; set; }
    public int Version { get; set; } = 1;
    public bool Active { get; set; } = true;
    public DateOnly Day { get; set; }
    public string Responsible { get; set; } = "";
    public string Recipient { get; set; } = "";
    public bool Documented { get; set; }
    public string Notes { get; set; } = "";
    public string Documents { get; set; } = "[]";
    public string? TermSettingsJson { get; set; }
    public string? TermCode { get; set; }
    public string? ProofName { get; set; }
    public string? ProofMedia { get; set; }
    public byte[]? ProofContent { get; set; }
    public string CreateHash { get; set; } = "";
    public Guid? RegisteredEventId { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? TermShareHash { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? TermShareSecret { get; set; }
    public DateOnly? TermShareUntil { get; set; }
    public DateTimeOffset? TermShareRevokedAt { get; set; }
    public int TermShareVersion { get; set; }
}
