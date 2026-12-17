namespace Tonni.Modules;

public sealed class WaterSupplyContract : IWaterBrandDocument
{
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    [System.Text.Json.Serialization.JsonIgnore]
    public int? WaterBrandVersion { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort SequenceNumber { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid ProductId { get; set; }
    public Guid? LoanId { get; set; }
    public string ClientName { get; set; } = "";
    public string ProductName { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal PeriodAmount { get; set; }
    public string BillingPeriod { get; set; } = "";
    public DateOnly FirstBilling { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public string Terms { get; set; } = "";
    public DateTimeOffset? Published { get; set; }
    public DateTimeOffset? Closed { get; set; }
    public string CloseReason { get; set; } = "";
    public DateOnly? BillingFrom { get; set; }
    public Guid? BillingOwnerId { get; set; }
    public Guid? BillingJobId { get; set; }
    public Guid CreatedBy { get; set; }
    public Guid CreateOperation { get; set; }
    public string CreateStamp { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class WaterSupplyCharge : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ContractId { get; set; }
    public DateOnly Period { get; set; }
    public Guid ReceivableId { get; set; }
    public bool Automatic { get; set; }
}

public sealed class WaterSupplyQuote : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ContractId { get; set; }
    public Guid ActorId { get; set; }
    public int Number { get; set; }
    public int ContractVersion { get; set; }
    public int SettingsVersion { get; set; }
    public DateOnly ValidThrough { get; set; }
    public DateTimeOffset Issued { get; set; }
    public string? ReplyTo { get; set; }
    public byte[] Pdf { get; set; } = [];
}

public sealed class WaterSupplyOrder : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ContractId { get; set; }
    public int ContractVersion { get; set; }
    public DateOnly DeliveryDay { get; set; }
}
