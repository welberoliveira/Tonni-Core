namespace Tonni.Modules;

public interface IPestServicePlaceRecord : IBranchRecord
{
    Guid ClientUnitId { get; }
    Guid? PlaceId { get; set; }
}

public sealed class PestServicePlace : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid AddressId { get; set; }
    public int AddressVersion { get; set; }
    public string Name { get; set; } = "";
    public string City { get; set; } = "";
    public string State { get; set; } = "";
    public string? Type { get; set; }
}
