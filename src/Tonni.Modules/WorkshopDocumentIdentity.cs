namespace Tonni.Modules;

public sealed class WorkshopDocumentIdentity : ICompanyRecord
{
    public Guid CompanyId { get; set; }
    public byte[]? Logo { get; set; }
    public int Version { get; set; } = 1;
}
