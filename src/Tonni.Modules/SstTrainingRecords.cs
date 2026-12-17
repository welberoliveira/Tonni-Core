namespace Tonni.Modules;

public sealed class SstTrainingGroup : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid? RoleId { get; set; }
    public string Name { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstTrainingCourse : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid GroupId { get; set; }
    public string Acronym { get; set; } = "";
    public string Title { get; set; } = "";
    public string Curriculum { get; set; } = "";
    public decimal Hours { get; set; }
    public int? RenewalMonths { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstTraining : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid? CourseId { get; set; }
    public ushort Number { get; set; }
    public Guid OperationId { get; set; }
    public Guid ResponsibleId { get; set; }
    public string Responsible { get; set; } = "";
    public string Establishment { get; set; } = "";
    public string Title { get; set; } = "";
    public string Acronym { get; set; } = "";
    public string Instructor { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string Curriculum { get; set; } = "";
    public decimal Hours { get; set; }
    public DateOnly Day { get; set; }
    public DateOnly? ExpiresOn { get; set; }
    public string Status { get; set; } = "";
    public string RequestTitle { get; set; } = "";
    public string RequestNote { get; set; } = "";
    public string RequestedBy { get; set; } = "";
    public DateOnly? RequestedFor { get; set; }
    public DateTimeOffset? RequestedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public string ClosedBy { get; set; } = "";
    public string CloseNote { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class SstTrainingParticipant : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid TrainingId { get; set; }
    public Guid WorkerId { get; set; }
    public string Worker { get; set; } = "";
    public string Registration { get; set; } = "";
    public bool Active { get; set; } = true;
    public bool? Present { get; set; }
}

public sealed class SstTrainingFile : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid TrainingId { get; set; }
    public Guid OperationId { get; set; }
    public string Name { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore] public string ObjectKey { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class SstTrainingRequestPass : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid IssuerId { get; set; }
    public string CodeHash { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset Expires { get; set; }
    public DateTimeOffset? Revoked { get; set; }
    public Guid? TrainingId { get; set; }
    public int Version { get; set; } = 1;
}
