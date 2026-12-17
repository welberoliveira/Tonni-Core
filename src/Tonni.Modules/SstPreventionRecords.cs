namespace Tonni.Modules;

public sealed class SstRisk : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid GroupId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Hazard { get; set; } = "";
    public string Category { get; set; } = "";
    public string Exposure { get; set; } = "";
    public byte? Probability { get; set; }
    public byte? Severity { get; set; }
    public string Control { get; set; } = "";
    public string? Monitoring { get; set; }
    public byte? RiskPriority { get; set; }
    public Guid? MatrixRevisionId { get; set; }
    public byte? MatrixBand { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstRiskMatrix : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public string Name { get; set; } = "";
    public int CurrentRevision { get; set; } = 1;
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstRiskMatrixRevision : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid MatrixId { get; set; }
    public ushort MatrixNumber { get; set; }
    public int Revision { get; set; }
    public string Name { get; set; } = "";
    public string Cells { get; set; } = "";
}

public sealed class SstPreventionAction : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid? GroupId { get; set; }
    public Guid? RiskId { get; set; }
    public Guid? InspectionId { get; set; }
    public Guid? AccidentId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Title { get; set; } = "";
    public Guid ResponsibleId { get; set; }
    public string ResponsibleName { get; set; } = "";
    public DateOnly DueOn { get; set; }
    public string Priority { get; set; } = "Normal";
    public string Measure { get; set; } = "";
    public string Status { get; set; } = "Aberto";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstActionEvidence : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ActionId { get; set; }
    public Guid OperationId { get; set; }
    public string Name { get; set; } = "";
    public string MediaType { get; set; } = "";
    public string ObjectKey { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class SstRiskProgram : ISstActiveRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid? GroupId { get; set; }
    public Guid? ExternalEnvironmentId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Responsible { get; set; } = "";
    public string RevisionNote { get; set; } = "";
    public DateOnly? ValidUntil { get; set; }
    public bool IncludeActions { get; set; }
    public Guid? TemplateRevisionId { get; set; }
    public Guid? ProfessionalId { get; set; }
    public string? LegalRepresentative { get; set; }
    public DateOnly? ReferenceDay { get; set; }
    public DateOnly? RiskAssessmentOn { get; set; }
    public DateOnly? ManagementCertificateUntil { get; set; }
    public bool IncludeWorkerCount { get; set; }
    public bool PsychosocialExternal { get; set; }
    public bool WarnUncoveredRisks { get; set; }
    public string? EnvironmentColor { get; set; }
    public string? ActionColor { get; set; }
    public bool IncludeCompanyLogo { get; set; }
    public string? CoverName { get; set; }
    public byte[]? CoverJpeg { get; set; }
    public int? CoverWidth { get; set; }
    public int? CoverHeight { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class SstPgrReviewOccurrence : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ProgramId { get; set; }
    public Guid EventId { get; set; }
    public Guid? GroupId { get; set; }
    public string Source { get; set; } = "";
    public Guid? SourceId { get; set; }
    public DateOnly Day { get; set; }
    public string Reason { get; set; } = "";
    public string? Note { get; set; }
    public Guid? RevisionId { get; set; }
    public string? CancellationReason { get; set; }
}

public sealed class SstProgramRevision : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ProgramId { get; set; }
    public Guid OperationId { get; set; }
    public int Number { get; set; }
    public int SourceVersion { get; set; }
    public string SourceHash { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public DateOnly? RiskAssessmentOn { get; set; }
    public DateOnly? RiskReviewDueOn { get; set; }
    public byte[] Content { get; set; } = [];
    public byte[]? WordContent { get; set; }
}
