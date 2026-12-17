namespace Tonni.Modules;

public sealed class PestCashPosition : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public DateOnly Day { get; set; }
    public decimal Amount { get; set; }
    public string Note { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}
