namespace Tonni.Modules;

public sealed class WorkshopCertificateDelivery : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid LinkId { get; set; }
    public Guid JobId { get; set; }
    public Guid OperationId { get; set; }
    public Guid ActorId { get; set; }
    public Guid RecipientId { get; set; }
    public int RecipientVersion { get; set; }
    public int LinkVersion { get; set; }
    public string LinkHash { get; set; } = "";
    public string Channel { get; set; } = "E-mail";
    public string ProtectedEmail { get; set; } = "";
    public string ProtectedPhone { get; set; } = "";
    public DateTimeOffset Requested { get; set; }
    public DateTimeOffset? Sent { get; set; }
}
