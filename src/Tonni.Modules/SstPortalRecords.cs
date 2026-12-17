namespace Tonni.Modules;

public sealed class SstPortalCourse : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid CatalogId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Title { get; set; } = "";
    public string Instructor { get; set; } = "";
    public int PassScore { get; set; }
    public bool RequiresPractice { get; set; }
    public string Material { get; set; } = "";
    public bool Archived { get; set; }
    public int PublishedRevision { get; set; }
    public int? PublishedDraft { get; set; }
    public int Draft { get; set; } = 1;
    public int Version { get; set; } = 1;
}

public sealed class SstPortalRevision : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid CatalogId { get; set; }
    public Guid CourseId { get; set; }
    public Guid? RoleId { get; set; }
    public int Number { get; set; }
    public string Title { get; set; } = "";
    public string Instructor { get; set; } = "";
    public string Acronym { get; set; } = "";
    public string Curriculum { get; set; } = "";
    public decimal Hours { get; set; }
    public int? RenewalMonths { get; set; }
    public int PassScore { get; set; }
    public bool RequiresPractice { get; set; }
    public string Material { get; set; } = "";
    public Guid PublishedBy { get; set; }
    public DateTimeOffset PublishedAt { get; set; }
}

public sealed class SstPortalEnrollment : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid CourseId { get; set; }
    public Guid RevisionId { get; set; }
    public Guid WorkerId { get; set; }
    public Guid? TrainingId { get; set; }
    public Guid CreatedBy { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Worker { get; set; } = "";
    public string Registration { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public string? CodeHash { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? CanceledAt { get; set; }
    public int LessonsDone { get; set; }
    public int Attempts { get; set; }
    public int? LastScore { get; set; }
    public DateTimeOffset? TheoryAt { get; set; }
    public DateTimeOffset? PracticeAt { get; set; }
    public string? PracticeBy { get; set; }
    public string? PracticeNote { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public int Version { get; set; } = 1;
}
