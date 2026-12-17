namespace Tonni.Modules;

public interface IPestExpenseReference : IBranchRecord
{
    Guid Id { get; }
    string Name { get; set; }
    bool Active { get; set; }
    int Version { get; set; }
}

public sealed class PestExpenseSupplier : IPestExpenseReference
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public string? TaxId { get; set; }
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class PestExpenseCategory : IPestExpenseReference
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}
