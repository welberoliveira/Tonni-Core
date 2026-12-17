using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstInviteRevocationIsAtomicAndAuditedInEachInvitedBranch()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var protection = new EphemeralDataProtectionProvider();
        var admin = await SignIn(db, "admin");
        var team = For(admin);
        var branches = team.Units().Take(2).Select(row => row.Id).ToArray();
        Assert.Equal(2, branches.Length);
        var first = await Invite(team, branches);
        var second = await Invite(team, [branches[1]]);
        var third = await Invite(team, [branches[0]]);

        var accepted = await db.Invitations.SingleAsync(row => row.Id == third, ct);
        accepted.Accepted = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<InvalidData>(() => team.RevokeBatchAsync([first, third], ct));
        Assert.Null(await Revoked(first));

        var otherUnit = admin.Units.First(unit => unit.CompanyId != admin.CompanyId && unit.Administrator && unit.Active);
        var other = For(await SignIn(db, "admin", otherUnit.CompanyId, otherUnit.BranchId));
        var outside = await Invite(other, [otherUnit.BranchId]);
        team = For(await SignIn(db, "admin", admin.CompanyId, admin.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => team.RevokeBatchAsync([first, outside], ct));
        Assert.Null(await Revoked(first));

        Assert.Equal(2, await team.RevokeBatchAsync([first, second, second], ct));
        Assert.Equal(0, await team.RevokeBatchAsync([first, second], ct));
        Assert.NotNull(await Revoked(first));
        Assert.NotNull(await Revoked(second));
        Assert.Null(await Revoked(outside));
        Assert.Equal(branches.Order(), (await AuditBranches(first)).Order());
        Assert.Equal([branches[1]], await AuditBranches(second));
        await Assert.ThrowsAsync<AccessDenied>(() => ForTechnician());
        await transaction.RollbackAsync(ct);

        TeamAdministration For(Access access) => new(db, access, new AccessService(db, access), product, protection);

        Task<Guid> Invite(TeamAdministration service, Guid[] targets) => service.InviteAsync(new(
            $"{Guid.NewGuid():N}@tonni.test", Roles.Technician, [Permission.Operations], targets, "Técnico fictício"),
            "http://localhost/sst/ativar", ct);

        Task<DateTimeOffset?> Revoked(Guid id) => db.Invitations.IgnoreQueryFilters().Where(row => row.Id == id).Select(row => row.Revoked).SingleAsync(ct);

        Task<Guid[]> AuditBranches(Guid id) => db.Audit.AsNoTracking().Where(row => row.EntityId == id && row.Action == "permissao.revogar_convite")
            .Select(row => row.BranchId).ToArrayAsync(ct);

        async Task ForTechnician()
        {
            var technician = await SignIn(db, "tecnico");
            await For(technician).RevokeBatchAsync([first], ct);
        }
    }
}
