namespace Tonni.Modules;

public sealed class SstProfessional : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid? ClientUnitId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string Credential { get; set; } = "";
    public string Scope { get; set; } = "";
    public DateOnly? ExpiresOn { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstInstructorState : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ProfessionalId { get; set; }
    public string StateCode { get; set; } = "";
}

public sealed class SstInstructorCourse : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ProfessionalId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid CourseId { get; set; }
}

public sealed class SstProject : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid? EstablishmentId { get; set; }
    public Guid? ProfessionalId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Name { get; set; } = "";
    public string Services { get; set; } = "";
    public string Responsible { get; set; } = "";
    public DateOnly? StartsOn { get; set; }
    public DateOnly? EndsOn { get; set; }
    public decimal? MonthlyFee { get; set; }
    public string Status { get; set; } = "";
    public string? NegotiationStage { get; set; }
    public DateOnly? FollowUpOn { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SstProjectFile : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid OperationId { get; set; }
    public string Name { get; set; } = "";
    public string MediaType { get; set; } = "application/pdf";
    public bool Photo { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string ObjectKey { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class SstProjectNegotiation : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid OperationId { get; set; }
    public int ProposalVersion { get; set; }
    public string Stage { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Notes { get; set; } = "";
    public DateOnly? FollowUpOn { get; set; }
    public string? AcceptedTerms { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class SstTrainingInstructor : IBranchRecord
{
    public Guid TrainingId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid? ProfessionalId { get; set; }
}
