namespace Tonni.Modules;

public sealed class SecurityService : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int Version { get; set; } = 1;
    public bool Active { get; set; } = true;

    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public string Code => RecordCode.Format(SequenceNumber, "SV");
}
