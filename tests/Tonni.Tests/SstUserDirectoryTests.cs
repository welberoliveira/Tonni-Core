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
    public async Task SstUserDirectoryShowsOnlyAuthorizedMembershipsAndLocalLogins()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var protection = new EphemeralDataProtectionProvider();
        var admin = await SignIn(db, "admin");
        var team = For(admin);
        var branch = team.Units().First(unit => unit.Id != admin.BranchId);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var first = Add(1, admin.BranchId);
        for (var i = 2; i <= 6; i++) Add(i, admin.BranchId);
        var legacy = Add(7, admin.BranchId, local: false);
        var reused = new Membership { CompanyId = admin.CompanyId, BranchId = branch.Id, AccountId = first.AccountId, Permissions = [Permission.Operations] };
        db.Memberships.Add(reused);
        first.Permissions = [Permission.Operations, Permission.Clinical];
        var restrictedAdmin = Add(8, branch.Id, role: Roles.Administrator);
        await db.SaveChangesAsync(ct);

        var criteria = new SstUserDirectoryFilter(admin.BranchId, tag, null, "Pessoa fictícia", admin.Unit.Company,
            Roles.Technician, true, "-login", 1, 5);
        var firstPage = await team.SstUsersAsync(criteria, ct);
        Assert.Equal((1, 5, 7, 2), (firstPage.First, firstPage.Last, firstPage.Total, firstPage.Pages));
        Assert.Equal($"{tag}-usuario-6", firstPage.Items[0].Login);
        Assert.All(firstPage.Items, row => Assert.Equal(admin.Unit.Company, row.Employer));
        var last = await team.SstUsersAsync(criteria with { Page = int.MaxValue }, ct);
        Assert.Equal(2, last.Page);
        Assert.Equal(first.Id, last.Items[0].Member.Id);
        Assert.DoesNotContain(Permission.Clinical, last.Items[0].Member.Permissions);
        Assert.Equal(legacy.Id, last.Items[1].Member.Id);
        Assert.Null(last.Items[1].Login);
        var byLogin = await team.SstUsersAsync(criteria with { Search = null, Login = $"{tag.ToUpperInvariant()}-USUARIO-1" }, ct);
        Assert.Equal(first.Id, Assert.Single(byLogin.Items).Member.Id);
        Assert.Empty((await team.SstUsersAsync(criteria with { Employer = "Empresa fora do recorte " + tag }, ct)).Items);
        Assert.Equal(reused.Id, Assert.Single((await team.SstUsersAsync(criteria with { Branch = branch.Id, Login = $"{tag}-usuario-1" }, ct)).Items).Member.Id);
        await Assert.ThrowsAsync<InvalidData>(() => team.SstUsersAsync(criteria with { Size = 3 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => team.SstUsersAsync(criteria with { Order = "senha" }, ct));
        Assert.True(await db.Audit.AnyAsync(row => row.BranchId == admin.BranchId && row.Action == "sst.equipe.usuarios_listar", ct));

        await team.UpdateMemberAsync(first.Id, new(Roles.Technician, [Permission.Operations], false, 1, "Desativação fictícia"), ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => team.UpdateMemberAsync(first.Id, new(Roles.Technician, [Permission.Operations], true, 1, null), ct));
        Assert.Equal(first.Id, Assert.Single((await team.SstUsersAsync(criteria with { Active = false }, ct)).Items).Member.Id);
        Assert.True((await team.MemberAsync(reused.Id, ct)).Active);

        var branchOnly = await SignIn(db, $"{tag}-usuario-8", admin.CompanyId, branch.Id);
        Assert.Equal(restrictedAdmin.AccountId, branchOnly.User.Id);
        Assert.False(branchOnly.CanManageCompany);
        await Assert.ThrowsAsync<MissingRecord>(() => For(branchOnly).SstUsersAsync(criteria, ct));
        var own = await For(branchOnly).SstUsersAsync(criteria with { Branch = null }, ct);
        Assert.Equal(reused.Id, Assert.Single(own.Items).Member.Id);

        var technician = await SignIn(db, "tecnico");
        await Assert.ThrowsAsync<AccessDenied>(() => For(technician).SstUsersAsync(criteria with { Branch = null }, ct));
        var other = admin.Units.First(unit => unit.CompanyId != admin.CompanyId && unit.Administrator);
        var outside = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        Assert.Empty((await For(outside).SstUsersAsync(criteria with { Branch = null, Employer = null }, ct)).Items);
        await Assert.ThrowsAsync<MissingRecord>(() => For(outside).MemberAsync(first.Id, ct));
        await transaction.RollbackAsync(ct);

        TeamAdministration For(Access actor) => new(db, actor, new(db, actor), product, protection);
        Membership Add(int number, Guid unit, bool local = true, string role = Roles.Technician)
        {
            var login = $"{tag}-usuario-{number}";
            var person = new Account { Issuer = "tonni-local:sst", Subject = login, Name = $"Pessoa fictícia {tag} {number}", Email = login + "@tonni.test" };
            db.Accounts.Add(person);
            if (local) db.Credentials.Add(new()
            {
                AccountId = person.Id, Login = login, Email = person.Email, EmailVerified = true,
                PasswordHash = IdentitySecurity.HashPassword(Guid.NewGuid().ToString())
            });
            var membership = new Membership { CompanyId = admin.CompanyId, BranchId = unit, Role = role, AccountId = person.Id,
                Permissions = [Permission.Operations] };
            db.Memberships.Add(membership);
            return membership;
        }
    }
}
