using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateLocationRegistersStructuredAddressAndStatusInTheSameRecord()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var assets = new ClimateAssets(db, admin, audit, product);
        var clients = new CompanyService(db, admin, audit);
        var key = Guid.NewGuid().ToString("N")[..10];
        var client = await clients.AddClientAsync(new("Cliente fictício " + key, null, "", "", ""), ct);
        var input = new ClimateInput
        {
            ParentId = client, Name = "Ponto fictício " + key, City = "Belo Horizonte", State = "mg",
            Address = "Referência de teste", Notes = "Usar a entrada lateral", Active = false,
            Place = new() { PostalCode = "30110027", Street = "Rua fictícia", Number = "22", Complement = "Sala 1", District = "Centro",
                Phone = "(31) 3222-1111", Observation = "Interfone da portaria", PreventiveMode = ClimatePreventiveModes.PerEquipment }
        };
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync("locais", null, input with { Place = input.Place with { PostalCode = "302" } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync("locais", null, input with { Place = input.Place with { PreventiveMode = "outra" } }, ct));
        var id = await assets.SaveAsync("locais", null, input, ct);
        var record = await assets.GetAsync("locais", id, ct);
        Assert.False(record.Active);
        Assert.Equal("Rua fictícia, 22, Sala 1, Centro, Belo Horizonte, MG, 30110-027", record.Form.Address);
        Assert.Equal(input.Place with { PostalCode = "30110-027" }, record.Form.Place);
        Assert.Equal(id, Assert.Single((await assets.LocationPageAsync("Sala 1", client, "Inativos", 25, 1, ct)).Rows).Id);

        await assets.SaveAsync("locais", id, record.Form with { Active = true, Place = record.Form.Place! with { Number = "25" } }, ct);
        var restored = await assets.GetAsync("locais", id, ct);
        Assert.True(restored.Active);
        Assert.Equal("25", restored.Form.Place!.Number);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => assets.SaveAsync("locais", id, record.Form, ct));
        await assets.SaveAsync("ambientes", null, new() { ParentId = id, Name = "Ambiente ativo", Kind = "Loja" }, ct);
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync("locais", id, restored.Form with { Active = false }, ct));
        Assert.True((await assets.GetAsync("locais", id, ct)).Active);
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateLocationDirectoryFiltersAndPagesWithinTheBranch()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var assets = new ClimateAssets(db, admin, audit, product);
        var clients = new CompanyService(db, admin, audit);
        var key = Guid.NewGuid().ToString("N")[..10];
        var client = await clients.AddClientAsync(new("Cliente da carteira " + key, null, "Rua de teste, 1", "", ""), ct);
        var secondClient = await clients.AddClientAsync(new("Outro cliente " + key, null, "Rua de teste, 2", "", ""), ct);

        var ids = new List<Guid>();
        for (var i = 0; i < 12; i++)
        {
            ids.Add(await assets.SaveAsync("locais", null, new()
            {
                ParentId = client, Name = $"Local {i:00} {key}", Address = "Rua de teste, 1",
                City = i == 1 ? "  Belo Horizonte  " : null, State = i == 1 ? "mg" : null
            }, ct));
        }
        await assets.SaveAsync("locais", null, new() { ParentId = secondClient, Name = "Local de outro cliente " + key,
            Address = "Rua de teste, 2" }, ct);
        await assets.SetActiveAsync("locais", ids[11], false, 1, ct);

        var first = await assets.LocationPageAsync(key, client, "Todos", 10, 1, ct);
        Assert.Equal(11, first.Active);
        Assert.Equal(1, first.Inactive);
        Assert.Equal(2, first.Pages);
        Assert.Equal(ids.Take(10), first.Rows.Select(row => row.Id));
        var last = await assets.LocationPageAsync(key, client, "Todos", 10, 700, ct);
        Assert.Equal(2, last.Index);
        Assert.Equal(ids.Skip(10), last.Rows.Select(row => row.Id));
        Assert.Equal(ids[11], Assert.Single((await assets.LocationPageAsync(key, client, "Inativos", 10, 1, ct)).Rows).Id);
        Assert.Equal(ids[11], Assert.Single(await assets.ListAsync("locais", key, true, client, 1, ct)).Id);
        Assert.Empty(await assets.ListAsync("locais", key, false, client, 100, ct));
        Assert.Contains(await assets.LocationClientsAsync(ct), option => option.Id == client);

        var address = Assert.Single((await assets.LocationPageAsync("Belo Horizonte", client, "Ativos", null, 1, ct)).Rows);
        Assert.Equal(ids[1], address.Id);
        Assert.Equal("Belo Horizonte", address.Form.City);
        Assert.Equal("MG", address.Form.State);
        Assert.Null((await assets.GetAsync("locais", ids[0], ct)).Form.City);
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync("locais", address.Id, address.Form with { State = "ZZ" }, ct));
        await assets.SaveAsync("locais", address.Id, address.Form with { Name = "Local atualizado " + key, City = null, State = null }, ct);
        var edited = await assets.GetAsync("locais", address.Id, ct);
        Assert.Equal("MG", edited.Form.State);
        await assets.SaveAsync("locais", edited.Id, edited.Form with { City = "", State = "" }, ct);
        Assert.Null((await assets.GetAsync("locais", edited.Id, ct)).Form.State);
        await Assert.ThrowsAsync<InvalidData>(() => assets.LocationPageAsync(key, client, "Todos", 15, 1, ct));

        var otherUnit = await db.Memberships.AsNoTracking().FirstAsync(row => row.AccountId == admin.User.Id
            && row.BranchId != admin.BranchId && row.Active, ct);
        var other = await SignIn(db, "admin", otherUnit.CompanyId, otherUnit.BranchId);
        var restricted = new ClimateAssets(db, other, new(db, other), product);
        var outside = await restricted.LocationPageAsync(key, client, "Todos", 10, 1, ct);
        Assert.Equal(0, outside.Active + outside.Inactive);
        Assert.Empty(outside.Rows);
        Assert.DoesNotContain(await restricted.LocationClientsAsync(ct), option => option.Id == client);
        await Assert.ThrowsAsync<MissingRecord>(() => restricted.GetAsync("locais", ids[1], ct));
        await tx.RollbackAsync(ct);
    }
}
