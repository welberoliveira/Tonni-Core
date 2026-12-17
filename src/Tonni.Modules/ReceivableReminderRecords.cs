namespace Tonni.Modules;

public sealed class ReceivableReminderPolicy : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OwnerId { get; set; }
    public bool Enabled { get; set; }
    public string Channel { get; set; } = "";
    public int MinuteOfDay { get; set; }
    public string Offsets { get; set; } = "[]";
    public int Version { get; set; } = 1;
}

public sealed class ReceivableReminderNotice : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ReceivableId { get; set; }
    public int PartNumber { get; set; }
    public int ReceivableVersion { get; set; }
    public int PolicyVersion { get; set; }
    public DateOnly DueOn { get; set; }
    public DateOnly Day { get; set; }
    public int Offset { get; set; }
    public string Channel { get; set; } = "";
    public string RecipientFingerprint { get; set; } = "";
    public decimal Balance { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public string? SkipReason { get; set; }
}
