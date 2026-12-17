namespace Tonni.Modules;

public sealed class ExtinguisherBookingAttempt : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset Created { get; set; }
    public string Outcome { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Note { get; set; } = "";
}
