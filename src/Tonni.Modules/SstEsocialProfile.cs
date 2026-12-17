namespace Tonni.Modules;

public sealed class SstEsocialProfile : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EmployerId { get; set; }
    public Guid CreatedBy { get; set; }
    public Guid OperationId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string Environment { get; set; } = "";
    public string Registration { get; set; } = "";
    public string Transmitter { get; set; } = "";
    public string Reference { get; set; } = "";
    public string Representative { get; set; } = "";
    public DateOnly ValidUntil { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstEsocialCheck : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ProfileId { get; set; }
    public Guid OperationId { get; set; }
    public Guid ActorId { get; set; }
    public string Actor { get; set; } = "";
    public int ProfileVersion { get; set; }
    public string Result { get; set; } = IntegrationCatalog.Queued;
    public string Detail { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public DateTimeOffset? CertificateExpiry { get; set; }
    public DateTimeOffset Requested { get; set; }
    public DateTimeOffset? Finished { get; set; }
}
