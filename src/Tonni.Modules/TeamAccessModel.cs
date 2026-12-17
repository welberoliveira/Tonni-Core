namespace Tonni.Modules;

public sealed class TeamAccessModel : IBranchRecord
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public ushort Number { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Role { get; set; } = Roles.Technician;
    public string[] Permissions { get; set; } = [];
    public bool Active { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class TeamInvitationModel : IBranchRecord
{
    public Guid InvitationId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ModelId { get; set; }
    public string Name { get; set; } = "";
    public int ModelVersion { get; set; }
}
