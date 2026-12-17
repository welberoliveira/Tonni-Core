using System.Text.Json.Serialization;

namespace Tonni.Modules;

public interface IClientDirectoryEntry : IBranchRecord
{
    Guid Id { get; }
    Guid ClientUnitId { get; set; }
    string Name { get; set; }
    bool Active { get; set; }
    int Version { get; set; }
}

public sealed class ClientContact : IClientDirectoryEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public string Name { get; set; } = "";
    public string JobTitle { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string PreferredChannel { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ContactType { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Tags { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Favorite { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? RegisteredAt { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class ClientAddress : IClientDirectoryEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ClientUnitId { get; set; }
    public string Name { get; set; } = "";
    public string PostalCode { get; set; } = "";
    public string Street { get; set; } = "";
    public string Number { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Complement { get; set; }
    public string District { get; set; } = "";
    public string City { get; set; } = "";
    public string State { get; set; } = "";
    public string? PestType { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}
