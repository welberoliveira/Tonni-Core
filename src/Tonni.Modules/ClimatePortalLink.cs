namespace Tonni.Modules;

public sealed class ClimatePortalLink : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid PlaceId { get; set; }
    public Guid? StageDocumentId { get; set; }
    public Guid? QuoteId { get; set; }
    public Guid? PaymentPresentation { get; set; }
    public Guid? PixRevision { get; set; }
    public Guid? WarrantyId { get; set; }
    public Guid? SitePmocEditionId { get; set; }
    public Guid AuthorId { get; set; }
    public ushort Number { get; set; }
    public string SecretHash { get; set; } = "";
    public string Client { get; set; } = "";
    public string Place { get; set; } = "";
    public string Document { get; set; } = "";
    public string Equipment { get; set; } = "";
    public string FileName { get; set; } = "";
    public byte[] Pdf { get; set; } = [];
    public DateOnly ExpiresOn { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public int Version { get; set; } = 1;
}
