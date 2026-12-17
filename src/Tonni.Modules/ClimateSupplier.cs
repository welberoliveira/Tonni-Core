namespace Tonni.Modules;

public sealed class ClimateSupplier : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public string? TaxId { get; set; }
    public string Phone { get; set; } = "";
    public string PhoneDigits { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}
