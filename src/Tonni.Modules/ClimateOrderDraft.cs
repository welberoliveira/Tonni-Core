namespace Tonni.Modules;

public sealed class ClimateOrderDraft : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AuthorId { get; set; }
    public string Title { get; set; } = "";
    public string FormData { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
    public int Version { get; set; } = 1;
}
