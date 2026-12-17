namespace Tonni.Modules;

public sealed class RentalDelivery : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid BookingId { get; set; }
    public Guid ResponsibleId { get; set; }
    public string Responsible { get; set; } = "";
    public string Address { get; set; } = "";
    public DateTimeOffset ScheduledAt { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? Cancelled { get; set; }
    public string CancellationReason { get; set; } = "";
    public Guid? CompletedEventId { get; set; }
    public int Version { get; set; } = 1;
    public string CreateHash { get; set; } = "";
}
