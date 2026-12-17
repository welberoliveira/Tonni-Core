namespace Tonni.Modules;

public sealed class ClimateFeedbackSettings : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public bool Enabled { get; set; }
    public bool WhatsApp { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ClimateFeedbackWindow : ICompanyRecord
{
    public Guid CompanyId { get; set; }
    public Guid ClientId { get; set; }
    public Guid? InvitationId { get; set; }
    public DateTimeOffset? LastSentAt { get; set; }
}

public sealed class ClimateFeedbackInvitation : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ClientId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid EmailJobId { get; set; }
    public Guid? WhatsAppJobId { get; set; }
    public string SecretHash { get; set; } = "";
    public DateTimeOffset DueAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public string EmailStatus { get; set; } = "pendente";
    public string? WhatsAppStatus { get; set; }
    public DateTimeOffset? EmailSentAt { get; set; }
    public DateTimeOffset? WhatsAppSentAt { get; set; }
    public DateTimeOffset? AnsweredAt { get; set; }
    public int? Rating { get; set; }
    public string? Comment { get; set; }
}
