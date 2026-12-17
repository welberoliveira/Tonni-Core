namespace Tonni.Modules;

public sealed class ClimateSiteMaintenanceEdition : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PlaceId { get; set; }
    public ushort Number { get; set; }
    public string Category { get; set; } = "";
    public DateOnly ValidUntil { get; set; }
    public bool IncludesCost { get; set; }
    public bool Signed { get; set; }
    public Guid AuthorId { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset Issued { get; set; }
    public Guid? ReplacesId { get; set; }
    public DateTimeOffset? Revoked { get; set; }
    public string? RevocationReason { get; set; }
    public string? VerificationHash { get; set; }
    public string Digest { get; set; } = "";
    public string Snapshot { get; set; } = "{}";
    public byte[] Pdf { get; set; } = [];
}
