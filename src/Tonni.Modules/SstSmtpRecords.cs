namespace Tonni.Modules;

public sealed class SstSmtpProfile : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Host { get; set; } = "";
    public int Port { get; set; }
    public string Security { get; set; } = "";
    public string Username { get; set; } = "";
    public string? ProtectedPassword { get; set; }
    public string SenderName { get; set; } = "";
    public string SenderEmail { get; set; } = "";
    public bool Enabled { get; set; }
    public int Version { get; set; } = 1;
    public DateTimeOffset Updated { get; set; }
}

public sealed class SstSmtpTest : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ActorId { get; set; }
    public Guid Operation { get; set; }
    public int ProfileVersion { get; set; }
    public string? ProtectedPayload { get; set; }
    public string Status { get; set; } = "";
    public string? Result { get; set; }
    public DateTimeOffset Requested { get; set; }
    public DateTimeOffset? Finished { get; set; }
}
