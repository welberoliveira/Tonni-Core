namespace Tonni.Modules;

public sealed class FiscalDraft : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort SequenceNumber { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? SaleId { get; set; }
    public Guid? ReceivableId { get; set; }
    public string Kind { get; set; } = "";
    public string Environment { get; set; } = "";
    public string SourceCode { get; set; } = "";
    public string Client { get; set; } = "";
    public decimal Total { get; set; }
    public string Snapshot { get; set; } = "";
    public Guid CreatedBy { get; set; }
    public DateTimeOffset Created { get; set; }
    public Guid Operation { get; set; }
    public string CreateFingerprint { get; set; } = "";
    public string Status { get; set; } = "Rascunho";
    public DateTimeOffset? ArchivedAt { get; set; }
    public string? ArchiveReason { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class FiscalAttempt : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid DraftId { get; set; }
    public int Number { get; set; }
    public Guid Operation { get; set; }
    public Guid ActorId { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public string Status { get; set; } = "";
    public string Message { get; set; } = "";
    public string Snapshot { get; set; } = "";
}
