namespace Tonni.Modules;

public sealed class SolarProposal : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public ushort Number { get; set; }
}

public sealed class SolarProposalRevision : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ProposalId { get; set; }
    public Guid OrderId { get; set; }
    public int Number { get; set; }
    public string Title { get; set; } = "";
    public string Snapshot { get; set; } = "";
    public DateOnly ValidUntil { get; set; }
    public decimal Total { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public Guid? RegisteredEventId { get; set; }
    public Guid? AcceptedEventId { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
    public string CreateHash { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore] public string? ShareHash { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? ShareSecret { get; set; }
    public DateOnly? ShareUntil { get; set; }
    public DateTimeOffset? ShareRevokedAt { get; set; }
}
