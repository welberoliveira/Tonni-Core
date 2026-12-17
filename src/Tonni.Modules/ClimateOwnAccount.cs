namespace Tonni.Modules;

public sealed class ClimateOwnAccount : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AuthorId { get; set; }
    public Guid TargetCompanyId { get; set; }
    public Guid TargetBranchId { get; set; }
    public Guid InvitationId { get; set; }
    public ushort Number { get; set; }
    public string Business { get; set; } = "";
    public string Provider { get; set; } = "";
    public int PlannedPoints { get; set; }
    public string? WhatsApp { get; set; }
    public bool WhatsAppConsent { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? AssistanceGrantedAt { get; set; }
    public int Version { get; set; } = 1;
}
