namespace Tonni.Modules;

public sealed class SstClinicalGrant : IBranchRecord
{
    public const string ClinicalCategory = "Medicina";
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AccountId { get; set; }
    public Guid ProfessionalId { get; set; }
    public Guid OperationId { get; set; }
    public ushort Number { get; set; }
    public string Professional { get; set; } = "";
    public string Credential { get; set; } = "";
    public string Scope { get; set; } = "";
    public string Validator { get; set; } = "";
    public DateOnly ExpiresOn { get; set; }
    public DateTimeOffset ValidatedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public int Version { get; set; } = 1;
}
