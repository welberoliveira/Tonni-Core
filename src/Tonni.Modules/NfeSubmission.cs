namespace Tonni.Modules;

public sealed class NfeSubmission : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid DraftId { get; set; }
    public Guid ActorId { get; set; }
    public Guid JobId { get; set; }
    public string AccessKey { get; set; } = "";
    public string? ReservedKey { get; set; }
    public string Digest { get; set; } = "";
    public string SignerFingerprint { get; set; } = "";
    public string StateRegistration { get; set; } = "";
    public string SourceHash { get; set; } = "";
    public byte[] SignedXml { get; set; } = [];
    public string Status { get; set; } = "";
    public string Message { get; set; } = "";
    public string? Protocol { get; set; }
    public byte[]? AuthorizedXml { get; set; }
    public int Version { get; set; } = 1;
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset Updated { get; set; }
}
