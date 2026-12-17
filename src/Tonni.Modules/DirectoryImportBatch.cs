namespace Tonni.Modules;

public sealed class DirectoryImportBatch : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AuthorId { get; set; }
    public ushort Number { get; set; }
    public string Kind { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public int CreatedCount { get; set; }
    public int LinkedCount { get; set; }
    public int KeptCount { get; set; }
    public string Results { get; set; } = "[]";
}
