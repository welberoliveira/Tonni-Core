namespace Tonni.Modules;

public sealed class SolarAcceptance : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ProposalRevisionId { get; set; }
    public ushort Number { get; set; }
    public string Responsible { get; set; } = "";
    public DateOnly Day { get; set; }
    public string Notes { get; set; } = "";
    public string? ProofName { get; set; }
    public string? ProofMedia { get; set; }
    public byte[]? ProofContent { get; set; }
    public Guid? EventId { get; set; }
    public string CreateHash { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class SolarProject : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid AcceptanceId { get; set; }
    public Guid ResponsibleId { get; set; }
    public ushort Number { get; set; }
    public string Title { get; set; } = "";
    public string Responsible { get; set; } = "";
    public DateOnly Start { get; set; }
    public DateOnly Due { get; set; }
    public string Tasks { get; set; } = "[]";
    public string Scope { get; set; } = "";
    public Guid? RegisteredEventId { get; set; }
    public string CreateHash { get; set; } = "";
    public int Version { get; set; } = 1;
}
