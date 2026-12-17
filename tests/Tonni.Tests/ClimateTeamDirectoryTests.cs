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
    public async Task ClimateTeamListsCompletedLoginsAndCountsAppliedModelRevisionsByBranch()
    {
        var connection = Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")
            ?? throw new InvalidOperationException("Configure o banco de testes local.");
        var product = Products.Find("climatizacao")!;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(), connection).Options, product);
        var ct = CancellationToken.None;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var sample = await SignIn(db, "admin");
        var actor = sample.User.Id;
        var marker = "Equipe QA " + Guid.NewGuid().ToString("N")[..8];
        var company = new Company { Name = marker };
        var separate = new Company { Name = marker + " independente" };
        var matrix = new Branch { CompanyId = company.Id, Name = "Matriz", Headquarters = true };
        var branch = new Branch { CompanyId = company.Id, Name = "Filial" };
        var outside = new Branch { CompanyId = separate.Id, Name = "Matriz independente", Headquarters = true };
        var invited = Person("Ana");
        var historical = Person("Bianca");
        var pendingLogin = Person("Carla");
        var unrelated = Person("Daniel");
        var readWithoutTeam = Person("Eva");
        db.AddRange(company, separate, matrix, branch, outside, invited, historical, pendingLogin, unrelated, readWithoutTeam,
            Link(matrix, actor, Roles.Administrator, Permission.Standard), Link(branch, actor, Roles.Administrator, Permission.Standard),
            Link(outside, actor, Roles.Administrator, Permission.Standard),
            Link(branch, historical.Id, Roles.Technician, [Permission.Operations], false),
            Link(branch, pendingLogin.Id, Roles.Technician, [Permission.Operations]),
            Link(branch, readWithoutTeam.Id, Roles.Technician, [Permission.Operations]),
            Link(outside, unrelated.Id, Roles.Technician, [Permission.Operations]));
        var completed = DateTimeOffset.Parse("2026-11-20T13:15:00Z", System.Globalization.CultureInfo.InvariantCulture);
        db.IdentityAudits.AddRange(Event(invited, "entrada", "permitida", completed),
            Event(invited, "segundo_fator.configurar", "permitida", completed.AddHours(1)),
            Event(invited, "entrada", "recusada", completed.AddHours(3)),
            Event(invited, "segundo_fator.renovar", "permitida", completed.AddHours(4)),
            Event(pendingLogin, "entrada", "segundo_fator", completed.AddHours(5)),
            Event(unrelated, "entrada", "permitida", completed.AddHours(6)));
        await db.SaveChangesAsync(ct);
        var owner = await SignIn(db, "admin", company.Id, branch.Id);
        var keys = new EphemeralDataProtectionProvider();
        var service = new TeamAdministration(db, owner, new(db, owner), product, keys);
        var draft = new TeamAccessModelInput(branch.Id, marker + " Modelo", "Descrição verificável", Roles.Technician,
            [Permission.Operations]);
        var model = await service.SaveAccessModelAsync(null, draft, ct);
        var inviteId = await service.InviteAsync(new(invited.Email, Roles.Technician, null, [branch.Id, matrix.Id],
            Name: invited.Name, Operation: Guid.NewGuid(), Model: new(model, 1)), "http://localhost/climatizacao/ativar", ct);
        var invitation = await db.Invitations.IgnoreQueryFilters().SingleAsync(row => row.Id == inviteId, ct);
        await service.SaveAccessModelAsync(model, draft with { Version = 1, Permissions = [Permission.Operations, Permission.Reports] }, ct);
        await TeamAdministration.AddAcceptedMembershipsAsync(db, invitation, invited.Id, invitation.Permissions, [branch.Id, matrix.Id], ct);
        invitation.Accepted = completed;
        await db.SaveChangesAsync(ct);

        var all = await service.ClimateUsersAsync(branch.Id, marker, Roles.Technician, null, 5000, 10, ct);
        Assert.Equal((3, 1, 4, 1, 10), (all.Active, all.Inactive, all.Total, all.Page, all.Size));
        var row = Assert.Single(all.Rows, item => item.Account == invited.Id);
        Assert.Equal(completed.AddHours(1), row.LastLogin);
        Assert.Equal(model, row.AppliedModel?.Id);
        Assert.Equal(1, row.AppliedModel?.Version);
        Assert.Equal(new[] { Permission.Operations }, row.Permissions);
        Assert.Null(Assert.Single(all.Rows, item => item.Account == pendingLogin.Id).LastLogin);
        Assert.Null(Assert.Single(all.Rows, item => item.Account == historical.Id).LastLogin);
        var inactive = await service.ClimateUsersAsync(branch.Id, marker, null, false, 1, 25, ct);
        Assert.Equal(historical.Id, Assert.Single(inactive.Rows).Account);
        await Assert.ThrowsAsync<InvalidData>(() => service.ClimateUsersAsync(branch.Id, null, null, null, 1, 8, ct));
        Assert.Equal(model, (await service.MemberAsync(row.Id, ct)).AppliedModel?.Id);
        Assert.Equal(3, (await service.ProfileAsync(branch.Id, Roles.Technician, ct)).ActiveMembers);
        var models = await service.AccessModelsAsync(branch.Id, marker, true, 1, ct);
        Assert.Equal(1, models.Total);
        Assert.Equal(1, Assert.Single(models.Rows).ActiveMembers);

        await service.UpdateMemberAsync(row.Id, new(Roles.Technician, row.Permissions, false, row.Version, null), ct);
        Assert.Equal(0, (await service.AccessModelAsync(model, ct)).ActiveMembers);
        var suspended = await service.MemberAsync(row.Id, ct);
        Assert.Equal(1, suspended.AppliedModel?.Version);
        await service.UpdateMemberAsync(suspended.Id, new(Roles.Technician, [Permission.Operations, Permission.Reports], true, suspended.Version, null), ct);
        Assert.Null((await service.MemberAsync(suspended.Id, ct)).AppliedModel);
        Assert.Equal(0, (await service.AccessModelAsync(model, ct)).ActiveMembers);
        var cross = await service.ClimateUsersAsync(matrix.Id, marker, Roles.Technician, null, 1, 10, ct);
        Assert.Equal(completed.AddHours(1), Assert.Single(cross.Rows).LastLogin);

        var outsider = await SignIn(db, "admin", separate.Id, outside.Id);
        var isolated = new TeamAdministration(db, outsider, new(db, outsider), product, keys);
        Assert.Equal(unrelated.Id, Assert.Single((await isolated.ClimateUsersAsync(outside.Id, marker, null, null, 1, 10, ct)).Rows).Account);
        await Assert.ThrowsAsync<MissingRecord>(() => isolated.MemberAsync(row.Id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => isolated.AccessModelAsync(model, ct));
        await tx.RollbackAsync(ct);

        Account Person(string name) => new() { Issuer = "teste-diretorio-clima", Subject = Guid.NewGuid().ToString("N"),
            Name = marker + " " + name, Email = Guid.NewGuid().ToString("N") + "@example.invalid" };
        static IdentityAudit Event(Account account, string action, string result, DateTimeOffset at) =>
            new() { AccountId = account.Id, Action = action, Result = result, Created = at };
        static Membership Link(Branch unit, Guid account, string role, string[] permissions, bool active = true) =>
            new() { CompanyId = unit.CompanyId, BranchId = unit.Id, AccountId = account, Role = role, Permissions = permissions, Active = active };
    }
}
