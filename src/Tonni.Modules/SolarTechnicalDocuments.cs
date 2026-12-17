namespace Tonni.Modules;

public sealed class SolarTechnicalDocument : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ProjectId { get; set; }
    public ushort Number { get; set; }
}

public sealed class SolarTechnicalRevision : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid DocumentId { get; set; }
    public Guid? BasedOnId { get; set; }
    public int Number { get; set; }
    public int Version { get; set; } = 1;
    public string Title { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Responsible { get; set; } = "";
    public string ExternalRevision { get; set; } = "";
    public string Notes { get; set; } = "";
    public string? FileName { get; set; }
    public string? FileMedia { get; set; }
    public byte[]? FileContent { get; set; }
    public Guid? MandateSignerId { get; set; }
    public string? MandateSignature { get; set; }
    public string CreateHash { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset? Published { get; set; }
    public string? Publisher { get; set; }
    public bool Archived { get; set; }
}
