namespace Tonni.Modules;

public sealed class PestStockLot : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ProductId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Batch { get; set; } = "";
    public string Depot { get; set; } = "";
    public string Unit { get; set; } = "";
    public string Supplier { get; set; } = "";
    public DateOnly? ExpiresOn { get; set; }
    public decimal Balance { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class PestStockMovement : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid LotId { get; set; }
    public Guid OperationId { get; set; }
    public Guid ActorId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? EventId { get; set; }
    public Guid? ClientUnitId { get; set; }
    public Guid? PointId { get; set; }
    public string Kind { get; set; } = "";
    public string Product { get; set; } = "";
    public string Batch { get; set; } = "";
    public string Depot { get; set; } = "";
    public string Unit { get; set; } = "";
    public string Reason { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal Balance { get; set; }
    public DateTimeOffset Created { get; set; }
}

public sealed class PestProductPurchase : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid LotId { get; set; }
    public DateOnly Day { get; set; }
    public string Supplier { get; set; } = "";
    public string Reference { get; set; } = "";
    public decimal UnitCost { get; set; }
    public decimal Amount { get; set; }
    public Guid? ReversalId { get; set; }
}

public sealed class PestServiceCost : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public decimal Minimum { get; set; }
    public decimal PerArea { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class PestLotFile : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid LotId { get; set; }
    public Guid OperationId { get; set; }
    public string Name { get; set; } = "";
    public string MediaType { get; set; } = "";
    public string ObjectKey { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}
