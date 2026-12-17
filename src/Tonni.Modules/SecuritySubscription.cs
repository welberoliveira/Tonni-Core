namespace Tonni.Modules;

public sealed class SecuritySubscriptionTerms : ICompanyRecord
{
    public Guid CompanyId { get; set; }
    public DateOnly? TrialStartsOn { get; set; }
    public DateOnly? TrialEndsOn { get; set; }
    public string Name { get; set; } = "";
    public int IncludedTechnicians { get; set; }
    public int MaximumExtraTechnicians { get; set; }
    public decimal MonthlyPrice { get; set; }
    public decimal MonthlyExtraPrice { get; set; }
    public decimal AnnualPrice { get; set; }
    public decimal AnnualExtraPrice { get; set; }
    public string UpdatedBy { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SecuritySubscriptionRequest : ICompanyRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public ushort Number { get; set; }
    public Guid OperationId { get; set; }
    public string Name { get; set; } = "";
    public string Period { get; set; } = "";
    public int IncludedTechnicians { get; set; }
    public int ExtraTechnicians { get; set; }
    public decimal Amount { get; set; }
    public int TermsVersion { get; set; }
    public string Status { get; set; } = "";
    public DateTimeOffset RequestedAt { get; set; }
    public string ReviewedBy { get; set; } = "";
    public DateTimeOffset? ReviewedAt { get; set; }
    public string ReviewReason { get; set; } = "";
    public DateTimeOffset? CancelledAt { get; set; }
    public DateOnly? StartsOn { get; set; }
    public DateOnly? EndsOn { get; set; }
    public int Version { get; set; } = 1;
}
