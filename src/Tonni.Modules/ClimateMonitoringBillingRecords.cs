namespace Tonni.Modules;

public sealed class ClimateMonitoringSubscription : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid PayerAccessId { get; set; }
    public Guid AuthorId { get; set; }
    public ushort Number { get; set; }
    public int PointCount { get; set; }
    public decimal PointPrice { get; set; }
    public string? PlanCode { get; set; }
    public string? PlanName { get; set; }
    public int? PlanPointLimit { get; set; }
    public Guid? OfferEmailJobId { get; set; }
    public Guid? OfferWhatsAppJobId { get; set; }
    public decimal MonthlyAmount { get; set; }
    public DateTimeOffset OfferedAt { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
    public DateOnly? FirstPeriod { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public string? EndReason { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ClimateMonitoringSubscriptionPoint : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid SubscriptionId { get; set; }
    public Guid SensorId { get; set; }
    public string Name { get; set; } = "";
    public string Place { get; set; } = "";
}

public sealed class ClimateMonitoringInvoice : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid SubscriptionId { get; set; }
    public DateOnly Period { get; set; }
    public DateOnly DueOn { get; set; }
    public DateTimeOffset IssuedAt { get; set; }
    public decimal Amount { get; set; }
    public string Receiver { get; set; } = "";
    public string City { get; set; } = "";
    public string ProtectedKey { get; set; } = "";
    public string TransactionId { get; set; } = "";
    public string? BankReceipt { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public DateTimeOffset? CheckedAt { get; set; }
    public string? Review { get; set; }
}
