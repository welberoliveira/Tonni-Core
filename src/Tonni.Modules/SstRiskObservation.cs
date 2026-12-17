namespace Tonni.Modules;

public sealed class SstRiskObservation : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid? WorkerId { get; set; }
    public Guid? RiskId { get; set; }
    public Guid AuthorId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Type { get; set; } = "";
    public DateOnly Day { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Measure { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}
