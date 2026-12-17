namespace Tonni.Modules;

public sealed class ClimateCostEntry : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid AuthorId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string Submission { get; set; } = "";
    public DateOnly OccurredOn { get; set; }
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public string Center { get; set; } = "";
    public Guid? CostCenterId { get; set; }
    public string Beneficiary { get; set; } = "";
    public decimal? Hours { get; set; }
    public decimal? Distance { get; set; }
    public decimal? UnitRate { get; set; }
    public decimal Amount { get; set; }
    public Guid? CommissionRuleId { get; set; }
    public string? CommissionMode { get; set; }
    public decimal? CommissionRate { get; set; }
    public decimal? CommissionBasis { get; set; }
    public int? CommissionRuleVersion { get; set; }
    public Guid? CommissionSourceBillId { get; set; }
    public DateTimeOffset? Archived { get; set; }
    public string? ArchiveReason { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ClimateCommissionRule : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid TechnicianId { get; set; }
    public string Mode { get; set; } = "";
    public decimal Rate { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class ClimateCostRates : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public decimal? Hourly { get; set; }
    public decimal? Kilometer { get; set; }
    public int Version { get; set; } = 1;
}
