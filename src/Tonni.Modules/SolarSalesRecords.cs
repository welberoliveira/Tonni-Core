namespace Tonni.Modules;

public sealed class SolarConsumer : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public string Site { get; set; } = "";
    public string City { get; set; } = "";
    public string State { get; set; } = "";
    public string ConsumerClass { get; set; } = "";
}

public sealed class SolarPremise : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid UnitId { get; set; }
    public ushort Number { get; set; }
    public string Name { get; set; } = "";
    public decimal MonthlyUsage { get; set; }
    public decimal Tariff { get; set; }
    public DateOnly ReferenceFrom { get; set; }
    public DateOnly ReferenceUntil { get; set; }
    public DateOnly TariffDay { get; set; }
    public decimal TargetPercent { get; set; }
    public bool Active { get; set; } = true;
    public DateTimeOffset? Confirmed { get; set; }
    public DateTimeOffset Updated { get; set; }
    public int Version { get; set; } = 1;
    [System.Text.Json.Serialization.JsonIgnore]
    public string CreateHash { get; set; } = "";
}

public sealed class SolarReferenceBill : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid UnitId { get; set; }
    public Guid? PremiseId { get; set; }
    public string Name { get; set; } = "";
    public string MediaType { get; set; } = "";
    public byte[] Content { get; set; } = [];
    public DateTimeOffset Uploaded { get; set; }
}

public sealed class SolarOpportunity : IBranchRecord
{
    public Guid? CampaignRevisionId { get; set; }
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid UnitId { get; set; }
    public ushort Number { get; set; }
    public Guid ResponsibleId { get; set; }
    public string Title { get; set; } = "";
    public string Origin { get; set; } = "";
    public string Contact { get; set; } = "";
    public string Need { get; set; } = "";
    public DateOnly? FollowUp { get; set; }
    public decimal? Estimate { get; set; }
    public string State { get; set; } = "";
    public string? BeforeLoss { get; set; }
    public DateTimeOffset Created { get; set; }
    public int Version { get; set; } = 1;
    public string CreateHash { get; set; } = "";
}

public sealed class SolarOpportunityEvent : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OpportunityId { get; set; }
    public Guid ActorId { get; set; }
    public string State { get; set; } = "";
    public string Note { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class SolarOrderIntake : IBranchRecord
{
    public Guid OrderId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OpportunityId { get; set; }
    public Guid UnitId { get; set; }
    public Guid? PremiseId { get; set; }
    public string Snapshot { get; set; } = "";
}
