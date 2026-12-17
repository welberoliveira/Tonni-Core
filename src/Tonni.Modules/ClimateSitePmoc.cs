namespace Tonni.Modules;

public sealed class ClimateSitePmoc : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid PlaceId { get; set; }
    public ushort Number { get; set; }
    public int Version { get; set; } = 1;
    public string Draft { get; set; } = "{}";
    public DateTimeOffset Changed { get; set; }
    public DateTimeOffset? Archived { get; set; }
}

public sealed class ClimateSitePmocEdition : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PmocId { get; set; }
    public int Revision { get; set; }
    public int DraftVersion { get; set; }
    public string Digest { get; set; } = "";
    public string Snapshot { get; set; } = "{}";
    public byte[] Pdf { get; set; } = [];
    public DateOnly StartsOn { get; set; }
    public DateOnly ValidUntil { get; set; }
    public DateTimeOffset Issued { get; set; }
    public Guid AuthorId { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset? Revoked { get; set; }
    public string? RevocationReason { get; set; }
}
