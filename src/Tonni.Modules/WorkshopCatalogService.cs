namespace Tonni.Modules;

public sealed class WorkshopCatalogService : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public string? TaxCode { get; set; }
    public decimal? IssRate { get; set; }
    public decimal? DefaultPrice { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
    public string Submission { get; set; } = "";
}
