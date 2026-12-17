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
    [SolarCompanyExportFact]
    public async Task ClimateTechniciansKeepBranchScopeCpfInvitationsAndCommissionRules()
    {
        var product = Products.Find("climatizacao")!;
        var ct = CancellationToken.None;
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, product);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var owner = (await SignIn(db, "admin")).User;
        var reviewer = (await SignIn(db, "tecnico")).User;
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var company = new Company { Name = "Carteira fictícia " + stamp };
        var separate = new Company { Name = "Outra empresa " + stamp };
        var unit = new Branch { CompanyId = company.Id, Name = "Matriz fictícia", Headquarters = true };
        var otherUnit = new Branch { CompanyId = company.Id, Name = "Outra filial" };
        var foreignUnit = new Branch { CompanyId = separate.Id, Name = "Outra matriz", Headquarters = true };
        var worker = new Account { Name = "Zilda " + stamp, Email = $"zilda-{stamp}@example.invalid", Issuer = "teste", Subject = stamp };
        var member = Link(unit, worker, Roles.Technician, [Permission.Operations, Permission.Reports]);
        var memberElsewhere = Link(otherUnit, worker, Roles.Technician, [Permission.Operations]);
        var review = Link(unit, reviewer, Roles.Technician, [ClimatePermissions.TeamCustom, ClimatePermissions.TeamRead]);
        db.AddRange(company, separate, unit, otherUnit, foreignUnit, worker, member, memberElsewhere, review,
            new Credential { AccountId = worker.Id, Login = "zilda-" + stamp, Email = worker.Email },
            Link(unit, owner, Roles.Administrator, Permission.Standard), Link(otherUnit, owner, Roles.Administrator, Permission.Standard),
            Link(foreignUnit, owner, Roles.Administrator, Permission.Standard));
        await db.SaveChangesAsync(ct);

        var keys = new EphemeralDataProtectionProvider();
        var (roster, team) = await ForAsync("admin", unit);
        var legacy = Assert.Single((await roster.DirectoryAsync(stamp, "todos", 1, 10, ct)).Rows);
        Assert.Equal(member.Id, legacy.Id);
        Assert.Equal(0, legacy.Version);
        Assert.Equal("zilda-" + stamp, legacy.Login);
        Assert.Equal("Ativação pendente", legacy.AccessStatus);
        Assert.Equal(legacy.Id, Assert.Single((await roster.DirectoryAsync("zilda-" + stamp, "todos", 1, 10, ct)).Rows).Id);
        Assert.Contains(await roster.AvailableAccountsAsync(null, ct), item => item.Id == worker.Id);

        var draft = new ClimateTechnicianInput(Guid.NewGuid(), 0, "Ana " + stamp, $"ana-{stamp}@example.invalid",
            "(31) 99999-1888", "CRT 1234", "Refrigeração", "529.982.247-25", false, new DateOnly(2024, 4, 18), null,
            true, true, 6.25m);
        await Assert.ThrowsAsync<InvalidData>(() => roster.SaveAsync(null, draft with { Cpf = "111.111.111-11" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => roster.SaveAsync(null, draft with { HiredOn = new DateOnly(999, 1, 1) }, ct));
        var id = await roster.SaveAsync(null, draft, ct);
        var row = await roster.ReadAsync(id, ct);
        Assert.Equal("4725", row.CpfEnding);
        Assert.Equal("Sem acesso", row.AccessStatus);
        Assert.Equal("Percentual previsto", row.CommissionMode);
        Assert.Equal(6.25m, row.Commission);
        var persisted = await db.ClimateTechnicians.AsNoTracking().SingleAsync(item => item.Id == id, ct);
        Assert.NotNull(persisted.ProtectedCpf);
        Assert.DoesNotContain("52998224725", persisted.ProtectedCpf);
        Assert.Equal(new[] { id, legacy.Id }, (await roster.DirectoryAsync(stamp, null, 1, 10, ct)).Rows.Select(item => item.Id));
        Assert.Single((await roster.DirectoryAsync("Refrigeração", "ativos", 1, 10, ct)).Rows);

        var edit = draft with { Version = row.Version, Cpf = null, ApplyCommission = false };
        await roster.SaveAsync(id, edit with { Active = false }, ct);
        Assert.Empty((await roster.DirectoryAsync("Ana", "ativos", 1, 10, ct)).Rows);
        Assert.Equal(id, Assert.Single((await roster.DirectoryAsync("Ana", "inativos", 1, 10, ct)).Rows).Id);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => roster.SaveAsync(id, edit with { RemoveCpf = true }, ct));
        await roster.SaveAsync(id, edit with { Version = 2, RemoveCpf = true }, ct);
        Assert.Null((await roster.ReadAsync(id, ct)).CpfEnding);

        var legacyEdit = draft with { Name = legacy.Name, Email = legacy.Email, Cpf = null, AccountId = worker.Id, Rate = 7.50m };
        Assert.Equal(member.Id, await roster.SaveAsync(member.Id, legacyEdit, ct));
        var rule = await db.ClimateCommissionRules.AsNoTracking().SingleAsync(item => item.TechnicianId == worker.Id, ct);
        Assert.Equal(7.50m, rule.Rate);
        Assert.Equal(ClimateCosts.CommissionPercent, rule.Mode);
        Assert.Equal(member.Id, (await roster.ReadAsync(member.Id, ct)).MembershipId);
        Assert.DoesNotContain(await roster.AvailableAccountsAsync(null, ct), item => item.Id == worker.Id);
        await Assert.ThrowsAsync<InvalidData>(() => roster.SaveAsync(null, legacyEdit with { Operation = Guid.NewGuid(), ApplyCommission = false }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => roster.SaveAsync(member.Id, legacyEdit with { Version = 1, Rate = 15m }, ct));
        await roster.SaveAsync(member.Id, legacyEdit with { Version = 1, Rate = 0m, CommissionVersion = rule.Version }, ct);
        Assert.False((await db.ClimateCommissionRules.AsNoTracking().SingleAsync(item => item.Id == rule.Id, ct)).Active);
        Assert.True((await db.Memberships.AsNoTracking().SingleAsync(item => item.Id == member.Id, ct)).Active);

        var (viewer, _) = await ForAsync("tecnico", unit);
        Assert.Null((await viewer.ReadAsync(id, ct)).Commission);
        await Assert.ThrowsAsync<AccessDenied>(() => viewer.SaveAsync(id, edit with { Version = 3 }, ct));
        var (elsewhere, _) = await ForAsync("admin", otherUnit);
        await Assert.ThrowsAsync<MissingRecord>(() => elsewhere.ReadAsync(id, ct));
        Assert.Equal(memberElsewhere.Id, Assert.Single((await elsewhere.DirectoryAsync(null, null, 1, 10, ct)).Rows).Id);
        var (foreign, _) = await ForAsync("admin", foreignUnit);
        await Assert.ThrowsAsync<MissingRecord>(() => foreign.ReadAsync(id, ct));

        (roster, team) = await ForAsync("admin", unit);
        var mailAddress = "http://localhost/climatizacao/ativar";
        var invite = new TeamInviteInput(draft.Email, Roles.Technician, [Permission.Operations], [unit.Id],
            draft.Name, Operation: Guid.NewGuid(), ClimateTechnicianId: id);
        await Assert.ThrowsAsync<InvalidData>(() => team.InviteAsync(invite with { Role = Roles.Administrator }, mailAddress, ct));
        var mailIds = await db.IdentityMails.AsNoTracking().Select(item => item.Id).ToListAsync(ct);
        var inviteId = await team.InviteAsync(invite, mailAddress, ct);
        Assert.Equal(inviteId, await team.InviteAsync(invite, mailAddress, ct));
        Assert.True((await roster.ReadAsync(id, ct)).InvitationPending);
        await Assert.ThrowsAsync<InvalidData>(() => roster.SaveAsync(id, edit with { Version = 4, Active = false }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => team.InviteAsync(invite with { Operation = Guid.NewGuid() }, mailAddress, ct));
        var queued = Assert.Single(await db.IdentityMails.AsNoTracking().Where(item => !mailIds.Contains(item.Id)).ToListAsync(ct));
        var mail = IdentityOutbox.Read(keys, queued.Payload);
        Assert.Equal(draft.Email, mail.Email);
        var code = mail.Message.Split("codigo=")[1].Trim();
        var invited = new Access();
        var acceptance = new AccessService(db, invited);
        await acceptance.ResolveAsync("teste-carteira", stamp, draft.Name!, draft.Email!, false, null, null, ct);
        await acceptance.AcceptAsync(code, ct);

        (roster, team) = await ForAsync("admin", unit);
        var accepted = await roster.ReadAsync(id, ct);
        Assert.False(accepted.InvitationPending);
        Assert.Equal(invited.User.Id, accepted.AccountId);
        Assert.NotNull(accepted.MembershipId);
        Assert.Equal("Percentual previsto", accepted.CommissionMode);
        Assert.False(await db.ClimateCommissionRules.AnyAsync(item => item.TechnicianId == invited.User.Id, ct));
        await roster.SaveAsync(id, edit with { Version = accepted.Version, AccountId = accepted.AccountId, ApplyCommission = true }, ct);
        Assert.Equal(6.25m, (await db.ClimateCommissionRules.SingleAsync(item => item.TechnicianId == invited.User.Id, ct)).Rate);
        Assert.DoesNotContain(await db.Audit.AsNoTracking().Where(item => item.EntityId == id).Select(item => item.Detail).ToListAsync(ct),
            detail => detail is not null && (detail.Contains("529") || detail.Contains(draft.Email!)));
        await tx.RollbackAsync(ct);

        async Task<(ClimateTechnicians, TeamAdministration)> ForAsync(string login, Branch branch)
        {
            var scope = await SignIn(db, login, branch.CompanyId, branch.Id);
            var audit = new AccessService(db, scope);
            var appTeam = new TeamAdministration(db, scope, audit, product, keys);
            return (new(db, scope, audit, appTeam, keys, new(db, scope, audit, product), product), appTeam);
        }

        static Membership Link(Branch branch, Account vendor, string role, string[] permissions) => new()
        {
            CompanyId = branch.CompanyId, BranchId = branch.Id, AccountId = vendor.Id, Role = role, Permissions = permissions
        };
    }
}
