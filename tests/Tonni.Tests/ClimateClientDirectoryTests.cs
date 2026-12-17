using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimatePersonTypeIsCompanyWideButPhoneStaysInItsBranch()
    {
        await using var db = Open("climatizacao");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var clients = new CompanyService(db, admin, new(db, admin));
        var name = $"Pessoa fictícia {Guid.NewGuid():N}";
        var individual = new ClientInput(name, null, "", "", "", ClimateProfile: new("fisica", "(31) 3222-2001"));
        var invalidType = individual with { ClimateProfile = new("", null) };
        await Assert.ThrowsAsync<InvalidData>(() => clients.AddClientAsync(invalidType, ct));
        await Assert.ThrowsAsync<InvalidData>(() => clients.AddClientAsync(individual with { Document = "11111111000194" }, ct));
        var id = await clients.AddClientAsync(individual, ct);
        var original = await clients.ClientAsync(id, ct);
        var listing = Assert.Single((await clients.ClimateClientsAsync(new(name), ct)).Rows);
        Assert.Equal(("Pessoa física", "(31) 3222-2001"), (listing.Type, listing.Phone));

        var sibling = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId &&
            row.Active && row.Can(Permission.Clients));
        var other = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var otherClients = new CompanyService(db, other, new(db, other));
        await Assert.ThrowsAsync<MissingRecord>(() => otherClients.ClientAsync(id, ct));
        await Assert.ThrowsAsync<InvalidData>(() => otherClients.AddClientAsync(individual with { ClimateProfile = new("juridica") }, ct));
        var otherId = await otherClients.AddClientAsync(individual with { ClimateProfile = new("fisica", "(31) 3222-2002") }, ct);
        var otherRow = await otherClients.ClientAsync(otherId, ct);
        Assert.NotEqual(id, otherId);
        Assert.Equal(original.Id, otherRow.Id);
        Assert.Equal("(31) 3222-2002", otherRow.ClimateProfile!.Phone);

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await clients.EditClientAsync(id, individual with { ClimateProfile = new("juridica", "") }, original.Version, original.CompanyVersion, ct);
        var edited = await clients.ClientAsync(id, ct);
        Assert.Equal("juridica", edited.ClimateProfile!.PersonType);
        Assert.Null(edited.ClimateProfile.Phone);
        Assert.Equal(id, edited.LocalId);
        Assert.True(edited.CompanyVersion > original.CompanyVersion);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => clients.EditClientAsync(id, individual, original.Version, original.CompanyVersion, ct));
        await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        Assert.Equal(new("juridica", "(31) 3222-2002"), (await otherClients.ClientAsync(otherId, ct)).ClimateProfile);
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateClientCompletionUsesActiveLocalDataAndOneAddress()
    {
        await using var db = Open("climatizacao");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var clients = new CompanyService(db, admin, audit);
        var directory = new ClientDirectory(db, admin, audit);
        var name = "Ficha fictícia " + Guid.NewGuid().ToString("N");
        var input = new ClientInput(name, null, "Endereço antigo em texto livre", "", "");
        var id = await clients.AddClientAsync(input, ct);
        Assert.Equal(0, (await clients.ClientAsync(id, ct)).ClimateCompletion!.Filled);

        var contact = await directory.SaveContactAsync(null, new(id, "Contato fictício", null, "ficticio@example.invalid", "(31) 3222-2190", null), ct);
        var first = await directory.SaveAddressAsync(null, new(id, "A", null, "Rua fictícia", "123", null, null, null), ct);
        await directory.SaveAddressAsync(null, new(id, "B", "30000-000", null, null, null, "Belo Horizonte", "MG"), ct);
        var partial = (await clients.ClientAsync(id, ct)).ClimateCompletion!;
        Assert.Equal(4, partial.Filled);
        Assert.Equal(new[] { "CPF ou CNPJ", "CEP", "Cidade e UF" }, partial.Missing);

        var saved = await clients.ClientAsync(id, ct);
        var document = Random.Shared.NextInt64(10_000_000_000, 99_999_999_999).ToString(CultureInfo.InvariantCulture);
        await clients.EditClientAsync(id, input with { Document = document }, saved.Version, saved.CompanyVersion, ct);
        await directory.SaveAddressAsync(first, new(id, "A", "30000-000", "Rua fictícia", "123", null, "Belo Horizonte", "MG", Version: 1), ct);
        var complete = Assert.Single((await clients.ClimateClientsAsync(new(name), ct)).Rows).Client.ClimateCompletion!;
        Assert.Equal((7, 7), (complete.Filled, complete.Total));
        Assert.Empty(complete.Missing);

        await directory.SetActiveAsync<ClientContact>(contact, false, 1, ct);
        var afterArchive = (await clients.ClientAsync(id, ct)).ClimateCompletion!;
        Assert.Equal(new[] { "Telefone", "E-mail" }, afterArchive.Missing);

        var sibling = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId
            && row.Active && row.Can(Permission.Clients));
        var outside = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var other = new CompanyService(db, outside, new(db, outside));
        await Assert.ThrowsAsync<MissingRecord>(() => other.ClientAsync(id, ct));
        var localId = await other.AddClientAsync(input with { Document = document }, ct);
        Assert.NotEqual(id, localId);
        Assert.Equal(1, (await other.ClientAsync(localId, ct)).ClimateCompletion!.Filled);
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateClientDirectoryPreservesFiltersAndRejectsAnInconsistentBatch()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var service = new CompanyService(db, admin, audit);
        var entries = new ClientDirectory(db, admin, audit);
        var assets = new ClimateAssets(db, admin, audit, product);
        var search = $"Carteira fictícia {Guid.NewGuid():N}";
        var document = Random.Shared.NextInt64(10_000_000_000, 99_999_999_999).ToString(CultureInfo.InvariantCulture);
        var formatted = $"{document[..3]}.{document[3..6]}.{document[6..9]}-{document[9..]}";
        var ids = new List<Guid>();
        for (var number = 1; number <= 11; number++)
            ids.Add(await service.AddClientAsync(new($"{search} {number:D2}", number == 1 ? document : null, "Rua fictícia", "", ""), ct));

        await entries.SaveAddressAsync(null, new(ids[0], "Endereço fictício", null, "Rua fictícia", "32", "Centro", "Belo Horizonte", "MG"), ct);
        await entries.SaveContactAsync(null, new(ids[0], "Contato fictício", null, "contato@example.invalid", "(31) 3222-0000", null), ct);
        var site = await assets.SaveAsync("locais", null, new()
        {
            ParentId = ids[0], Name = "Local fictício", Address = "Rua fictícia", City = "Contagem", State = "MG"
        }, ct);

        var now = DateTimeOffset.UtcNow;
        db.ClimateCustomerAccesses.Add(new ClimateCustomerAccess
        {
            Id = Guid.NewGuid(), CompanyId = admin.CompanyId, BranchId = admin.BranchId, ClientUnitId = ids[0],
            Name = "Responsável fictício", Email = "responsavel@example.invalid", InvitedAt = now, InviteExpires = now.AddDays(7), ActivatedAt = now
        });
        await db.SaveChangesAsync(ct);
        var first = await service.ClimateClientsAsync(new(search, "todos", 1, 10), ct);
        var ownAccess = await service.ClimateClientsAsync(new(search, "todos", 1, 10, true), ct);
        Assert.Equal((11, 1), (ownAccess.AllClients, ownAccess.WithPortalAccess));
        Assert.Equal(ids[0], Assert.Single(ownAccess.Rows).Client.LocalId);
        Assert.Equal((11, 11, 0, 2), (first.Total, first.Active, first.Inactive, first.Pages));
        var row = first.Rows[0];
        Assert.Equal(ids[0], row.Client.LocalId);
        Assert.Equal(("Pessoa física", "Belo Horizonte/MG · Contagem/MG", "(31) 3222-0000"), (row.Type, row.City, row.Phone));
        Assert.Equal(ids[10], Assert.Single((await service.ClimateClientsAsync(new(search, "ativos", 2, 10), ct)).Rows).Client.LocalId);
        Assert.Equal(ids[0], Assert.Single((await service.ClimateClientsAsync(new(formatted), ct)).Rows).Client.LocalId);
        await Assert.ThrowsAsync<InvalidData>(() => service.ClimateClientsAsync(new(search, "todos", 1, 17), ct));

        var eligible = first.Rows[1].Client;
        var another = first.Rows[2].Client;
        ClimateClientStatusTarget Target(ClientRow client) => new(client.LocalId, client.Version);
        await Assert.ThrowsAsync<InvalidData>(() => service.SetClimateClientStatusesAsync(new(false, [Target(eligible), Target(row.Client)]), ct));
        Assert.True((await service.ClientAsync(eligible.LocalId, ct)).Active);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SetClimateClientStatusesAsync(new(false,
            [Target(eligible), new(another.LocalId, another.Version + 1)]), ct));
        Assert.True((await service.ClientAsync(eligible.LocalId, ct)).Active);
        Assert.Equal(2, await service.SetClimateClientStatusesAsync(new(false, [Target(eligible), Target(another)]), ct));
        var inactive = await service.ClimateClientsAsync(new(search, "inativos", 5, 10), ct);
        Assert.Equal((11, 9, 2, 1), (inactive.Total, inactive.Active, inactive.Inactive, inactive.Filter.Page));
        Assert.Equal(new[] { eligible.LocalId, another.LocalId }, inactive.Rows.Select(item => item.Client.LocalId));
        Assert.Equal(2, await service.SetClimateClientStatusesAsync(new(true, inactive.Rows.Select(item => Target(item.Client)).ToArray()), ct));
        Assert.Empty((await service.ClimateClientsAsync(new(search, "inativos"), ct)).Rows);
        Assert.True((await assets.GetAsync("locais", site, ct)).Active);

        var elsewhere = admin.Units.First(unit => unit.BranchId != admin.BranchId && unit.Active && unit.Can(Permission.Clients));
        var outside = await SignIn(db, "admin", elsewhere.CompanyId, elsewhere.BranchId);
        var restricted = new CompanyService(db, outside, new(db, outside));
        Assert.Empty((await restricted.ClimateClientsAsync(new(search, "todos"), ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => restricted.SetClimateClientStatusesAsync(new(false, [Target(row.Client)]), ct));
        await transaction.RollbackAsync(ct);
    }
}
