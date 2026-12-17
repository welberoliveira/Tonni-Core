namespace Tonni.Modules;

public sealed class RentalAssetProfile : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Category { get; set; } = "";
    public Guid? AssetCategoryId { get; set; }
    public RentalAssetCategory? ManagedCategory { get; set; }
    public decimal DamageFee { get; set; }
    public decimal CleaningFee { get; set; }
    public string PhotoMedia { get; set; } = "";
    public string PhotoHash { get; set; } = "";
    public byte[]? Photo { get; set; }
}

public sealed class RentalAssetCategory : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}
