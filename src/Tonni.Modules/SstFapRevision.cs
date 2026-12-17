namespace Tonni.Modules;

public sealed class SstFapRevision : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public int Year { get; set; }
    public int Version { get; set; }
    public Guid OperationId { get; set; }
    public decimal Factor { get; set; }
    public DateOnly ConsultedOn { get; set; }
    public string Reference { get; set; } = "";
    public bool Blocked { get; set; }
    public bool SuspendedEffect { get; set; }
    public bool Archived { get; set; }
    public string Change { get; set; } = "";
    public Guid ActorId { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}
