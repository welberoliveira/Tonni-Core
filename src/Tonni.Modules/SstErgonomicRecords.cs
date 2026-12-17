namespace Tonni.Modules;

public sealed class SstErgonomicAssessment : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid GroupId { get; set; }
    public Guid ProfessionalId { get; set; }
    public Guid? PreliminaryId { get; set; }
    public Guid? TemplateRevisionId { get; set; }
    public Guid AuthorId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Title { get; set; } = "";
    public string Kind { get; set; } = "";
    public DateOnly Day { get; set; }
    public string Method { get; set; } = "";
    public string Participation { get; set; } = "";
    public string Conclusion { get; set; } = "";
    public string Findings { get; set; } = "[]";
    public string? EnvironmentColor { get; set; }
    public string? CoverName { get; set; }
    public byte[]? CoverJpeg { get; set; }
    public int? CoverWidth { get; set; }
    public int? CoverHeight { get; set; }
    public bool Active { get; set; } = true;
    public bool Draft { get; set; } = true;
    public int Published { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SstErgonomicRevision : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AssessmentId { get; set; }
    public Guid OperationId { get; set; }
    public int Number { get; set; }
    public string Snapshot { get; set; } = "";
    public string? Fingerprint { get; set; }
    public byte[]? PdfContent { get; set; }
    public byte[]? WordContent { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class SstErgonomicArchiveLink : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RevisionId { get; set; }
    public Guid ArchiveDocumentId { get; set; }
}

public sealed class SstErgonomicRiskLink : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid GroupId { get; set; }
    public Guid AssessmentId { get; set; }
    public Guid FindingId { get; set; }
    public Guid RiskId { get; set; }
    public int Revision { get; set; }
}
