namespace Tonni.Modules;

public sealed class SstWorkSchedule : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid WorkerId { get; set; }
    public Guid OperationId { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public byte Weekdays { get; set; }
    public string Exceptions { get; set; } = "{}";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}
