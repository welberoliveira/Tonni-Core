using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class TeamAdministration
{
    public async Task<(string Name, string Email)> WorkshopInvitationContactAsync(Guid employee, CancellationToken ct)
    {
        if (!HasWorkshopEmployees) throw new MissingRecord();
        access.RequireAdmin();
        var row = await db.WorkshopEmployees.AsNoTracking().SingleOrDefaultAsync(item => item.CompanyId == access.CompanyId
            && item.BranchId == access.BranchId && item.Id == employee, ct) ?? throw new MissingRecord();
        await ValidateWorkshopInvitationAsync(row, row.Email, ct);
        return (row.Name, row.Email!);
    }

    private async Task<WorkshopEmployee?> WorkshopInviteTargetAsync(Guid? id, string email, CancellationToken ct)
    {
        if (id is not Guid key) return null;
        var row = await db.WorkshopEmployees.SingleOrDefaultAsync(item => item.CompanyId == access.CompanyId
            && item.BranchId == access.BranchId && item.Id == key, ct) ?? throw new MissingRecord();
        await ValidateWorkshopInvitationAsync(row, email, ct);
        return row;
    }

    private async Task ValidateWorkshopInvitationAsync(WorkshopEmployee row, string? email, CancellationToken ct)
    {
        if (!row.Active || row.AccountId.HasValue || row.Email is null || row.Email != email)
            throw new InvalidData("Confira se a ficha está ativa, tem o e-mail informado e está sem usuário vinculado.");
        if (row.InvitationId is Guid invite && await db.Invitations.AsNoTracking().AnyAsync(item => item.CompanyId == row.CompanyId
            && item.BranchId == row.BranchId && item.Id == invite && item.Accepted == null && item.Revoked == null
            && item.Expires > DateTimeOffset.UtcNow, ct))
            throw new InvalidData("Já existe um convite pendente. Consulte-o em Equipe.");
    }

    private async Task<IReadOnlyList<TeamMember>> WithWorkshopEmployeesAsync(TeamMember[] members, CancellationToken ct)
    {
        if (!HasWorkshopEmployees || members.Length == 0) return members;
        var accounts = members.Select(member => member.Account).Distinct().ToArray();
        var branches = members.Select(member => member.Branch).Distinct().ToArray();
        var staff = await db.WorkshopEmployees.AsNoTracking().Where(row => row.CompanyId == access.CompanyId
            && branches.Contains(row.BranchId) && row.AccountId.HasValue && accounts.Contains(row.AccountId.Value))
            .Select(row => new { row.AccountId, row.BranchId, row.Id, row.Name }).ToListAsync(ct);
        var byMember = staff.ToDictionary(row => (row.BranchId, row.AccountId!.Value));
        return members.Select(row => byMember.TryGetValue((row.Branch, row.Account), out var employee)
            ? row with { EmployeeId = employee.Id, EmployeeName = employee.Name } : row).ToArray();
    }
}
