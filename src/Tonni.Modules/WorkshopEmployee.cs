using System.Text.Json.Serialization;

namespace Tonni.Modules;

public sealed class WorkshopEmployee : IBranchRecord
{
    public const string WorkshopTable = "funcionario_oficina";
    public const string WaterTable = "funcionario_entrega";
    public static bool Supports(string? segment) => segment is "extintores" or "agua-e-gas";
    public static string AuditAction(string segment, string action) =>
        (segment == "agua-e-gas" ? "agua" : "oficina") + ".funcionario_" + action;

    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public string Name { get; set; } = "";
    public string Job { get; set; } = "";
    public bool Technician { get; set; }
    public bool Seller { get; set; }
    public string City { get; set; } = "";
    public string Address { get; set; } = "";
    public string Phone { get; set; } = "";
    public string AlternatePhone { get; set; } = "";
    public string? Email { get; set; }
    [JsonIgnore] public string? ProtectedCpf { get; set; }
    [JsonIgnore] public string? CpfEnding { get; set; }
    [JsonIgnore] public decimal? Commission { get; set; }
    public Guid? AccountId { get; set; }
    public Guid? InvitationId { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}
