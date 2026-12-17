namespace Tonni.Modules;

public sealed class SstInssBenefit : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid WorkerId { get; set; }
    public Guid RecorderId { get; set; }
    public ushort Number { get; set; }
}

public sealed class SstInssBenefitRevision : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid BenefitId { get; set; }
    public Guid OperationId { get; set; }
    public Guid ActorId { get; set; }
    public int Version { get; set; }
    public string Kind { get; set; } = "";
    public DateOnly StartsOn { get; set; }
    public DateOnly? EndsOn { get; set; }
    public string? ProtectedNumber { get; set; }
    public bool Archived { get; set; }
    public string Change { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}
