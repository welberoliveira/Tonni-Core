namespace Tonni.Modules;

public sealed class PestIntakeForm : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OperationId { get; set; }
    public string Title { get; set; } = "";
    public string Introduction { get; set; } = "";
    public string? KeyHash { get; set; }
    public string? ProtectedKey { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class PestIntakeRequest : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid? FormId { get; set; }
    public string? ExternalMessageKey { get; set; }
    public string? WhatsAppUserId { get; set; }
    public Guid OperationId { get; set; }
    public ushort SequenceNumber { get; set; }
    public int FormVersion { get; set; }
    public string FormTitle { get; set; } = "";
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? Email { get; set; }
    public string Site { get; set; } = "";
    public string Demand { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? Decided { get; set; }
    public Guid? DecidedBy { get; set; }
    public Guid? ClientUnitId { get; set; }
    public Guid? OpportunityId { get; set; }
    public string? DecisionStamp { get; set; }
    public string? Reason { get; set; }
    public int Version { get; set; } = 1;
}
