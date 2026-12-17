using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tonni.Modules;

public sealed record SecuritySiteAddress(string? PostalCode = null, string? Street = null, string? Number = null,
    string? Complement = null, string? District = null, string? City = null, string? State = null);

public sealed class SecuritySite : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    [JsonIgnore] public string? AddressDetailsJson { get; set; }
    [NotMapped] public SecuritySiteAddress? AddressDetails => AddressDetailsJson is { } json ? JsonSerializer.Deserialize<SecuritySiteAddress>(json) : null;
    public string Reference { get; set; } = "";
    public string Contact { get; set; } = "";
    public string BusinessHours { get; set; } = "";
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class InstalledSecuritySystem : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid SiteId { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public int? Points { get; set; }
    public string Technology { get; set; } = "";
    public string Connection { get; set; } = "";
    public DateOnly? WarrantyUntil { get; set; }
    public string? MonitoringReference { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class InstalledSecurityAsset : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid SiteId { get; set; }
    public Guid SystemId { get; set; }
    public string Name { get; set; } = "";
    public string? Serial { get; set; }
    public string? Manufacturer { get; set; }
    public string? Brand { get; set; }
    public string? Model { get; set; }
    public int? ConnectedPoints { get; set; }
    public string? CctvTechnology { get; set; }
    public string? Battery { get; set; }
    public DateOnly? InstalledOn { get; set; }
    public string? Ownership { get; set; }
    public string? InstallationSpot { get; set; }
    public string? Description { get; set; }
    public int? FieldConfigurationVersion { get; set; }
    public int? Channels { get; set; }
    public string Communication { get; set; } = "";
    public string TechnicalReference { get; set; } = "";
    public string Storage { get; set; } = "";
    public string Retention { get; set; } = "";
    public DateOnly? WarrantyUntil { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
    [System.Text.Json.Serialization.JsonIgnore]
    public ushort SequenceNumber { get; set; }
    public string Number => RecordCode.Format(SequenceNumber, "EQ");
}

public sealed class SecurityOccurrence : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid SiteId { get; set; }
    public Guid? SystemId { get; set; }
    public Guid? AssetId { get; set; }
    public Guid? AssigneeId { get; set; }
    public Guid? OrderId { get; set; }
    public string Category { get; set; } = "";
    public string Priority { get; set; } = "";
    public string Description { get; set; } = "";
    public string Status { get; set; } = "Aberta";
    public DateTimeOffset Occurred { get; set; }
    public DateTimeOffset? Due { get; set; }
    public DateTimeOffset? Resolved { get; set; }
    public string? ExternalProtocol { get; set; }
    public string? ExternalSource { get; set; }
    public string? SourceEnvironment { get; set; }
    public int Version { get; set; } = 1;
    [System.Text.Json.Serialization.JsonIgnore]
    public ushort SequenceNumber { get; set; }
    public string Number => RecordCode.Format(SequenceNumber, "OC");
}

public sealed class SecurityOccurrenceAction : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OccurrenceId { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset Created { get; set; }
    public string Action { get; set; } = "";
    public string Note { get; set; } = "";
    public int OccurrenceVersion { get; set; }
}

public sealed class SecurityOccurrenceReopening : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid OccurrenceId { get; set; }
    public int OccurrenceVersion { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? AssigneeId { get; set; }
    public DateTimeOffset? Due { get; set; }
    public DateTimeOffset Resolved { get; set; }
    public DateTimeOffset Reopened { get; set; }
}

public sealed class SecurityPart : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid? SystemId { get; set; }
    public Guid? SystemSiteId { get; set; }
    public string Name { get; set; } = "";
    public string Location { get; set; } = "";
    public string Supplier { get; set; } = "";
    public int Balance { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
    [System.Text.Json.Serialization.JsonIgnore]
    public ushort SequenceNumber { get; set; }
    public string Number => RecordCode.Format(SequenceNumber, "PC");
}

public sealed class SecurityPartMovement : IBranchRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PartId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid OperationId { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset Created { get; set; }
    public string Kind { get; set; } = "";
    public int Quantity { get; set; }
    public int BalanceAfter { get; set; }
    public int PartVersion { get; set; }
    public string Reason { get; set; } = "";
}
