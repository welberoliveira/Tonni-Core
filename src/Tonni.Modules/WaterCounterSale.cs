namespace Tonni.Modules;

public sealed class WaterCounterSale : IWaterBrandDocument
{
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    [System.Text.Json.Serialization.JsonIgnore]
    public int? WaterBrandVersion { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort SequenceNumber { get; set; }
    public Guid ProductId { get; set; }
    public string ProductCode { get; set; } = "";
    public string ProductName { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Total { get; set; }
    public Guid? ClientUnitId { get; set; }
    public string ClientName { get; set; } = "";
    public string Method { get; set; } = "";
    public DateOnly Day { get; set; }
    public DateOnly? DueOn { get; set; }
    public Guid? ReceivableId { get; set; }
    public Guid StockMovementId { get; set; }
    public Guid? ReturnMovementId { get; set; }
    public Guid ActorId { get; set; }
    public string Actor { get; set; } = "";
    public Guid OperationId { get; set; }
    public string Submission { get; set; } = "";
    public string? ReceiptFooter { get; set; }
    public DateTimeOffset Posted { get; set; }
    public DateTimeOffset? Cancelled { get; set; }
    public DateOnly? CancelDay { get; set; }
    public string CancelActor { get; set; } = "";
    public string CancelReason { get; set; } = "";
    public int Version { get; set; } = 1;
}
