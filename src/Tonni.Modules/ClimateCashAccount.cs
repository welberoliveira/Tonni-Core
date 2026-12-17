namespace Tonni.Modules;

public sealed class ClimateCashAccount : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public DateOnly? OpeningOn { get; set; }
    public decimal OpeningBalance { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}
