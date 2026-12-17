namespace Tonni.Modules;

public sealed class WorkshopCertificateLink : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid DocumentId { get; set; }
    public Guid AuthorId { get; set; }
    public ushort Number { get; set; }
    public string SecretHash { get; set; } = "";
    public string ProtectedSecret { get; set; } = "";
    public string Observation { get; set; } = "";
    public DateOnly ExpiresOn { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public long AccessCount { get; set; }
    public int Version { get; set; } = 1;
}
