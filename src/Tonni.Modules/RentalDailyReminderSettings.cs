namespace Tonni.Modules;

public sealed class RentalDailyReminderSettings : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OwnerId { get; set; }
    public bool Enabled { get; set; }
    public bool Rentals { get; set; }
    public bool Payments { get; set; }
    public string Channel { get; set; } = "";
    public int MinuteOfDay { get; set; }
    public int Version { get; set; } = 1;
    public DateOnly? LastDay { get; set; }
    public int LastCreated { get; set; }
    public int LastFallbacks { get; set; }
    public string? LastResult { get; set; }
}
