namespace Tonni.Modules;

public sealed class WorkshopCarrier : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public string Name { get; set; } = "";
    public string City { get; set; } = "";
    public string Address { get; set; } = "";
    public string Phone { get; set; } = "";
    public string AlternatePhone { get; set; } = "";
    public string Submission { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}
