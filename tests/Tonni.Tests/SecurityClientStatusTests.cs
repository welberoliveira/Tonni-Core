using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityClientStatusIsBranchScopedAndPreservesOrders()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var audit = new AccessService(db, matrix);
        var clients = new CompanyService(db, matrix, audit);
        var work = new WorkService(db, matrix, audit, product);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var input = new ClientInput("Cliente fictício " + stamp, null, "Rua fictícia", "", "", Active: false);

        var id = await clients.AddClientAsync(input, ct);
        var archived = await clients.SecurityClientAsync(id, ct);
        Assert.False(archived.Active);
        Assert.Equal(id, await clients.AddClientAsync(input, ct));
        Assert.Empty(await clients.SecurityClientsAsync(new(Name: input.Name), 0, 10, ct));
        Assert.Equal(id, Assert.Single(await clients.SecurityClientsAsync(new(Name: input.Name, Archived: true), 0, 10, ct)).LocalId);
        Assert.DoesNotContain(await clients.OperationClientsAsync(ct), row => row.LocalId == id);
        await Assert.ThrowsAsync<InvalidData>(() => clients.AddClientAsync(input with { Active = true }, ct));
        var inactive = await clients.SecurityClientAsync(id, ct);
        await Assert.ThrowsAsync<InvalidData>(() => clients.EditClientAsync(id, input with { Active = null }, inactive.Version, inactive.CompanyVersion, ct));
        var newOrder = new NewWork("Ordem fictícia " + stamp, id, null, SecurityScheduling.LocalDate(DateTimeOffset.UtcNow).AddDays(1));
        Assert.Equal("Escolha um cliente ativo nesta filial.", (await Assert.ThrowsAsync<InvalidData>(() => work.CreateAsync(newOrder, ct))).Message);

        var otherBranch = await clients.AddBranchAsync("Filial fictícia " + stamp, "Contagem", ct);
        var otherAccess = await SignIn(db, "admin", matrix.CompanyId, otherBranch);
        var otherClients = new CompanyService(db, otherAccess, new(db, otherAccess));
        var otherId = await otherClients.AddClientAsync(input with { Active = null }, ct);
        var otherRow = await otherClients.SecurityClientAsync(otherId, ct);
        Assert.Equal(archived.Id, otherRow.Id);
        Assert.True(otherRow.Active);
        await Assert.ThrowsAsync<MissingRecord>(() => otherClients.EditClientAsync(id, input, inactive.Version, inactive.CompanyVersion, ct));

        await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        await clients.EditClientAsync(id, input with { Active = true, Contact = "Contato fictício" }, inactive.Version, inactive.CompanyVersion, ct);
        var activated = await clients.SecurityClientAsync(id, ct);
        Assert.True(activated.Active);
        Assert.Equal("Contato fictício", activated.Contact);
        Assert.Equal(inactive.CompanyVersion, activated.CompanyVersion);
        Assert.Contains(await clients.OperationClientsAsync(ct), row => row.LocalId == id);
        var orderId = await work.CreateAsync(newOrder, ct);

        await Assert.ThrowsAsync<ConcurrentEdit>(() => clients.EditClientAsync(id, input, inactive.Version, inactive.CompanyVersion, ct));
        await Assert.ThrowsAsync<InvalidData>(() => clients.AddClientAsync(input, ct));
        await clients.EditClientAsync(id, input, activated.Version, activated.CompanyVersion, ct);
        var order = await work.GetAsync(orderId, false, ct);
        await work.EditAsync(orderId, new("Assunto atualizado", id, null, newOrder.Due, order.Order.Version), ct);
        var updated = await work.GetAsync(orderId, false, ct);
        Assert.Equal(id, updated.Order.ClientUnitId);
        Assert.Equal("Assunto atualizado", updated.Order.Title);
        await Assert.ThrowsAsync<InvalidData>(() => work.CreateAsync(newOrder, ct));

        Assert.Equal(2, await db.Audit.CountAsync(row => row.BranchId == matrix.BranchId && row.EntityId == archived.Id && row.Action == "cliente.arquivar", ct));
        Assert.Equal(1, await db.Audit.CountAsync(row => row.BranchId == matrix.BranchId && row.EntityId == archived.Id && row.Action == "cliente.restaurar", ct));
        await SignIn(db, "admin", matrix.CompanyId, otherBranch);
        Assert.True((await otherClients.SecurityClientAsync(otherId, ct)).Active);
        await transaction.RollbackAsync(ct);
    }
}
