namespace Tonni.Modules;

public sealed class SstArchiveDocument : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid? EstablishmentId { get; set; }
    public Guid? WorkerId { get; set; }
    public Guid? CipaCycleId { get; set; }
    public Guid? ThirdPartyId { get; set; }
    public Guid CreatorId { get; set; }
    public ushort SequenceNumber { get; set; }
    public int CurrentRevision { get; set; } = 1;
    public int Version { get; set; } = 1;
    public bool Active { get; set; } = true;
    public bool Clinical { get; set; }
    public bool Financial { get; set; }
}

public sealed class SstArchiveRevision : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid DocumentId { get; set; }
    public Guid OperationId { get; set; }
    public Guid ActorId { get; set; }
    public int Number { get; set; }
    public string RequestHash { get; set; } = "";
    public string Title { get; set; } = "";
    public string Category { get; set; } = "";
    public DateOnly? StartsOn { get; set; }
    public DateOnly? EndsOn { get; set; }
    public string Name { get; set; } = "";
    public string MediaType { get; set; } = "";
    public string ObjectKey { get; set; } = "";
    public string FileHash { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class SstArchiveRule : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EmployerId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string Scope { get; set; } = "";
    public bool AttachmentRequired { get; set; }
    public int? AttachmentDays { get; set; }
    public bool ValidityRequired { get; set; }
    public int? ValidityDays { get; set; }
    public int? ReminderDays { get; set; }
    public bool ApprovalRequired { get; set; }
    public DateOnly? RecurrenceStart { get; set; }
    public int? RecurrenceMonths { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstArchiveAppliedRule : IBranchRecord
{
    public Guid RevisionId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RuleId { get; set; }
    public int RuleVersion { get; set; }
    public string RuleName { get; set; } = "";
    public bool AttachmentRequired { get; set; }
    public DateOnly? AttachBy { get; set; }
    public DateOnly? RenewOn { get; set; }
    public DateOnly? WarnOn { get; set; }
    public bool ApprovalRequired { get; set; }
    public bool? Approved { get; set; }
    public Guid? ReviewerId { get; set; }
    public string? Reviewer { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset? Decided { get; set; }
}

public sealed class SstArchiveRuleRecipient : IBranchRecord
{
    public Guid RuleId { get; set; }
    public Guid AccountId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
}

public sealed class SstArchiveMail : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RevisionId { get; set; }
    public Guid AccountId { get; set; }
    public string Kind { get; set; } = "";
    public DateOnly Due { get; set; }
    public DateTimeOffset? Sent { get; set; }
    public DateTimeOffset? Canceled { get; set; }
}
