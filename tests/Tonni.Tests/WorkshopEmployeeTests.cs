using System.Data;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Theory]
    [InlineData("extintores")]
    [InlineData("agua-e-gas")]
    public async Task WorkshopEmployeesSeparateBranchProfilesFromUserAccessAndLinkInvites(string slug)
    {
        var product = Products.Find(slug)!;
        var workshop = slug == "extintores";
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var keys = new EphemeralDataProtectionProvider();
        var admin = await SignIn(db, "admin");
        var main = admin.Unit;
        var otherBranch = admin.Units.First(unit => unit.CompanyId == main.CompanyId && unit.BranchId != main.BranchId && unit.Administrator);
        var otherCompany = admin.Units.First(unit => unit.CompanyId != main.CompanyId && unit.Administrator);
        var staff = Roster(admin);
        var team = Team(admin);
        var stamp = Guid.NewGuid().ToString("N");
        const string cpf = "529.982.247-25";
        var issuer = "teste-funcionarios-" + slug;
        var existingAccount = new Account { Issuer = issuer, Subject = "existente-" + stamp,
            Name = "Conta técnica fictícia", Email = $"existente-{stamp}@example.invalid" };
        db.Accounts.Add(existingAccount);
        var login = "equipe-login-" + stamp;
        db.Credentials.Add(new Credential { AccountId = existingAccount.Id, Login = login, Email = existingAccount.Email });
        db.Memberships.Add(new Membership { CompanyId = main.CompanyId, BranchId = main.BranchId, AccountId = existingAccount.Id,
            Role = Roles.Technician, Permissions = [Permission.Operations] });
        await db.SaveChangesAsync(ct);
        var existing = (await staff.AvailableAccountsAsync(null, ct)).Single(account => account.Id == existingAccount.Id);
        var existingInput = new WorkshopEmployeeInput(Guid.NewGuid(), 0, "Funcionário " + stamp, workshop ? "Inspeção" : "Entrega",
            Technician: workshop, City: workshop ? "Belo Horizonte" : null, Address: workshop ? "Rua Fictícia, 100" : null,
            Phone: "(31) 3214-5678", AlternatePhone: workshop ? "(31) 99111-1111" : null, Email: existing.Email,
            Cpf: cpf, SetCommission: true, Commission: 12.50m, Account: existing.Id);
        var employee = await staff.SaveAsync(null, existingInput, ct);
        Assert.Equal(employee, await staff.SaveAsync(null, existingInput, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => staff.SaveAsync(null, existingInput with { Job = "Outro" }, ct));
        var row = await staff.ReadAsync(employee, ct);
        Assert.Matches(@"^FU\d{3}$", row.Code);
        Assert.Equal("4725", row.CpfEnding);
        Assert.Equal(12.50m, row.Commission);
        Assert.Equal(existing.Id, row.Account);
        Assert.Equal("Vínculo ativo", row.AccessStatus);
        Assert.DoesNotContain("52998224725", JsonSerializer.Serialize(row));
        var stored = await db.WorkshopEmployees.AsNoTracking().SingleAsync(item => item.Id == employee, ct);
        Assert.DoesNotContain("52998224725", stored.ProtectedCpf!);
        var found = await staff.BrowseAsync(row.Code, workshop ? "Belo Horizonte" : null, "ativos", workshop, 1, ct);
        Assert.Equal(employee, Assert.Single(found.Rows).Id);
        Assert.Equal(1, found.Total);
        Assert.Empty((await staff.BrowseAsync(stamp + "-ausente", workshop ? "Contagem" : null, "ativos", workshop, 1, ct)).Rows);
        if (!workshop)
        {
            await Assert.ThrowsAsync<MissingRecord>(() => staff.BrowseAsync(stamp, null, "ativos", true, 1, ct));
            await Assert.ThrowsAsync<InvalidData>(() => staff.SaveAsync(employee, existingInput with { Version = row.Version, Seller = true }, ct));
        }
        Assert.DoesNotContain(await staff.AvailableAccountsAsync(null, ct), account => account.Id == existing.Id);
        Assert.Contains(await staff.AvailableAccountsAsync(employee, ct), account => account.Id == existing.Id);
        var user = await team.MemberAsync(row.Membership!.Value, ct);
        Assert.Equal(employee, user.EmployeeId);
        Assert.Equal(row.Name, user.EmployeeName);
        Assert.Equal(login, user.Login);
        Assert.Equal(employee, Assert.Single(await team.MembersAsync(main.BranchId, null, Roles.Technician, true, 0, 25, ct,
            login.ToUpperInvariant())).EmployeeId);
        Assert.Equal(user.Id, Assert.Single(await team.MembersAsync(main.BranchId, login, Roles.Technician, true, 0, 25, ct)).Id);
        Assert.Empty(await team.MembersAsync(otherBranch.BranchId, login, Roles.Technician, true, 0, 25, ct));
        Assert.Empty(await team.MembersAsync(main.BranchId, login, Roles.Administrator, true, 0, 25, ct));

        var otherInput = new WorkshopEmployeeInput(Guid.NewGuid(), 0, "Convidado " + stamp, workshop ? "Inspeção" : "Atendimento",
            Technician: workshop, Email: $"funcionario-{stamp}@example.invalid");
        await Assert.ThrowsAsync<InvalidData>(() => staff.SaveAsync(null, otherInput with { Account = existing.Id }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => staff.SaveAsync(null, otherInput with { Cpf = "111.111.111-11" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => staff.SaveAsync(null, otherInput with { SetCommission = true, Commission = 100.01m }, ct));
        var invitedEmployee = await staff.SaveAsync(null, otherInput, ct);
        var invite = new TeamInviteInput(otherInput.Email, Roles.Technician, [Permission.Operations], [main.BranchId],
            Name: otherInput.Name, Operation: Guid.NewGuid(), WorkshopEmployeeId: invitedEmployee);
        var activation = $"http://localhost/{slug}/ativar";
        await Assert.ThrowsAsync<AccessDenied>(() => team.InviteAsync(invite with { Branches = [main.BranchId, otherBranch.BranchId] }, activation, ct));
        await Assert.ThrowsAsync<InvalidData>(() => team.InviteAsync(invite with { Email = "outro@example.invalid" }, activation, ct));
        var invited = await team.InviteAsync(invite, activation, ct);
        Assert.Equal(invited, await team.InviteAsync(invite, activation, ct));
        Assert.True((await staff.ReadAsync(invitedEmployee, ct)).InvitationPending);
        await Assert.ThrowsAsync<InvalidData>(() => staff.SaveAsync(invitedEmployee, otherInput with { Version = 2, Active = false }, ct));
        var message = IdentityOutbox.Read(keys, Assert.Single(db.IdentityMails.Local).Payload);
        var code = message.Message.Split("codigo=")[1].Trim();
        Assert.Equal(otherInput.Email, message.Email);
        var identity = new Access();
        var acceptance = new AccessService(db, identity);
        await acceptance.ResolveAsync(issuer, stamp, otherInput.Name!, otherInput.Email!, false, null, null, ct);
        await acceptance.AcceptAsync(code, ct);

        admin = await SignIn(db, "admin", main.CompanyId, main.BranchId);
        staff = Roster(admin);
        team = Team(admin);
        var accepted = await staff.ReadAsync(invitedEmployee, ct);
        Assert.Equal(identity.User.Id, accepted.Account);
        Assert.Null((await team.MemberAsync(accepted.Membership!.Value, ct)).Login);
        Assert.False(accepted.InvitationPending);
        Assert.Contains(await team.AssigneesAsync(ct), account => account.Account == identity.User.Id && account.EmployeeId == invitedEmployee);
        var audit = new AccessService(db, admin);
        var clients = new CompanyService(db, admin, audit);
        var client = await clients.AddClientAsync(new("Cliente fictício " + stamp, null, "Rua de teste", "", ""), ct);
        var work = new WorkService(db, admin, audit, product);
        var order = await work.CreateAsync(new("Ordem fictícia para técnico convidado", client, identity.User.Id,
            ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(2)), ct);
        Assert.Equal(identity.User.Id, await db.Orders.AsNoTracking().Where(item => item.Id == order).Select(item => item.AssignedId).SingleAsync(ct));

        await staff.SaveAsync(employee, existingInput with { Version = row.Version, Active = false, Cpf = null, RemoveCpf = true, SetCommission = false }, ct);
        var archived = await staff.ReadAsync(employee, ct);
        Assert.False(archived.Active);
        Assert.Null(archived.CpfEnding);
        Assert.Equal(12.50m, archived.Commission);
        Assert.True((await team.MemberAsync(user.Id, ct)).Active);
        Assert.Equal(employee, Assert.Single((await staff.BrowseAsync(row.Code, null, "inativos", false, 1, ct)).Rows).Id);
        Assert.Equal(0, (await staff.BrowseAsync(row.Code, null, "ativos", false, 1, ct)).Total);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => staff.SaveAsync(employee, existingInput with { Version = row.Version }, ct));

        var permissionRow = await db.Memberships.SingleAsync(item => item.CompanyId == main.CompanyId
            && item.BranchId == main.BranchId && item.AccountId == admin.User.Id, ct);
        permissionRow.Permissions = permissionRow.Permissions.Where(permission => permission != Permission.Finance).ToArray();
        await db.SaveChangesAsync(ct);
        admin = await SignIn(db, "admin", main.CompanyId, main.BranchId);
        staff = Roster(admin);
        Assert.Null((await staff.ReadAsync(employee, ct)).Commission);
        await Assert.ThrowsAsync<AccessDenied>(() => staff.SaveAsync(employee, existingInput with { Version = archived.Version }, ct));
        Assert.True(await db.Audit.AsNoTracking().AnyAsync(item => item.EntityId == invitedEmployee
            && item.Action == WorkshopEmployee.AuditAction(slug, "vincular_convite") && item.ActorId == identity.User.Id
            && item.BranchId == main.BranchId, ct));

        var sibling = Roster(await SignIn(db, "admin", otherBranch.CompanyId, otherBranch.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => sibling.ReadAsync(employee, ct));
        var foreign = Roster(await SignIn(db, "admin", otherCompany.CompanyId, otherCompany.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => foreign.ReadAsync(employee, ct));
        var technician = await SignIn(db, "tecnico");
        await Assert.ThrowsAsync<AccessDenied>(() => Roster(technician).ReadAsync(employee, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => Team(technician).MembersAsync(null, null, null, null, 0, 25, ct, login));
        await transaction.RollbackAsync(ct);

        WorkshopEmployees Roster(Access actor) => new(db, actor, new(db, actor), keys, product);
        TeamAdministration Team(Access actor) => new(db, actor, new(db, actor), product, keys);
    }
}
