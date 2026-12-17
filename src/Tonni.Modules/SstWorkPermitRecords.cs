namespace Tonni.Modules;

public sealed class SstCriticalActivity : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Title { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Controls { get; set; } = "";
    public string Procedure { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstWorkPermit : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OperationId { get; set; }
    public Guid ActivityId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid? GroupId { get; set; }
    public Guid? RiskId { get; set; }
    public int? RiskVersion { get; set; }
    public Guid OwnerId { get; set; }
    public Guid ResponsibleId { get; set; }
    public Guid ReviewerId { get; set; }
    public ushort Number { get; set; }
    public string Activity { get; set; } = "";
    public string ActivityKind { get; set; } = "";
    public string ReferenceProcedure { get; set; } = "";
    public string Location { get; set; } = "";
    public string Responsible { get; set; } = "";
    public string Reviewer { get; set; } = "";
    public string Team { get; set; } = "";
    public string Controls { get; set; } = "";
    public string Analysis { get; set; } = "";
    public string Risk { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTimeOffset Starts { get; set; }
    public DateTimeOffset Expires { get; set; }
    public DateTimeOffset ShiftEnds { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstWorkPermitEvent : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PermitId { get; set; }
    public Guid OperationId { get; set; }
    public Guid ActorId { get; set; }
    public string Actor { get; set; } = "";
    public string Action { get; set; } = "";
    public string Note { get; set; } = "";
    public int Version { get; set; }
    public DateTimeOffset At { get; set; }
    public byte[]? Document { get; set; }
}
