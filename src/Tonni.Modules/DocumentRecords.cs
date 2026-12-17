namespace Tonni.Modules;

public sealed class DocumentTemplate : ICompanyRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Heading { get; set; } = "";
    public string Body { get; set; } = "";
    public string Note { get; set; } = "";
    public bool Active { get; set; } = true;
    public bool HasDraft { get; set; } = true;
    public int Published { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class DocumentRevision : ICompanyRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid TemplateId { get; set; }
    public int Number { get; set; }
    public string Name { get; set; } = "";
    public string Heading { get; set; } = "";
    public string Body { get; set; } = "";
    public string Note { get; set; } = "";
    public DateTimeOffset Published { get; set; }
    public Guid AuthorId { get; set; }
    public string Author { get; set; } = "";
}

public sealed class IssuedStageDocument : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid EventId { get; set; }
    public Guid? RevisionId { get; set; }
    public Guid AuthorId { get; set; }
    public string Author { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTimeOffset Issued { get; set; }
    public string? ClimateReportLayout { get; set; }
    public byte[] Content { get; set; } = [];
}
