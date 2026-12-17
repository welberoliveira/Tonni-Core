namespace Tonni.Modules;

public sealed class ReceivablePixSettings : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string KeyType { get; set; } = "";
    public string ProtectedKey { get; set; } = "";
    public string Receiver { get; set; } = "";
    public string City { get; set; } = "";
    public bool Enabled { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ReceivablePixCharge : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ReceivableId { get; set; }
    public int PartNumber { get; set; }
    public int ReceivableVersion { get; set; }
    public int SettingsVersion { get; set; }
    public decimal Amount { get; set; }
    public string Receiver { get; set; } = "";
    public string TransactionId { get; set; } = "";
    public string ProtectedPayload { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}
