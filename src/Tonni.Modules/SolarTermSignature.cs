namespace Tonni.Modules;

public sealed class SolarTermSignature : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid DocumentId { get; set; }
    public Guid CreatedBy { get; set; }
    public string Signer { get; set; } = "";
    public string Recipient { get; set; } = "";
    public string MaskedEmail { get; set; } = "";
    public string SecretHash { get; set; } = "";
    public string? ShareSecret { get; set; }
    public string DocumentHash { get; set; } = "";
    public DateOnly ExpiresOn { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public DateTimeOffset? SignedAt { get; set; }
    public string? Consent { get; set; }
    public byte[]? ReceiptPdf { get; set; }
    public Guid? ChallengeJobId { get; set; }
    public string? ChallengeHash { get; set; }
    public DateTimeOffset? ChallengeRequested { get; set; }
    public int Attempts { get; set; }
    public int Requests { get; set; }
    public int Version { get; set; } = 1;
}
