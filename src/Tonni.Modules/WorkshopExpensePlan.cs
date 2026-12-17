namespace Tonni.Modules;

public sealed class WorkshopExpensePlan : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public Guid SupplierId { get; set; }
    public string Description { get; set; } = "";
    public string Category { get; set; } = "";
    public string Reference { get; set; } = "";
    public decimal Amount { get; set; }
    public int IntervalMonths { get; set; } = 1;
    public DateOnly FirstDue { get; set; }
    public DateOnly? EndsOn { get; set; }
    public Guid? OwnerId { get; set; }
    public Guid? JobId { get; set; }
    public string Submission { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}
