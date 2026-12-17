namespace Tonni.Modules;

public sealed class RentalCalendarSettings : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string CalendarId { get; set; } = "";
    public bool Enabled { get; set; }
    public int Version { get; set; } = 1;
    public Guid? ScanJobId { get; set; }
    public DateTimeOffset? LastChecked { get; set; }
}

public sealed class RentalCalendarItem : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Kind { get; set; } = "";
    public Guid SourceId { get; set; }
    public int Generation { get; set; } = 1;
    public string Fingerprint { get; set; } = "";
    public DateTimeOffset Synced { get; set; }
    public bool Removed { get; set; }
}
