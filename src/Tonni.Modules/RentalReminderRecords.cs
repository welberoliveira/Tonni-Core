namespace Tonni.Modules;

public sealed class RentalClientDocument : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid AuthorId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string Title { get; set; } = "";
    public string Kind { get; set; } = "";
    public bool Financial { get; set; }
    public string Name { get; set; } = "";
    public string Media { get; set; } = "";
    public byte[] Content { get; set; } = [];
    public string Submission { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public bool Archived { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class RentalReminder : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? ReceivableId { get; set; }
    public Guid? AttachmentId { get; set; }
    public Guid? IssuedId { get; set; }
    public Guid? ContactId { get; set; }
    public Guid AuthorId { get; set; }
    public Guid? JobId { get; set; }
    public ushort SequenceNumber { get; set; }
    public string Subject { get; set; } = "";
    public string Note { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Recipient { get; set; } = "";
    public string Submission { get; set; } = "";
    public DateTimeOffset Due { get; set; }
    public DateTimeOffset? Delivered { get; set; }
    public DateTimeOffset? Completed { get; set; }
    public DateTimeOffset? Cancelled { get; set; }
    public bool Financial { get; set; }
    public DateOnly? AutomaticOn { get; set; }
    public int? AutomaticPart { get; set; }
    public int Version { get; set; } = 1;
}
