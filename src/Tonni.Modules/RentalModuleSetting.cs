namespace Tonni.Modules;

public sealed class RentalModuleSetting : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Key { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public int Version { get; set; } = 1;
}
