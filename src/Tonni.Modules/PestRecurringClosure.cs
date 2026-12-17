namespace Tonni.Modules;

public sealed class PestRecurringClosure : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public DateOnly Through { get; set; }
    public DateTimeOffset Created { get; set; }
    public Guid ActorId { get; set; }
    public string Actor { get; set; } = "";
    public string Reason { get; set; } = "";
    public int CancelledVisits { get; set; }
}
