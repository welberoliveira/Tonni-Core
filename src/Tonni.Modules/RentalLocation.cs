namespace Tonni.Modules;

public sealed class RentalLocation : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public bool Pickup { get; set; }
    public bool Returns { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}
