namespace Tonni.Modules;

public interface IWaterBrandDocument : IBranchRecord
{
    int? WaterBrandVersion { get; set; }
}

public sealed class WaterDocumentBrandRevision : ICompanyRecord
{
    public Guid CompanyId { get; set; }
    public int Version { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset Created { get; set; }
    public byte[]? Logo { get; set; }
}
