namespace Tonni.Modules;

public sealed class SstPpeSignature : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid WorkerId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid? DeliveryId { get; set; }
    public Guid? KitIssueId { get; set; }
    public ushort? TermNumber { get; set; }
    public Guid CreatedBy { get; set; }
    public string Code { get; set; } = "";
    public string Signer { get; set; } = "";
    public string MaskedEmail { get; set; } = "";
    public int ContactVersion { get; set; }
    public string SecretHash { get; set; } = "";
    public byte[] DocumentPdf { get; set; } = [];
    public string DocumentHash { get; set; } = "";
    public DateOnly ExpiresOn { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public DateTimeOffset? SignedAt { get; set; }
    public string? VerifiedEmail { get; set; }
    public string? Consent { get; set; }
    public byte[]? ReceiptPdf { get; set; }
    public Guid? ChallengeJobId { get; set; }
    public string? ChallengeHash { get; set; }
    public DateTimeOffset? ChallengeRequested { get; set; }
    public int Attempts { get; set; }
    public int Requests { get; set; }
    public int Version { get; set; } = 1;
}
