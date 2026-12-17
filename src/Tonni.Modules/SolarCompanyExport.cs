namespace Tonni.Modules;

public sealed class SolarCompanyExport : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RequestedBy { get; set; }
    public ushort Number { get; set; }
    public string BranchScope { get; set; } = "";
    public DateTimeOffset Requested { get; set; }
    public DateTimeOffset? Generated { get; set; }
    public DateTimeOffset? Expires { get; set; }
    public int PartCount { get; set; }
    public string? Digest { get; set; }
}

public sealed class SolarCompanyExportPart : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ExportId { get; set; }
    public int Position { get; set; }
    public byte[] Content { get; set; } = [];
}
