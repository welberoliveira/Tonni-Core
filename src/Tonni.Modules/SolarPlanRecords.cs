namespace Tonni.Modules;

public sealed class SolarPlanOffer
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Features { get; set; } = "[]";
    public string? Modules { get; set; }
    public decimal MonthlyPrice { get; set; }
    public bool Published { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SolarPlanInvoice : ICompanyRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public ushort Number { get; set; }
    public string OfferCode { get; set; } = "";
    public int OfferVersion { get; set; }
    public string PlanName { get; set; } = "";
    public string? Modules { get; set; }
    public decimal Amount { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public DateOnly DueOn { get; set; }
    public string? PixReceiver { get; set; }
    public string? PixCity { get; set; }
    public string? ProtectedPixKey { get; set; }
    public string? PixTransactionId { get; set; }
    public DateTimeOffset? PixCheckedAt { get; set; }
    public string? PixReview { get; set; }
    public DateTimeOffset? PixReceivedAt { get; set; }
    public string? PaymentReference { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    public DateOnly? PaidOn { get; set; }
    public string? ConfirmedBy { get; set; }
    public DateOnly? StartsOn { get; set; }
    public DateOnly? EndsBefore { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public DateTimeOffset? RenewalCancelledAt { get; set; }
    public DateTimeOffset? AccessEndedAt { get; set; }
    public DateTimeOffset? ReplacedAt { get; set; }
    public Guid? UpgradeFromId { get; set; }
    public string? UpgradeTerms { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SolarPlanCoupon
{
    public Guid Id { get; set; }
    public string CodeHash { get; set; } = "";
    public string Campaign { get; set; } = "";
    public string Modules { get; set; } = "[]";
    public DateOnly RedeemThrough { get; set; }
    public int Days { get; set; }
    public int MaxUses { get; set; }
    public int UsedCount { get; set; }
    public bool Active { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset? DisabledAt { get; set; }
    public string? DisabledBy { get; set; }
}

public sealed class SolarCouponRedemption : ICompanyRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid CouponId { get; set; }
    public string Campaign { get; set; } = "";
    public string Modules { get; set; } = "[]";
    public DateTimeOffset RedeemedAt { get; set; }
    public DateOnly EndsBefore { get; set; }
    public DateTimeOffset? AccessEndedAt { get; set; }
}
