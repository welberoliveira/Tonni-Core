namespace Tonni.Modules;

public sealed class InvitationUnit : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public Guid InvitationId { get; set; }
}

public sealed class PermissionProfile : IBranchRecord
{
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Role { get; set; } = Roles.Technician;
    public string[] Permissions { get; set; } = [];
    public int Version { get; set; } = 1;
}
