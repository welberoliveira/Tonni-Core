namespace Tonni.Modules;

public sealed class SecurityReportDeliverySettings : IBranchRecord
{
    public Guid BranchId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid OwnerId { get; set; }
    public bool Automatic { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SecurityReportDelivery : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid DocumentId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid ActorId { get; set; }
    public Guid OperationId { get; set; }
    public Guid? JobId { get; set; }
    public int? SettingsVersion { get; set; }
    public Guid RecipientId { get; set; }
    public int RecipientVersion { get; set; }
    public string Channel { get; set; } = "";
    public string Stamp { get; set; } = "";
    public string? TokenHash { get; set; }
    public string ProtectedRecipient { get; set; } = "";
    public DateTimeOffset Requested { get; set; }
    public DateTimeOffset? Expires { get; set; }
    public DateTimeOffset? Sent { get; set; }
    public DateTimeOffset? Revoked { get; set; }
}
