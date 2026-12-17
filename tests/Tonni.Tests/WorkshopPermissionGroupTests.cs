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
    public async Task WorkshopPermissionGroupsApplyARevisionOnlyWithinTheirBranch()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var keys = new EphemeralDataProtectionProvider();
        var admin = await SignIn(db, "admin");
        var team = Service(admin);
        var main = team.Units().Single(unit => unit.Id == team.CurrentBranch);
        var sibling = team.Units().First(unit => unit.Id != main.Id);
        var otherCompany = admin.Units.First(unit => unit.CompanyId != admin.CompanyId && unit.Active && unit.Administrator);
        var stamp = Guid.NewGuid().ToString("N");
        var groupInput = new TeamAccessModelInput(main.Id, "Equipe de inspeção " + stamp, "Grupo fictício", Roles.Technician,
            [Permission.Operations, Permission.Reports]);
        var group = await team.SaveAccessModelAsync(null, groupInput, ct);
        var version = await team.AccessModelAsync(group, ct);
        Assert.Matches(@"^PA\d{3}$", version.Code);
        Assert.Equal(group, Assert.Single((await team.AccessModelsAsync(main.Id, stamp, true, 1, ct)).Rows).Id);
        Assert.Empty((await team.AccessModelsAsync(sibling.Id, stamp, true, 1, ct)).Rows);
        await Assert.ThrowsAsync<InvalidData>(() => team.SaveAccessModelAsync(null, groupInput, ct));
        await Assert.ThrowsAsync<InvalidData>(() => team.SaveAccessModelAsync(null, groupInput with { Permissions = ["permissao-invalida"] }, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => team.SaveAccessModelAsync(group, groupInput with { Branch = sibling.Id, Version = version.Version }, ct));

        var reference = new TeamModelReference(group, version.Version);
        var name = "Técnico convidado fictício";
        var invite = new TeamInviteInput($"convite-{stamp}@example.invalid", Roles.Administrator, Permission.Standard, [main.Id],
            Name: name, Operation: Guid.NewGuid(), Model: reference);
        const string activation = "http://localhost/extintores/ativar";
        await Assert.ThrowsAsync<InvalidData>(() => team.InviteAsync(invite with { Branches = [main.Id, sibling.Id] }, activation, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => team.InviteAsync(invite with { Branches = [sibling.Id] }, activation, ct));
        var permitted = await team.PreviewAccessModelAsync(reference, [main.Id], ct);
        Assert.Equal(version.Permissions, permitted.Permissions);
        var invited = await team.InviteAsync(invite, activation, ct);
        Assert.Equal(invited, await team.InviteAsync(invite, activation, ct));
        var queued = Assert.Single(db.IdentityMails.Local);
        var mail = IdentityOutbox.Read(keys, queued.Payload);
        Assert.Equal(invite.Email, mail.Email);
        var code = mail.Message.Split("codigo=")[1].Trim();

        var person = new Account { Issuer = "teste-grupo", Subject = stamp, Name = "Técnico fictício", Email = $"equipe-{stamp}@example.invalid" };
        db.Accounts.Add(person);
        var member = new Membership { CompanyId = admin.CompanyId, BranchId = main.Id, AccountId = person.Id,
            Role = Roles.Technician, Permissions = [Permission.Clients] };
        db.Memberships.Add(member);
        await db.SaveChangesAsync(ct);
        await team.UpdateMemberAsync(member.Id, new(Roles.Administrator, Permission.Standard, true, member.Version, null, Model: reference), ct);
        var assigned = await team.MemberAsync(member.Id, ct);
        Assert.Equal(Roles.Technician, assigned.Role);
        Assert.Equal(version.Permissions, assigned.Permissions);
        Assert.True(await db.Audit.AsNoTracking().AnyAsync(row => row.EntityId == member.Id && row.Action == "permissao.modelo_aplicar"
            && row.BranchId == main.Id && row.Detail!.Contains("Revisão 1"), ct));

        await team.SaveAccessModelAsync(group, groupInput with { Version = version.Version, Name = "Grupo revisado " + stamp,
            Permissions = [Permission.Finance], Active = false }, ct);
        var updated = await team.AccessModelAsync(group, ct);
        Assert.False(updated.Active);
        Assert.Equal(version.Version + 1, updated.Version);
        Assert.DoesNotContain(await team.AccessModelOptionsAsync(main.Id, ct), row => row.Id == group);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => team.PreviewAccessModelAsync(reference, [main.Id], ct));
        await Assert.ThrowsAsync<InvalidData>(() => team.PreviewAccessModelAsync(new(group, updated.Version), [main.Id], ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => team.SaveAccessModelAsync(group, groupInput with { Version = version.Version }, ct));

        Assert.Equal(invited, await team.InviteAsync(invite, activation, ct));
        var listed = Assert.Single(await team.InvitesAsync(main.Id, invite.Email, "Pendente", 0, 10, ct));
        Assert.Equal(new TeamAppliedInviteModel(group, version.Name, version.Version), listed.Model);
        Assert.Equal(version.Permissions, (await team.MemberAsync(member.Id, ct)).Permissions);

        var newAccount = new Access();
        var identity = new AccessService(db, newAccount);
        await identity.ResolveAsync("teste-grupo-extintores", stamp, name, invite.Email!, false, null, null, ct);
        await identity.AcceptAsync(code, ct);
        var accepted = Assert.Single(await db.Memberships.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.AccountId == newAccount.User.Id).ToArrayAsync(ct));
        Assert.Equal(main.Id, accepted.BranchId);
        Assert.Equal(Roles.Technician, accepted.Role);
        Assert.Equal(version.Permissions, accepted.Permissions);
        Assert.Equal(admin.CompanyId, accepted.CompanyId);

        var foreign = Service(await SignIn(db, "admin", otherCompany.CompanyId, otherCompany.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => foreign.AccessModelAsync(group, ct));
        var tech = Service(await SignIn(db, "tecnico"));
        await Assert.ThrowsAsync<AccessDenied>(() => tech.AccessModelAsync(group, ct));
        await transaction.RollbackAsync(ct);

        TeamAdministration Service(Access actor) => new(db, actor, new(db, actor), product, keys);
    }
}
