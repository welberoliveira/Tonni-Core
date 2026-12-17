namespace Tonni.Modules;

public sealed class SstAgendaActivity : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid? WorkerId { get; set; }
    public Guid? GroupId { get; set; }
    public Guid ResponsibleId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Kind { get; set; } = "";
    public string Title { get; set; } = "";
    public string Note { get; set; } = "";
    public string Responsible { get; set; } = "";
    public string Worker { get; set; } = "";
    public DateOnly Day { get; set; }
    public DateOnly? DueOn { get; set; }
    public string Status { get; set; } = "";
    public DateTimeOffset? ClosedAt { get; set; }
    public string ClosedBy { get; set; } = "";
    public string CloseNote { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class SstObligationDismissal : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Source { get; set; } = "";
    public Guid SourceId { get; set; }
    public DateOnly DueOn { get; set; }
    public bool Active { get; set; }
    public string Reason { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
    public int Version { get; set; } = 1;
}
