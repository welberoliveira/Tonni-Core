namespace Tonni.Modules;

public sealed class WorkshopCounterSale : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort SequenceNumber { get; set; }
    public Guid OperationId { get; set; }
    public string Submission { get; set; } = "";
    public Guid? ClientUnitId { get; set; }
    public string Client { get; set; } = "";
    public string Reference { get; set; } = "";
    public string Method { get; set; } = "";
    public decimal Subtotal { get; set; }
    public decimal Discount { get; set; }
    public decimal Total { get; set; }
    public DateTimeOffset Created { get; set; }
    public Guid? CashierId { get; set; }
    public string Cashier { get; set; } = "";
    public DateTimeOffset? Posted { get; set; }
    public DateOnly? SaleDay { get; set; }
    public string? ReceiptFooter { get; set; }
    public DateTimeOffset? Cancelled { get; set; }
    public DateOnly? RefundDay { get; set; }
    public string CancelActor { get; set; } = "";
    public string CancelReason { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class WorkshopCounterItem : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid SaleId { get; set; }
    public int Number { get; set; }
    public Guid? MaterialId { get; set; }
    public Guid? CatalogServiceId { get; set; }
    public string? CatalogName { get; set; }
    public string? CatalogTaxCode { get; set; }
    public decimal? CatalogIssRate { get; set; }
    public string MaterialCode { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Total { get; set; }
    public Guid? MovementId { get; set; }
    public Guid? ReturnMovementId { get; set; }
}
