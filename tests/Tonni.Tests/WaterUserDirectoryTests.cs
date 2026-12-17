using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WaterUserDirectoryCountsScopedMatchesAndRevalidatesBranchAccess()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var keys = new EphemeralDataProtectionProvider();
        var admin = await SignIn(db, "admin");
        var primary = admin.Unit;
        var sibling = admin.Units.First(unit => unit.CompanyId == primary.CompanyId && unit.BranchId != primary.BranchId && unit.Administrator && unit.Active);
        var outside = admin.Units.First(unit => unit.CompanyId != primary.CompanyId && unit.Administrator);
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var password = IdentitySecurity.HashPassword("Acesso-ficticio-" + stamp);
        var technician = CreateAccount("tecnico", primary, sibling);
        var foreign = CreateAccount("externo", outside);
        await db.SaveChangesAsync(ct);
        var team = Service(admin);

        var first = await team.WaterUsersAsync(null, stamp, Roles.Technician, true, 1, 1, ct);
        Assert.Equal((2, 1, 1, true), (first.Total, first.Page, first.Size, first.More));
        Assert.Equal(technician, Assert.Single(first.Rows).Account);
        var clamped = await team.WaterUsersAsync(null, stamp, Roles.Technician, true, 99, 1, ct);
        Assert.Equal((2, 2, 1, false), (clamped.Total, clamped.Page, clamped.Size, clamped.More));
        Assert.NotEqual(first.Rows[0].Branch, Assert.Single(clamped.Rows).Branch);
        Assert.All(first.Rows.Concat(clamped.Rows), row => Assert.NotEqual(foreign, row.Account));
        var login = $"qa-{stamp}-tecnico";
        var query = await team.WaterUsersAsync(primary.BranchId, null, Roles.Technician, true, 1, 25, ct, login.ToUpperInvariant());
        var target = Assert.Single(query.Rows);
        Assert.Equal(1, query.Total);
        Assert.Equal(login, target.Login);
        var legacy = await team.MembersAsync(primary.BranchId, null, Roles.Technician, true, 0, 25, ct, login);
        Assert.Equal(target.Id, Assert.Single(legacy).Id);

        var disabled = new TeamChange(Roles.Technician, [Permission.Operations], false, target.Version, "Inativação fictícia");
        await team.UpdateMemberAsync(target.Id, disabled, ct);
        var inactive = await team.WaterUsersAsync(primary.BranchId, stamp, Roles.Technician, false, 1, 25, ct);
        Assert.Equal(1, inactive.Total);
        Assert.Equal(target.Id, Assert.Single(inactive.Rows).Id);
        Assert.Equal(0, (await team.WaterUsersAsync(primary.BranchId, stamp, Roles.Technician, true, 1, 25, ct)).Total);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => team.UpdateMemberAsync(target.Id, disabled with { Active = true }, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => team.WaterUsersAsync(outside.BranchId, stamp, Roles.Technician, true, 1, 25, ct));

        var holdingSession = new Access();
        var resolver = new AccessService(db, holdingSession);
        await resolver.ResolveLocalAsync(technician, true, primary.CompanyId, primary.BranchId, ct);
        Assert.DoesNotContain(holdingSession.Units, unit => unit.BranchId == primary.BranchId);
        Assert.Contains(holdingSession.Units, unit => unit.BranchId == sibling.BranchId);
        await Assert.ThrowsAsync<AccessDenied>(() => Service(holdingSession).WaterUsersAsync(null, stamp, null, null, 1, 25, ct));

        admin = await SignIn(db, "admin", primary.CompanyId, primary.BranchId);
        team = Service(admin);
        await team.UpdateMemberAsync(target.Id, new(Roles.Technician, [Permission.Operations, Permission.Reports], true,
            inactive.Rows[0].Version, "Reativação fictícia"), ct);
        var enabled = await team.WaterUsersAsync(primary.BranchId, stamp, Roles.Technician, true, 1, 25, ct);
        Assert.Equal(target.Id, Assert.Single(enabled.Rows).Id);
        Assert.Equal(1, enabled.Total);
        var audit = await db.Audit.AsNoTracking().Where(row => row.EntityId == target.Id && row.BranchId == primary.BranchId)
            .Select(row => row.Action).ToListAsync(ct);
        Assert.Contains("permissao.revogar", audit);
        Assert.Contains("permissao.alterar", audit);
        await resolver.ResolveLocalAsync(technician, true, primary.CompanyId, primary.BranchId, ct);
        Assert.Equal(primary.BranchId, holdingSession.Unit.BranchId);
        Assert.True(holdingSession.Unit.Can(Permission.Reports));

        await transaction.RollbackAsync(ct);

        TeamAdministration Service(Access actor) => new(db, actor, new(db, actor), product, keys);

        Guid CreateAccount(string label, params AllowedUnit[] units)
        {
            var key = $"qa-{stamp}-{label}";
            var account = new Account { Name = $"Pessoa fictícia {stamp} {label}", Issuer = "tonni-ficticio-equipe", Subject = key,
                Email = key + "@example.invalid" };
            db.Accounts.Add(account);
            db.Credentials.Add(new Credential { AccountId = account.Id, Login = key, Email = account.Email, PasswordHash = password, EmailVerified = true });
            foreach (var unit in units)
                db.Memberships.Add(new Membership { CompanyId = unit.CompanyId, BranchId = unit.BranchId, AccountId = account.Id,
                    Role = Roles.Technician, Permissions = [Permission.Operations] });
            return account.Id;
        }
    }
}
