namespace Tonni.Modules;

public sealed class ClimateCatalogService : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public string Name { get; set; } = "";
    public string Unit { get; set; } = "";
    public decimal? DefaultPrice { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}
