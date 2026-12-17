namespace Tonni.Modules;

public sealed class SecurityContract : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid SiteId { get; set; }
    public Guid? QuoteId { get; set; }
    public string Client { get; set; } = "";
    public string Site { get; set; } = "";
    public string Address { get; set; } = "";
    public string Service { get; set; } = "";
    public string Coverage { get; set; } = "";
    public string CoveredSystems { get; set; } = "[]";
    public int Months { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly? EndsOn { get; set; }
    public string State { get; set; } = "";
    public Guid CreatedBy { get; set; }
    public Guid Operation { get; set; }
    public string CreateStamp { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class SecurityContractEvent : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ContractId { get; set; }
    public int Version { get; set; }
    public string State { get; set; } = "";
    public string Note { get; set; } = "";
    public Guid ActorId { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class SecurityContractPlan : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ContractId { get; set; }
    public Guid PlanId { get; set; }
    public Guid SiteId { get; set; }
}
