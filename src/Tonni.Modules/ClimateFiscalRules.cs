namespace Tonni.Modules;

public sealed class ClimateFiscalRules : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Cnpj { get; set; } = "";
    public string Municipality { get; set; } = "";
    public string? ServiceCode { get; set; }
    public string? Nbs { get; set; }
    public int? SimpleOption { get; set; }
    public int? SimpleAssessment { get; set; }
    public int? SpecialRegime { get; set; }
    public int? TestingSeries { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ClimateDpsSeries : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Cnpj { get; set; } = "";
    public string Municipality { get; set; } = "";
    public int Series { get; set; }
    public long ExternalLast { get; set; }
}
