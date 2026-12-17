namespace Tonni.Modules;

public sealed class SolarCompanyPurgeReceipt
{
    public Guid Id { get; set; }
    public DateTimeOffset Completed { get; set; }
}

public static class SolarCompanyRetention
{
    public const int Days = 30;
    public static TimeSpan Window => TimeSpan.FromDays(Days);
}
