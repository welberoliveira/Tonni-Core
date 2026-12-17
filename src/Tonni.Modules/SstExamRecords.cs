namespace Tonni.Modules;

public sealed class SstExam : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid WorkerId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid ProfessionalId { get; set; }
    public Guid RecorderId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Worker { get; set; } = "";
    public string Registration { get; set; } = "";
    public string Role { get; set; } = "";
    public string Employer { get; set; } = "";
    public string Establishment { get; set; } = "";
    public string Professional { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Origin { get; set; } = "";
    public string Procedure { get; set; } = "";
    public string Status { get; set; } = "";
    public DateOnly Day { get; set; }
    public DateOnly? PerformedOn { get; set; }
    public DateTimeOffset? ConvokedAt { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SstExamValueRevision : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ExamId { get; set; }
    public Guid AuthorId { get; set; }
    public Guid OperationId { get; set; }
    public int Number { get; set; }
    public decimal? Amount { get; set; }
    public string Reason { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class SstAudiometry : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ExamId { get; set; }
    public Guid AuthorId { get; set; }
    public string Readings { get; set; } = "[]";
    public string Note { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class SstExamClassification : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ExamId { get; set; }
    public Guid AuthorId { get; set; }
    public int ExamVersion { get; set; }
    public string Nature { get; set; } = "";
    public string Procedure { get; set; } = "";
    public string? Outcome { get; set; }
    public DateTimeOffset Created { get; set; }
}

public sealed class SstExamContact : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid WorkerId { get; set; }
    public string ProtectedEmail { get; set; } = "";
    public bool Enabled { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SstExamNotice : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ExamId { get; set; }
    public Guid ActorId { get; set; }
    public Guid OperationId { get; set; }
    public Guid JobId { get; set; }
    public int ExamVersion { get; set; }
    public int ContactVersion { get; set; }
    public DateOnly Day { get; set; }
    public TimeOnly Time { get; set; }
    public string Place { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? Sent { get; set; }
}
