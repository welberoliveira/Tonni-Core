namespace Tonni.Modules;

public sealed class RentalReportFavorite : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AccountId { get; set; }
    public string View { get; set; } = "";
}

public sealed class RentalReportSchedule : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OwnerId { get; set; }
    public Guid RecipientId { get; set; }
    public string RecipientFingerprint { get; set; } = "";
    public string RecipientName { get; set; } = "";
    public string Name { get; set; } = "";
    public string View { get; set; } = "";
    public string Frequency { get; set; } = "";
    public int? Day { get; set; }
    public int MinuteOfDay { get; set; }
    public string Format { get; set; } = "";
    public Guid? EquipmentId { get; set; }
    public string? BookingStatus { get; set; }
    public string? SelectionJson { get; set; }
    public bool IncludeAmounts { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
    public DateTimeOffset? NextAt { get; set; }
}

public sealed class RentalReportOccurrence : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ScheduleId { get; set; }
    public int ScheduleVersion { get; set; }
    public DateTimeOffset Due { get; set; }
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public Guid JobId { get; set; }
    public DateTimeOffset? Sent { get; set; }
}
