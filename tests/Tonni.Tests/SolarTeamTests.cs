using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [SolarCompanyExportFact]
    public async Task SolarTeamTransfersProtectedProfileAndKeepsAccessAndEditsScopedToTheBranch()
    {
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        var product = Products.Find("energia-solar")!;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, product);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var administrator = (await SignIn(db, "admin")).User.Id;
        var technician = (await SignIn(db, "tecnico")).User;
        var company = new Company { Name = "Equipe Solar fictícia" };
        var independent = new Company { Name = "Outra empresa Solar fictícia" };
        var matrix = new Branch { CompanyId = company.Id, Name = "Matriz de teste", Headquarters = true };
        var branch = new Branch { CompanyId = company.Id, Name = "Filial de teste" };
        var outside = new Branch { CompanyId = independent.Id, Name = "Matriz de outra empresa", Headquarters = true };
        db.AddRange(company, independent, matrix, branch, outside);
        db.Memberships.AddRange(new[] { matrix, branch, outside }.Select(unit => new Membership
        {
            CompanyId = unit.CompanyId, BranchId = unit.Id, AccountId = administrator, Role = Roles.Administrator, Permissions = Permission.Standard
        }));
        await db.SaveChangesAsync(ct);
        var protection = new EphemeralDataProtectionProvider();
        var files = new FileVerification(null, 3310, false);
        using var bitmap = new SKBitmap(12, 12);
        bitmap.Erase(new SKColor(26, 65, 126));
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 90);
        var photo = new SolarTeamPhoto("foto-ficticia.png", Convert.ToBase64String(png.ToArray()));

        var admin = await SignIn(db, "admin", company.Id, matrix.Id);
        var service = Service(admin);
        var order = Guid.NewGuid();
        var invite = new TeamInviteInput(technician.Email, Roles.Technician, [Permission.Operations], [matrix.Id, branch.Id],
            "Profissional fictício de Energia Solar", Operation: order);
        var profile = new SolarTeamProfile("Engenharia de instalações", "111.444.777-35", new(1990, 10, 21),
            "(31) 3333-0100", "(31) 99999-0100", "Perfil profissional fictício.", true, "MG-123456", "MG",
            new("30120-010", "Rua Fictícia Protótipo", "12", "Andar de testes", "Centro", "Belo Horizonte", "MG"));
        const string inviteUrl = "http://localhost/energia-solar/ativar";
        var form = new SolarTeamCreate(invite, profile, false, photo);
        await Assert.ThrowsAsync<InvalidData>(() => service.InviteSolarAsync(form with { Profile = profile with { Crea = null } }, inviteUrl, null, files, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => service.InviteSolarAsync(form with { Invite = invite with { Branches = [outside.Id] } }, inviteUrl, null, files, ct));
        var created = await service.InviteSolarAsync(form, inviteUrl, null, files, ct);
        Assert.Equal(order, created);
        Assert.Equal(created, await service.InviteSolarAsync(form, inviteUrl, null, files, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.InviteSolarAsync(form with { Active = true }, inviteUrl, null, files, ct));

        var pending = await db.Invitations.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.Id == order, ct);
        Assert.Equal(false, pending.SolarTeamStartsActive);
        Assert.DoesNotContain("11144477735", pending.SolarTeamProfile);
        Assert.DoesNotContain("Rua Fictícia Protótipo", pending.SolarTeamProfile);
        Assert.NotNull(pending.SolarTeamAvatar);
        Assert.False(pending.SolarTeamAvatar.AsSpan().StartsWith(png.ToArray()));
        var queued = await db.IdentityMails.AsNoTracking().SingleAsync(item => item.CompanyId == company.Id, ct);
        var mail = IdentityOutbox.Read(protection, queued.Payload);
        Assert.DoesNotContain("111.444.777-35", mail.Message);
        Assert.DoesNotContain("Rua Fictícia Protótipo", mail.Message);
        var code = mail.Message.Split("codigo=")[1].Split('\n')[0];

        var person = await SignIn(db, "tecnico");
        await new AccessService(db, person).AcceptAsync(code, ct);
        var links = await db.Memberships.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == company.Id && row.AccountId == person.User.Id).ToArrayAsync(ct);
        Assert.Equal(2, links.Length);
        Assert.All(links, row => Assert.False(row.Active));
        var inactive = await SignIn(db, "tecnico", company.Id, matrix.Id);
        Assert.Null(inactive.Current);
        var first = links.Single(row => row.BranchId == matrix.Id);
        var second = links.Single(row => row.BranchId == branch.Id);
        admin = await SignIn(db, "admin", company.Id, matrix.Id);
        service = Service(admin);
        var member = await service.SolarMemberAsync(first.Id, ct);
        Assert.Equal("7735", member.CpfEnding);
        Assert.Null(member.Profile.Cpf);
        Assert.Equal("30120010", member.Profile.Address?.PostalCode);
        Assert.True(member.Profile.Engineer);
        Assert.Equal("MG-123456", member.Profile.Crea);
        Assert.Equal("Profissional fictício de Energia Solar", member.Member.Name);
        Assert.True(member.HasAvatar);
        Assert.Equal(0xff, (await service.SolarAvatarAsync(first.Id, ct))[0]);

        var change = new SolarTeamChange("Nome na matriz fictícia", new(Roles.Technician, [Permission.Operations], true, member.Member.Version, null),
            member.Profile with { JobTitle = "Operação da matriz" }, RemovePhoto: true);
        await service.UpdateSolarMemberAsync(first.Id, change, null, files, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.UpdateSolarMemberAsync(first.Id, change, null, files, ct));
        var updated = await service.SolarMemberAsync(first.Id, ct);
        Assert.True(updated.Member.Active);
        Assert.Equal("Nome na matriz fictícia", updated.Member.Name);
        Assert.Equal("7735", updated.CpfEnding);
        Assert.False(updated.HasAvatar);
        var sibling = await service.SolarMemberAsync(second.Id, ct);
        Assert.Equal("Engenharia de instalações", sibling.Profile.JobTitle);
        Assert.True(sibling.HasAvatar);
        Assert.False(sibling.Member.Active);

        var other = await SignIn(db, "admin", independent.Id, outside.Id);
        await Assert.ThrowsAsync<MissingRecord>(() => Service(other).SolarMemberAsync(first.Id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => Service(other).SolarAvatarAsync(second.Id, ct));
        var activePerson = await SignIn(db, "tecnico", company.Id, matrix.Id);
        Assert.Equal(matrix.Id, activePerson.Current?.BranchId);
        await Assert.ThrowsAsync<AccessDenied>(() => Service(activePerson).SolarMemberAsync(first.Id, ct));
        await transaction.RollbackAsync(ct);
        TeamAdministration Service(Access access) => new(db, access, new(db, access), product, protection);
    }
}
