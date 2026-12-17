namespace Tonni.Modules;

public sealed class ExpansionRecord : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public string State { get; set; } = "";
    public string Data { get; set; } = "{}";
    public Guid AuthorId { get; set; }
    public DateTimeOffset Changed { get; set; }
    public int Version { get; set; } = 1;
    public bool Archived { get; set; }
}

public sealed class ExpansionEvent : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RecordId { get; set; }
    public Guid AuthorId { get; set; }
    public Guid OperationId { get; set; }
    public string Fingerprint { get; set; } = "";
    public string Action { get; set; } = "";
    public string State { get; set; } = "";
    public int RecordVersion { get; set; }
    public DateTimeOffset Created { get; set; }
}

public sealed class ExpansionFile : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RecordId { get; set; }
    public string Field { get; set; } = "";
    public string Name { get; set; } = "";
    public string ContentType { get; set; } = "";
    public byte[] Content { get; set; } = [];
}
