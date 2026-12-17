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
    public async Task ThirdPartyGrantLimitsWorkersDocumentsAndExistingSessions()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var admin = await SignIn(db, "admin");
        var tracker = new AccessService(db, admin);
        var hierarchy = new SstStructure(db, admin, tracker, product);
        var employerService = new CompanyService(db, admin, tracker);
        var team = new TeamAdministration(db, admin, tracker, product, new EphemeralDataProtectionProvider());
        var objectStore = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await Employer("Empregador A");
        var otherEmployer = await Employer("Empregador B");
        var party = await Party(employer, "Prestador de teste");
        var otherParty = await Party(otherEmployer, "Prestador alternativo");
        var site = await Site(employer, "Oficina");
        var otherSite = await Site(otherEmployer, "Garagem");
        var role = await Role(site);
        var otherRole = await Role(otherSite);
        var first = await AddPerson("a", party);
        var colleague = await AddPerson("b", party);
        var other = await AddPerson("c", otherParty);
        var members = await db.Memberships.Where(row => row.AccountId == first || row.AccountId == colleague || row.AccountId == other)
            .ToDictionaryAsync(row => row.AccountId, ct);
        Assert.All(members.Values, member => Assert.Empty(member.Permissions));
        Assert.All(members.Values, member => Assert.Equal(Roles.Technician, member.Role));

        var author = await AccessFor(first);
        Assert.Equal(party, author.Unit.ThirdPartyId);
        Assert.False(author.Unit.Can(Permission.Operations));
        Assert.False(author.Unit.Administrator);
        var portal = Portal(author);
        var scope = await portal.CompanyAsync(ct);
        Assert.Equal(party, scope.Id);
        Assert.Contains("Programa", portal.Categories);
        Assert.DoesNotContain(SstArchive.Health, portal.Categories);
        Assert.Equal(site, Assert.Single((await portal.OptionsAsync(ct)).Sites).Id);
        await Assert.ThrowsAsync<AccessDenied>(() => new SstStructure(db, author, new(db, author), product)
            .ListAsync(SstStructure.Workers, null, null, false, 1, ct));
        await Assert.ThrowsAsync<InvalidData>(() => portal.SaveWorkerAsync(null, new(otherSite, otherRole, "Fora do recorte", "XX" + stamp, null), ct));
        var worker = await portal.SaveWorkerAsync(null, new(site, role, "Trabalhador próprio", "AA" + stamp, null), ct);
        var record = await portal.WorkerAsync(worker, ct);
        await portal.SaveWorkerAsync(worker, record.Input with { Name = "Trabalhador atualizado" }, ct);
        var colleaguePortal = Portal(await AccessFor(colleague));
        Assert.Empty((await colleaguePortal.WorkersAsync(null, 1, ct)).Workers);
        await Assert.ThrowsAsync<MissingRecord>(() => colleaguePortal.WorkerAsync(worker, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => colleaguePortal.SaveWorkerAsync(worker, record.Input, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => colleaguePortal.DocumentsAsync(worker, 1, ct));
        var outsiderPortal = Portal(await AccessFor(other));

        var payload = PdfReport.Create("Documento fictício", ["Acesso delegado por prestador"]);
        var workerDocument = await portal.SaveDocumentAsync(null, new(Guid.NewGuid(), worker, "Anexo do trabalhador", "Segurança", null, null), Upload(), ct);
        var partyDocument = await portal.SaveDocumentAsync(null, new(Guid.NewGuid(), null, "Anexo da prestadora", "Licenças", null, null), Upload(), ct);
        Assert.Equal(workerDocument, Assert.Single((await portal.DocumentsAsync(worker, 1, ct)).Rows).Id);
        Assert.Equal(partyDocument, Assert.Single((await colleaguePortal.DocumentsAsync(null, 1, ct)).Rows).Id);
        Assert.Equal(payload, (await colleaguePortal.FileAsync(partyDocument, 1, false, ct)).Bytes);
        await Assert.ThrowsAsync<AccessDenied>(() => colleaguePortal.SaveDocumentAsync(partyDocument,
            new(Guid.NewGuid(), null, "Revisão indevida", "Licenças", null, null, 1), Upload(), ct));
        await Assert.ThrowsAsync<MissingRecord>(() => colleaguePortal.FileAsync(workerDocument, 1, false, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderPortal.FileAsync(partyDocument, 1, false, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => Archive(author).FileAsync(partyDocument, 1, false, ct));

        var sibling = team.Units().First(unit => unit.Id != admin.BranchId);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var inviteInput = new TeamInviteInput(stamp + "@tonni.test", Roles.Administrator, [Permission.Finance], [admin.BranchId],
            "Convite fictício", Operation: Guid.NewGuid(), ThirdPartyId: party);
        await Assert.ThrowsAsync<InvalidData>(() => team.InviteAsync(inviteInput with { Branches = [admin.BranchId, sibling.Id] },
            "http://localhost/sst/ativar", ct));
        var inviteId = await team.InviteAsync(inviteInput, "http://localhost/sst/ativar", ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => team.InviteAsync(inviteInput with { ThirdPartyId = otherParty }, "http://localhost/sst/ativar", ct));
        var invite = await db.Invitations.AsNoTracking().SingleAsync(row => row.Id == inviteId, ct);
        Assert.Equal((party, Roles.Technician), (invite.ThirdPartyId!.Value, invite.Role));
        Assert.Empty(invite.Permissions);
        await team.UpdateMemberAsync(members[first].Id, new(Roles.Technician, [Permission.Operations], false, members[first].Version, null), ct);
        await Assert.ThrowsAsync<AccessDenied>(() => portal.CompanyAsync(ct));
        var resolved = await AccessFor(first);
        Assert.Null(resolved.Current);
        Assert.Empty(resolved.Units);
        await transaction.RollbackAsync(ct);

        Upload Upload() => new("anexo.pdf", new MemoryStream(payload), payload.Length);
        SstArchive Archive(Access actor) => new(db, actor, new(db, actor), new(db, actor, new(db, actor), product), objectStore, verifier);
        SstThirdPartyPortal Portal(Access actor) => new(db, actor, new(db, actor), new(db, actor, new(db, actor), product), Archive(actor));
        Task<Guid> Employer(string name) => employerService.AddClientAsync(new(name + " " + stamp, null, "Rua fictícia", "", ""), ct);
        Task<Guid> Party(Guid parent, string name) => hierarchy.SaveAsync(SstStructure.ThirdParties, null,
            new() { Parent = parent, Name = name + " " + stamp, TaxId = "12.ABC.346/0001-68" }, ct);
        Task<Guid> Site(Guid parent, string name) => hierarchy.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = parent, Name = name, Responsible = "Teste" }, ct);
        Task<Guid> Role(Guid parent) => hierarchy.SaveAsync(SstStructure.Roles, null, new() { Parent = parent, Sector = "Operação", Name = "Operador" }, ct);
        async Task<Guid> AddPerson(string suffix, Guid contractor)
        {
            var person = new Account { Issuer = "tonni-local:sst", Subject = "portal-" + stamp + suffix, Name = "Operador fictício " + suffix };
            var membership = new Membership { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = person.Id,
                Role = Roles.Technician, Permissions = [Permission.Operations, Permission.Reports] };
            db.AddRange(person, membership, new Credential { AccountId = person.Id, Login = person.Subject, PasswordHash = IdentitySecurity.HashPassword("SenhaFicticia" + stamp) });
            await db.SaveChangesAsync(ct);
            await team.UpdateMemberAsync(membership.Id, new(Roles.Administrator, [Permission.Finance], true, 1, null, contractor), ct);
            return person.Id;
        }
        async Task<Access> AccessFor(Guid account)
        {
            var actor = new Access();
            await new AccessService(db, actor).ResolveLocalAsync(account, true, admin.CompanyId, admin.BranchId, ct);
            return actor;
        }
    }
}
