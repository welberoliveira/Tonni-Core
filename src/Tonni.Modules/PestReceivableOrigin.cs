namespace Tonni.Modules;

public sealed class PestReceivableOrigin : IBranchRecord
{
    public Guid ReceivableId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid? CertificateEventId { get; set; }
    public Guid? VisitId { get; set; }
    public Guid? OperationId { get; set; }
    public string Contract { get; set; } = "";
    public DateOnly ServedOn { get; set; }
    public DateOnly? Period { get; set; }
}
