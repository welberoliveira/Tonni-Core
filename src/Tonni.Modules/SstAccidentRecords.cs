namespace Tonni.Modules;

public sealed class SstAccident : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid WorkerId { get; set; }
    public Guid? GroupId { get; set; }
    public Guid InvestigatorId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Worker { get; set; } = "";
    public string Registration { get; set; } = "";
    public string Employer { get; set; } = "";
    public string Establishment { get; set; } = "";
    public string Investigator { get; set; } = "";
    public DateTimeOffset Occurred { get; set; }
    public string? AccidentType { get; set; }
    public DateTimeOffset? LastChangedAt { get; set; }
    public string Description { get; set; } = "";
    public string Findings { get; set; } = "";
    public string Status { get; set; } = "Aberto";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstAccidentEvidence : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AccidentId { get; set; }
    public Guid OperationId { get; set; }
    public string Name { get; set; } = "";
    public string MediaType { get; set; } = "";
    public string ObjectKey { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class SstAccidentDraft : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AccidentId { get; set; }
    public Guid ReviewerId { get; set; }
    public string Reviewer { get; set; } = "";
    public string Snapshot { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}
