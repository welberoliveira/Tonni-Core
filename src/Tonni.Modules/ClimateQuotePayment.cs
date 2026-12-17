namespace Tonni.Modules;

public sealed class ClimateQuotePaymentSettings : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid? PixRevision { get; set; }
    public string? KeyType { get; set; }
    public string? ProtectedKey { get; set; }
    public string? MaskedKey { get; set; }
    public string? Receiver { get; set; }
    public string? City { get; set; }
    public string CardRates { get; set; } = "[]";
    public int Version { get; set; } = 1;
}

public sealed class ClimateQuotePaymentAudit : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public DateTimeOffset Created { get; set; }
    public string Actor { get; set; } = "";
    public string Action { get; set; } = "";
    public string? PreviousKey { get; set; }
    public string? CurrentKey { get; set; }
}
