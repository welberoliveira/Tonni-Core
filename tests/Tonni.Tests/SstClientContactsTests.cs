using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstContactFiltersAndBulkArchiveRespectVersionsAndBranch()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var directory = For(admin);
        var client = (await directory.OptionsAsync(false, ct)).First().LocalId;
        var name = "Contato de teste " + Guid.NewGuid().ToString("N");
        var draft = new ContactInput(client, name, "Operações", null, "(31) 99123-4567", ClientDirectory.WhatsApp,
            ContactType: "Pessoa", Tags: "PCMSO, CIPA, pcmso", Favorite: true);
        await Assert.ThrowsAsync<InvalidData>(() => directory.SaveContactAsync(null, draft with { Phone = "12345678" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => directory.SaveContactAsync(null, draft with { ContactType = "Incorreto" }, ct));
        var first = await directory.SaveContactAsync(null, draft, ct);
        var second = await directory.SaveContactAsync(null, draft with { Tags = "CIPA ampliada", Favorite = false }, ct);
        var initial = await Get(first);
        Assert.NotNull(initial.RegisteredAt);
        Assert.Equal("PCMSO, CIPA", initial.Tags);
        Assert.Equal("5531991234567", ClientDirectory.WhatsAppPhone(initial.Phone));
        Assert.Equal(first, Assert.Single(await directory.ContactsAsync(client, name, false, 0, 25, new("Pessoa", "CIPA", true), ct)).Entry.Id);
        Assert.Equal(first, Assert.Single(await directory.ContactsAsync(client, name, false, 0, 25, new(null, "CIPA", false), ct)).Entry.Id);

        // Clients that send only the original fields retain the contact classification.
        var originalContract = new ContactInput(client, name, "Gestão", null, initial.Phone, initial.PreferredChannel, initial.Version);
        await directory.SaveContactAsync(first, originalContract, ct);
        var updated = await Get(first);
        Assert.Equal(initial.RegisteredAt, updated.RegisteredAt);
        Assert.Equal(initial.Tags, updated.Tags);
        Assert.True(updated.Favorite);

        var sibling = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Active);
        var other = For(await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
        var otherClient = (await other.OptionsAsync(false, ct)).First().LocalId;
        var outside = await other.SaveContactAsync(null, draft with { ClientId = otherClient }, ct);
        directory = For(await SignIn(db, "admin", admin.CompanyId, admin.BranchId));

        var secondVersion = (await Get(second)).Version;
        await Assert.ThrowsAsync<MissingRecord>(() => directory.ArchiveContactsAsync([new(first, updated.Version), new(outside, 1)], ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => directory.ArchiveContactsAsync([new(second, secondVersion), new(first, initial.Version)], ct));
        Assert.True((await Get(first)).Active);
        Assert.True((await Get(second)).Active);

        Assert.Equal(2, await directory.ArchiveContactsAsync([new(first, updated.Version), new(second, secondVersion)], ct));
        Assert.Equal(2, (await directory.ContactsAsync(client, name, true, 0, 25, new(null, null, false), ct)).Count);
        var archived = await Get(first);
        await directory.SetActiveAsync<ClientContact>(first, true, archived.Version, ct);
        Assert.Equal(first, Assert.Single(await directory.ContactsAsync(client, name, false, 0, 25, new(null, "CIPA", true), ct)).Entry.Id);
        var archiveEvents = await db.Audit.AsNoTracking().CountAsync(row => row.Action == "cliente.contato_arquivar"
            && (row.EntityId == first || row.EntityId == second), ct);
        Assert.Equal(2, archiveEvents);
        await transaction.RollbackAsync(ct);

        ClientDirectory For(Access access) => new(db, access, new AccessService(db, access));
        async Task<ClientContact> Get(Guid id) => (await directory.GetAsync<ClientContact>(id, ct)).Entry;
    }
}
