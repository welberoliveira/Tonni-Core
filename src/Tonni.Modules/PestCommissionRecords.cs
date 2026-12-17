namespace Tonni.Modules;

public sealed class PestCommissionClosing : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ActorId { get; set; }
    public string Actor { get; set; } = "";
    public ushort Number { get; set; }
    public DateOnly Month { get; set; }
    public string PersonKey { get; set; } = "";
    public string Payee { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? Reopened { get; set; }
    public string? ReopenedBy { get; set; }
    public string? ReopenReason { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class PestCommissionClosingItem : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClosingId { get; set; }
    public Guid ExpenseId { get; set; }
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
}

public sealed class PestCommissionPayout : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClosingId { get; set; }
    public Guid ActorId { get; set; }
    public string Actor { get; set; } = "";
    public decimal Amount { get; set; }
    public DateOnly PaidOn { get; set; }
    public string Method { get; set; } = "";
    public string Reference { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}
