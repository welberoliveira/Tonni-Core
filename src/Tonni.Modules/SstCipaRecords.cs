namespace Tonni.Modules;

public sealed class SstCipaCycle : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid OwnerId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Title { get; set; } = "";
    public string Status { get; set; } = "Rascunho";
    public string Commission { get; set; } = "";
    public string UnionNotice { get; set; } = "";
    public DateOnly NoticeDay { get; set; }
    public DateOnly? PreviousMandateEnd { get; set; }
    public DateOnly RegistrationStart { get; set; }
    public DateOnly RegistrationEnd { get; set; }
    public DateOnly ElectionDay { get; set; }
    public int OpenMinute { get; set; }
    public int CloseMinute { get; set; }
    public short Seats { get; set; }
    public short Alternates { get; set; }
    public byte Round { get; set; } = 1;
    public int Eligible { get; set; }
    public DateOnly? MandateStart { get; set; }
    public DateOnly? MandateEnd { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstCipaCandidate : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid CycleId { get; set; }
    public Guid WorkerId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Worker { get; set; } = "";
    public string Registration { get; set; } = "";
    public DateOnly RegisteredOn { get; set; }
    public DateOnly ServiceSince { get; set; }
    public bool Withdrawn { get; set; }
}

public sealed class SstCipaElector : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid CycleId { get; set; }
    public Guid WorkerId { get; set; }
    public string Worker { get; set; } = "";
    public string Registration { get; set; } = "";
    public string? TokenHash { get; set; }
    public bool Used { get; set; }
}

public sealed class SstCipaBallot : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid CycleId { get; set; }
    public string ProtectedChoice { get; set; } = "";
}

public sealed class SstCipaHistory : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid CycleId { get; set; }
    public Guid OperationId { get; set; }
    public string Action { get; set; } = "";
    public string Actor { get; set; } = "";
    public DateTimeOffset At { get; set; }
    public string Snapshot { get; set; } = "{}";
}

public sealed class SstCipaFile : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid CycleId { get; set; }
    public Guid OperationId { get; set; }
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public string Media { get; set; } = "";
    public string ObjectKey { get; set; } = "";
    public string Actor { get; set; } = "";
    public DateTimeOffset At { get; set; }
}
