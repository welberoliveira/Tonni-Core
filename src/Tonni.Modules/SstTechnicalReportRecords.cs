using System.Text.Json.Serialization;

namespace Tonni.Modules;

public sealed class SstTechnicalReport : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid? GroupId { get; set; }
    public Guid? WorkerId { get; set; }
    public Guid ProfessionalId { get; set; }
    public Guid? TemplateRevisionId { get; set; }
    public Guid CreatorId { get; set; }
    public Guid OperationId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string Kind { get; set; } = "";
    public string Title { get; set; } = "";
    public DateOnly ReferenceDay { get; set; }
    public DateOnly? ExposureFrom { get; set; }
    public DateOnly? ExposureTo { get; set; }
    public string? PppClassification { get; set; }
    public string? PppShiftRotation { get; set; }
    public string Representative { get; set; } = "";
    public string Method { get; set; } = "";
    public string Conclusion { get; set; } = "";
    public string? GroupColor { get; set; }
    public string RevisionNote { get; set; } = "";
    public bool IncludeWorkerCount { get; set; }
    public bool IncludeCompanyLogo { get; set; }
    public string? CoverName { get; set; }
    [JsonIgnore] public byte[]? CoverJpeg { get; set; }
    [JsonIgnore] public int? CoverWidth { get; set; }
    [JsonIgnore] public int? CoverHeight { get; set; }
    public bool Active { get; set; } = true;
    public bool Draft { get; set; } = true;
    public int Published { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SstTechnicalRevision : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ReportId { get; set; }
    public Guid ArchiveDocumentId { get; set; }
    public Guid OperationId { get; set; }
    public int Number { get; set; }
    public string Fingerprint { get; set; } = "";
    public string Snapshot { get; set; } = "";
    [JsonIgnore] public byte[]? PublishedWord { get; set; }
    public string PublishedBy { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}
