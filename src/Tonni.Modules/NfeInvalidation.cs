namespace Tonni.Modules;

public sealed class NfeInvalidation : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ActorId { get; set; }
    public Guid JobId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string Cnpj { get; set; } = "";
    public int Year { get; set; }
    public int Series { get; set; }
    public int FirstNumber { get; set; }
    public int LastNumber { get; set; }
    public string Reason { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public string Status { get; set; } = "";
    public string Message { get; set; } = "";
    public string? Protocol { get; set; }
    public byte[]? RequestXml { get; set; }
    public byte[]? ResponseXml { get; set; }
    public int Version { get; set; } = 1;
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset Updated { get; set; }
}
