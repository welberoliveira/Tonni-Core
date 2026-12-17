namespace Tonni.Modules;

public interface ICompanyRecord { Guid CompanyId { get; set; } }
public interface IBranchRecord : ICompanyRecord { Guid BranchId { get; set; } }

public static class Roles
{
    public const string Administrator = "Administrador";
    public const string Technician = "Técnico";
}
public static class Permission
{
    public const string Clients = "clientes";
    public const string Reports = "relatorios";
    public const string Operations = "operacao";
    public const string DispatchCheck = "conferencia-saida";
    public const string Support = "chamados";
    public const string Clinical = "clinico";
    public const string Finance = "financeiro";
    public static readonly string[] Grantable = [Clients, Reports, Operations, Support, Finance, Clinical];
    public static readonly string[] Standard = [Clients, Reports, Operations, Support, Finance];
}
public sealed class Account
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Issuer { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public bool Active { get; set; } = true;
}
public sealed class Company
{
    public int Version { get; set; } = 1;
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string? TaxId { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public DateTimeOffset? SolarClosedAt { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public DateTimeOffset? RentalClosedAt { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool SolarLegacyModules { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? SecurityCompanyProfileJson { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool SecurityFleetEnabled { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool SecurityPmocEnabled { get; set; }
}
public sealed class Branch : ICompanyRecord
{
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public string Name { get; set; } = "";
    public string City { get; set; } = "";
    public bool Headquarters { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? PestIssuerJson { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? SolarProposalDefaultsJson { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? SolarHandoverTermJson { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? SolarProposalTrackingJson { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public int? WorkshopQuoteValidityDays { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? WorkshopReceiptFooter { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? WorkshopBankDeposit { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? WorkshopNoticeWhatsApp { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? WorkshopQuoteEmail { get; set; }
}
public sealed class Membership : IBranchRecord
{
    public int Version { get; set; } = 1;
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AccountId { get; set; }
    public string Role { get; set; } = Roles.Technician;
    public string[] Permissions { get; set; } = [];
    public Guid? ThirdPartyId { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? SecurityTechnicianCpfProtected { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? SecurityTechnicianCpfEnding { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? SecurityTechnicianMobile { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public Guid? AppliedAccessModelId { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public Guid? AppliedAccessModelBranchId { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public int? AppliedAccessModelVersion { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? SolarTeamName { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public Guid? SolarTeamOrigin { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? SolarTeamProfile { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public byte[]? SolarTeamAvatar { get; set; }
    public bool Active { get; set; } = true;
}
public sealed class Invitation : IBranchRecord
{
    public DateTimeOffset? Revoked { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Email { get; set; } = "";
    public string? InvitedName { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool? SolarTeamStartsActive { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? SolarTeamProfile { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public byte[]? SolarTeamAvatar { get; set; }
    public string? Message { get; set; }
    public string TokenHash { get; set; } = "";
    public string Role { get; set; } = Roles.Technician;
    public string[] Permissions { get; set; } = [];
    public Guid? ThirdPartyId { get; set; }
    public DateTimeOffset Expires { get; set; }
    public DateTimeOffset? Accepted { get; set; }
}
public sealed class Client : ICompanyRecord
{
    public int Version { get; set; } = 1;
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public string Name { get; set; } = "";
    public string? TaxId { get; set; }
    public string? SecurityTradeName { get; set; }
    public string? SecurityPersonType { get; set; }
    public string? ClimatePersonType { get; set; }
}
public sealed class ClientUnit : IBranchRecord
{
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
    public DateTimeOffset? PestRegisteredAt { get; set; }
    public DateTimeOffset? RentalRegisteredAt { get; set; }
    public string? EmployerGroup { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientId { get; set; }
    public string Address { get; set; } = "";
    public string Contact { get; set; } = "";
    public string Email { get; set; } = "";
    public string? SecurityPhone { get; set; }
    public string? ClimatePhone { get; set; }
    public string? ClimateNotes { get; set; }
    public bool? ClimateAlarmAutomaticOrder { get; set; }
    public Guid? ClimateAlarmOrderAssigneeId { get; set; }
    public string? SecurityWhatsapp { get; set; }
    public string? SecurityNotes { get; set; }
}
public sealed class WorkOrder : IWaterBrandDocument
{
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    [System.Text.Json.Serialization.JsonIgnore]
    public int? WaterBrandVersion { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? WaterScheduledAt { get; set; }
    public bool RequiresWorkshopQuote { get; set; }
    public bool Archived { get; set; }
    public bool UsesPestStock { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public Guid? AssignedId { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? SecurityKind { get; set; }
    public DateTimeOffset? SecurityRequestedAt { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? SecurityExecutionStartedAt { get; set; }
    public int? SecurityEstimatedMinutes { get; set; }
    public string? SecurityInternalNotes { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? SecurityContent { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid? SecurityAssetId { get; set; }
    public string Title { get; set; } = "";
    public int Step { get; set; }
    public int Version { get; set; } = 1;
    public int WorkflowVersion { get; set; } = 1;
    [System.Text.Json.Serialization.JsonIgnore] public int? ClimateEvidenceVersion { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool ClimateRequireAttendancePhoto { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool ClimateRequireCustomerSignature { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? ClimateDeadlineRules { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? ClimateTimingPriority { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public DateTimeOffset? ClimateArrivalDue { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public DateTimeOffset? ClimateResolutionDue { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public DateTimeOffset? ClimateArrivedAt { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public DateTimeOffset? ClimateResolvedAt { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset Due { get; set; }
    public DateTimeOffset? Closed { get; set; }
    public decimal Amount { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public ushort SequenceNumber { get; set; }
    public string Number => RecordCode.Format(SequenceNumber, RecordCode.OrderPrefix);
}
public sealed class WorkEvent : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ActorId { get; set; }
    public Guid OperationId { get; set; }
    public int ResultVersion { get; set; }
    public int? ResultStep { get; set; }
    public bool Held { get; set; }
    public bool? ResultCompleted { get; set; }
    public string Stage { get; set; } = "";
    public bool Clinical { get; set; }
    public string Values { get; set; } = "{}";
    public string Evidence { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}
public sealed class WorkflowSettings : ICompanyRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public int Version { get; set; }
    public string Rules { get; set; } = "{}";
    public string DocumentTitle { get; set; } = "";
    public Guid? DocumentRevisionId { get; set; }
    public DateTimeOffset Created { get; set; }
}
public sealed class Reservation : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OrderId { get; set; }
    public string Asset { get; set; } = "";
    public DateOnly Starts { get; set; }
    public DateOnly Ends { get; set; }
    public bool Active { get; set; } = true;
    [System.Text.Json.Serialization.JsonIgnore]
    public decimal DamageFee { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public decimal CleaningFee { get; set; }
}
public sealed class StockItem : IBranchRecord
{
    public bool Active { get; set; } = true;
    public string Name { get; set; } = "";
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Code { get; set; } = "";
    public int Balance { get; set; }
    public int Version { get; set; }
    public decimal Price { get; set; }
}
public sealed class Ticket : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AuthorId { get; set; }
    public string Subject { get; set; } = "";
    public string Category { get; set; } = "";
    public string Priority { get; set; } = "";
    public string Status { get; set; } = TicketStates.Open;
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? OpeningOperationId { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? OpeningHash { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset Updated { get; set; }
    public int Version { get; set; } = 1;
    [System.Text.Json.Serialization.JsonIgnore]
    public ushort SequenceNumber { get; set; }
    public string Protocol => RecordCode.Format(SequenceNumber, RecordCode.TicketPrefix);
}
public static class TicketStates
{
    public const string Open = "Aberto";
    public const string Active = "Em atendimento";
    public const string Closed = "Resolvido";
    public const string Cancelled = "Cancelado";
    public static readonly string[] All = [Open, Active, Closed, Cancelled];
    public static readonly string[] Demo = [Open, Active, Closed];
}

public sealed class CatalogItem : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Detail { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}
public sealed class TicketMessage : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid TicketId { get; set; }
    public Guid AuthorId { get; set; }
    public string Author { get; set; } = "";
    public string Text { get; set; } = "";
    public bool Support { get; set; }
    public DateTimeOffset Created { get; set; }
    public int Sequence { get; set; }
}
public sealed class TicketFile : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid MessageId { get; set; }
    public string Name { get; set; } = "";
    public string MediaType { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore]
    public string ObjectKey { get; set; } = "";
    public int Length { get; set; }
}
public sealed class TicketHistory : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid TicketId { get; set; }
    public Guid ActorId { get; set; }
    public string Status { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}
public sealed class Audit : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ActorId { get; set; }
    public Guid EntityId { get; set; }
    public string Action { get; set; } = "";
    public string Result { get; set; } = "";
    public string? Detail { get; set; }
    public DateTimeOffset Created { get; set; }
}
public sealed class QueuedJob : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Kind { get; set; } = "";
    public string Payload { get; set; } = "{}";
    public int Attempts { get; set; }
    public DateTimeOffset Available { get; set; }
    public DateTimeOffset? Done { get; set; }
    public DateTimeOffset? Failed { get; set; }
    public string? LastError { get; set; }
}
