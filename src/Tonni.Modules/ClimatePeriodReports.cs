namespace Tonni.Modules;

public sealed class ClimatePeriodReport : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid AuthorId { get; set; }
    public ushort Number { get; set; }
    public string Title { get; set; } = "";
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public string Layout { get; set; } = "{}";
    public int Version { get; set; } = 1;
    public DateTimeOffset Changed { get; set; }
    public DateTimeOffset? Issued { get; set; }
    public string? IssueDigest { get; set; }
    public string? Submission { get; set; }
    public byte[]? Pdf { get; set; }
    public bool Archived { get; set; }
}

public sealed class ClimatePeriodReportOrder : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ReportId { get; set; }
    public Guid OrderId { get; set; }
}
