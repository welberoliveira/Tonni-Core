namespace Tonni.Modules;

public sealed class SstComplaintChannel : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public bool PublicIntake { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SstComplaintReviewer : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ChannelId { get; set; }
    public Guid AccountId { get; set; }
    public bool Active { get; set; }
}

public sealed class SstComplaint : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ChannelId { get; set; }
    public Guid OperationId { get; set; }
    public Guid? EstablishmentId { get; set; }
    public string? TrackingHash { get; set; }
    public ushort Number { get; set; }
    public string Category { get; set; } = "";
    public string Status { get; set; } = "";
    public string ProtectedStatement { get; set; } = "";
    public DateTimeOffset Received { get; set; }
    public DateTimeOffset? Closed { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SstComplaintEvent : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ComplaintId { get; set; }
    public Guid OperationId { get; set; }
    public Guid? ActorId { get; set; }
    public string Actor { get; set; } = "";
    public string Action { get; set; } = "";
    public string ProtectedNote { get; set; } = "";
    public bool VisibleToReporter { get; set; }
    public DateTimeOffset At { get; set; }
    public int Version { get; set; }
}

public sealed class SstComplaintEvidence : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ComplaintId { get; set; }
    public string Media { get; set; } = "";
    public string Extension { get; set; } = "";
    public byte[] ProtectedContent { get; set; } = [];
    public DateTimeOffset Created { get; set; }
}
