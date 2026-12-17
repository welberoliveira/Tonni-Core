namespace Tonni.Modules;

public sealed class RentalPublication : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public bool Active { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class RentalStorefront : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Draft { get; set; } = "{}";
    public string? Published { get; set; }
    public byte[]? DraftBanner { get; set; }
    public string? DraftBannerType { get; set; }
    public byte[]? PublicBanner { get; set; }
    public string? PublicBannerType { get; set; }
    public int Version { get; set; } = 1;
    public int PublishedVersion { get; set; }
}

public sealed class RentalPublishedEquipment : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PublicationId { get; set; }
    public Guid AssetId { get; set; }
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public string Contact { get; set; } = "";
    public bool Visible { get; set; }
    public bool Archived { get; set; }
    public int Version { get; set; } = 1;
    public string CreateHash { get; set; } = "";
}

public sealed class RentalPublicRequest : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PublicationId { get; set; }
    public Guid AssetId { get; set; }
    public Guid OperationId { get; set; }
    public Guid? QuoteId { get; set; }
    public Guid? ClientUnitId { get; set; }
    public Guid? DecidedBy { get; set; }
    public ushort Number { get; set; }
    public string Equipment { get; set; } = "";
    public string Customer { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Site { get; set; } = "";
    public string Notes { get; set; } = "";
    public DateOnly Starts { get; set; }
    public DateOnly Ends { get; set; }
    public decimal? Estimate { get; set; }
    public string SubmissionHash { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? Decided { get; set; }
    public string Rejection { get; set; } = "";
    public int Version { get; set; } = 1;
}
