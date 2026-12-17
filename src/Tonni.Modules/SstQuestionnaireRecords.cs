namespace Tonni.Modules;

public sealed class SstQuestionnaire : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid GroupId { get; set; }
    public Guid AssessmentId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Title { get; set; } = "";
    public string Questions { get; set; } = "[]";
    public string Counts { get; set; } = "[]";
    public string? Weights { get; set; }
    public string? QuestionRules { get; set; }
    public DateOnly Deadline { get; set; }
    public DateTimeOffset? OpenedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public int Minimum { get; set; }
    public int Responses { get; set; }
    public int Issued { get; set; }
    public string Status { get; set; } = "";
    public bool InReport { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SstQuestionnairePass : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid QuestionnaireId { get; set; }
    public Guid Batch { get; set; }
    public string TokenHash { get; set; } = "";
    public string? ProtectedCode { get; set; }
    public bool Used { get; set; }
}

public sealed class SstQuestionnaireText : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid QuestionnaireId { get; set; }
    public int Position { get; set; }
    public string ProtectedText { get; set; } = "";
    public int? Weight { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public int Version { get; set; } = 1;
}
