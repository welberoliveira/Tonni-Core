namespace Tonni.Modules;

public sealed class ClimateAssetImport : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ActorId { get; set; }
    public ushort Number { get; set; }
    public string Kind { get; set; } = "";
    public string Origin { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset Created { get; set; }
    public int Lines { get; set; }
    public int CreatedRecords { get; set; }
    public int LinkedRecords { get; set; }
    public string Result { get; set; } = "[]";
}
