namespace Tonni.Modules;

public sealed class ClimateWarranty : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid EventId { get; set; }
    public string Service { get; set; } = "";
    public string Conditions { get; set; } = "";
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public DateTimeOffset? Issued { get; set; }
    public string? Issuer { get; set; }
    public byte[]? Pdf { get; set; }
    public DateTimeOffset? Archived { get; set; }
    public string? ArchiveReason { get; set; }
    public ushort SequenceNumber { get; set; }
    public int Version { get; set; } = 1;
    public bool Automatic { get; set; }
}

public sealed class ClimateWarrantyPolicy : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Kind { get; set; } = "";
    public int Days { get; set; }
    public string Conditions { get; set; } = "";
    public bool Enabled { get; set; }
    public int Version { get; set; } = 1;
}
