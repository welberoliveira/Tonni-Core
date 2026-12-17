namespace Tonni.Modules;

public sealed class WaterProductProfile : IBranchRecord
{
    public static IReadOnlyList<string> Categories { get; } = ["Água", "GLP", "Acessório"];

    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Category { get; set; } = "";
    public string Packaging { get; set; } = "";
    public string? Capacity { get; set; }
    public int MinimumStock { get; set; }
}
