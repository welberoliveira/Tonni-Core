namespace Tonni.Modules;

public sealed class CompanyAppearance : ICompanyRecord
{
    public Guid CompanyId { get; set; }
    public string DisplayName { get; set; } = "";
    public string FieldName { get; set; } = "";
    public string Color { get; set; } = "";
    public string Description { get; set; } = "";
    public byte[]? Logo { get; set; }
    public int Version { get; set; } = 1;
}
