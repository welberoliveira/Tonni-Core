namespace Tonni.Modules;

public sealed class SecurityReceivableOrigin : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ReceivableId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid SiteId { get; set; }
    public string Site { get; set; } = "";
    public Guid? ContractId { get; set; }
    public DateOnly? Period { get; set; }
    public string Code { get; set; } = "";
    public Guid CreatedBy { get; set; }
    public string CreateStamp { get; set; } = "";
}
