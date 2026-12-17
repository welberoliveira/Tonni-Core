namespace Tonni.Modules;

public sealed class PestExpense : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid CreateOperation { get; set; }
    public Guid CreatorId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? ReceivableId { get; set; }
    public Guid? SupplierId { get; set; }
    public Guid? CategoryId { get; set; }
    public string? CategoryName { get; set; }
    public Guid? CommissionPersonId { get; set; }
    public Guid? CommissionClosingId { get; set; }
    public DateOnly? CommissionMonth { get; set; }
    public string? CommissionCategory { get; set; }
    public ushort Number { get; set; }
    public string Kind { get; set; } = "";
    public string Payee { get; set; } = "";
    public string Description { get; set; } = "";
    public string Reference { get; set; } = "";
    public DateOnly IssuedOn { get; set; }
    public DateOnly DueOn { get; set; }
    public decimal Amount { get; set; }
    public decimal Paid { get; set; }
    public bool HasPayments { get; set; }
    public bool Cancelled { get; set; }
    public string CancelReason { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class PestExpensePart : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ExpenseId { get; set; }
    public int Number { get; set; }
    public DateOnly DueOn { get; set; }
    public decimal Amount { get; set; }
    public decimal Paid { get; set; }
}

public sealed class PestExpensePayment : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ExpenseId { get; set; }
    public int PartNumber { get; set; } = 1;
    public Guid OperationId { get; set; }
    public Guid ActorId { get; set; }
    public Guid? ReversesId { get; set; }
    public Guid? CommissionPayoutId { get; set; }
    public string Actor { get; set; } = "";
    public string Method { get; set; } = "";
    public string Reference { get; set; } = "";
    public DateOnly PaidOn { get; set; }
    public DateTimeOffset Created { get; set; }
    public decimal Amount { get; set; }
}

public sealed class PestExpenseFile : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ExpenseId { get; set; }
    public Guid ActorId { get; set; }
    public string Actor { get; set; } = "";
    public string Name { get; set; } = "";
    public string Media { get; set; } = "";
    public string ObjectKey { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}
