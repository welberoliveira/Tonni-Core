namespace Tonni.Modules;

public sealed class WorkshopInboundInvoice : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort SequenceNumber { get; set; }
    public Guid ImportedBy { get; set; }
    public DateTimeOffset ImportedAt { get; set; }
    public string AccessKey { get; set; } = "";
    public string Protocol { get; set; } = "";
    public string Environment { get; set; } = "";
    public string SenderName { get; set; } = "";
    public string SenderCnpj { get; set; } = "";
    public string RecipientCnpj { get; set; } = "";
    public DateOnly IssuedOn { get; set; }
    public decimal Total { get; set; }
    public string ItemsJson { get; set; } = "[]";
    public string Fingerprint { get; set; } = "";
    public byte[] Xml { get; set; } = [];
    public Guid? PurchaseId { get; set; }
    public Guid? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? Note { get; set; }
    public bool Archived { get; set; }
    public int Version { get; set; } = 1;
}
