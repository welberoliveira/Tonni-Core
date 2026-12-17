namespace Tonni.Modules;

public sealed class ClimateCustomerAccess : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid? PlaceId { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public DateTimeOffset InvitedAt { get; set; }
    public DateTimeOffset InviteExpires { get; set; }
    public DateTimeOffset? ActivatedAt { get; set; }
    public DateTimeOffset? LastLogin { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? LoginHash { get; set; }
    public DateTimeOffset? LoginExpires { get; set; }
    public DateTimeOffset? LoginRequested { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ClimateCustomerSession : IBranchRecord
{
    public string Hash { get; set; } = "";
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid AccessId { get; set; }
    public DateTimeOffset Expires { get; set; }
    public bool Revoked { get; set; }
}
