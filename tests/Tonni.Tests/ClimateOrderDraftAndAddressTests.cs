using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateOrderDraftIsPrivateVersionedAndConvertedOnlyWithTheOrder()
    {
        var product = Products.Find("climatizacao")!;
        var ct = CancellationToken.None;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var (work, intake, _, _) = ConfigureClimateOrderIntake(db, admin, product);
        var service = new ClimateOrderDrafts(db, admin, new(db, admin));
        var operation = Guid.NewGuid();
        var incomplete = new ClimateOrderDraftData(null, null, null, null, null, null, new()
        {
            Operation = operation, ItemsSubmitted = true,
            Items = [new() { Kind = "Manual", Description = "Linha iniciada" }],
            ServiceAddress = new("manual", Street: "Rua fictícia")
        });
        await service.SaveAsync(incomplete, ct);
        Assert.Contains((await service.ListAsync(1, ct)).Rows, row => row.Id == operation && row.Title == "");
        var read = await service.ReadAsync(operation, ct);
        Assert.Equal(1, read.Opening.DraftVersion);
        Assert.Null(read.Opening.Items[0].Quantity);
        Assert.Equal("Rua fictícia", read.Opening.ServiceAddress.Street);
        Assert.False(await db.ClimateOrderOpenings.AnyAsync(row => row.OperationId == operation, ct));

        var nonOwner = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var technicianService = new ClimateOrderDrafts(db, nonOwner, new(db, nonOwner));
        await Assert.ThrowsAsync<MissingRecord>(() => technicianService.ReadAsync(operation, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => technicianService.DiscardAsync(operation, 1, ct));
        Assert.DoesNotContain((await technicianService.ListAsync(1, ct)).Rows, row => row.Id == operation);

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var updated = read with { Title = "Rascunho fictício " + fixture.Unique, Client = fixture.Client,
            Opening = read.Opening with { Place = fixture.Place, Category = "Vistoria", Problem = "Verificar a instalação" } };
        await service.SaveAsync(updated, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveAsync(updated, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.DiscardAsync(operation, 1, ct));
        Assert.Equal(2, (await service.ReadAsync(operation, ct)).Opening.DraftVersion);

        var day = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(1);
        var order = new ClimateOrderIntakeInput(operation, updated.Title!, fixture.Client, technician.User.Id, day,
            fixture.Place, null, null, null, new("Vistoria", "Normal", "Verificar a instalação", null), DraftVersion: 1);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => intake.CreateAsync(order, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => intake.CreateAsync(order with { DraftVersion = null }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => intake.CreateAsync(order with { DraftVersion = 2, Place = Guid.NewGuid() }, ct));
        Assert.Equal(2, (await service.ReadAsync(operation, ct)).Opening.DraftVersion);
        var exact = order with { DraftVersion = 2 };
        var id = await intake.CreateAsync(exact, ct);
        Assert.Equal(id, await intake.CreateAsync(exact, ct));
        Assert.Equal(updated.Title, (await work.GetAsync(id, false, ct)).Order.Title);
        await Assert.ThrowsAsync<MissingRecord>(() => service.ReadAsync(operation, ct));
        Assert.Single(await db.ClimateOrderOpenings.Where(row => row.OperationId == operation).ToListAsync(ct));

        var discarded = incomplete with { Opening = incomplete.Opening with { Operation = Guid.NewGuid() } };
        await service.SaveAsync(discarded, ct);
        await service.DiscardAsync(discarded.Opening.Operation, 1, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => service.ReadAsync(discarded.Opening.Operation, ct));
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateOrderRetainsTheAddressUsedAtTheVisitAndRestrictsRegistrySelections()
    {
        var product = Products.Find("climatizacao")!;
        var ct = CancellationToken.None;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var admin = await SignIn(db, "admin");
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var (work, intake, _, _) = ConfigureClimateOrderIntake(db, admin, product);
        var audit = new AccessService(db, admin);
        var directory = new ClientDirectory(db, admin, audit);
        var address = new AddressInput(fixture.Client, "Portaria de visitas", "30123000", "Rua fictícia", "18", "Centro",
            "Belo Horizonte", "MG", Complement: "Bloco A");
        var registry = await directory.SaveAddressAsync(null, address, ct);
        var otherClient = await new CompanyService(db, admin, audit).AddClientAsync(new("Outro cliente " + fixture.Unique, null, "", "", ""), ct);
        var foreignAddress = await directory.SaveAddressAsync(null, address with { ClientId = otherClient }, ct);
        var options = await intake.AddressOptionsAsync(fixture.Client, fixture.Place, ct);
        Assert.Contains("Rua fictícia", options.Site);
        Assert.Equal(registry, Assert.Single(options.Addresses).Id);

        var day = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(1);
        var request = new ClimateOrderIntakeInput(Guid.NewGuid(), "Ordem de endereço " + fixture.Unique, fixture.Client, admin.User.Id, day,
            fixture.Place, null, null, null, new("Vistoria", "Normal", "Verificar instalação", null, ServiceAddress: new("cadastro", foreignAddress)));
        await Assert.ThrowsAsync<InvalidData>(() => intake.CreateAsync(request, ct));
        var choice = request.Fields with { ServiceAddress = new("cadastro", registry) };
        var id = await intake.CreateAsync(request with { Fields = choice }, ct);
        var initial = await work.GetAsync(id, false, ct);
        var captured = Assert.IsType<ClimateOrderAddress>(initial.ClimateOpening!.ServiceAddress);
        Assert.Contains("Bloco A", captured.Text);
        Assert.Contains("30123-000", captured.Text);
        Assert.StartsWith("https://www.google.com/maps/search/?api=1&query=", captured.MapUrl);

        await directory.SaveAddressAsync(registry, address with { Street = "Rua alterada no cadastro", Version = 1 }, ct);
        var edit = new EditWork(request.Title, fixture.Client, admin.User.Id, day, initial.Order.Version, ClimateFields: choice);
        await work.EditAsync(id, edit, ct);
        var current = await work.GetAsync(id, false, ct);
        Assert.Equal(captured, current.ClimateOpening!.ServiceAddress);
        await work.EditAsync(id, edit with { Version = current.Order.Version,
            ClimateFields = choice with { ServiceAddress = new("cadastro", registry, Refresh: true) } }, ct);
        current = await work.GetAsync(id, false, ct);
        Assert.Contains("Rua alterada no cadastro", current.ClimateOpening!.ServiceAddress!.Text);

        var manual = new ClimateOrderAddressInput("manual", PostalCode: "30123000", Street: "Avenida fictícia", Number: "33",
            Complement: "Galpão B", District: "Jardim", City: "Contagem", State: "mg");
        await Assert.ThrowsAsync<InvalidData>(() => work.EditAsync(id, edit with { Version = current.Order.Version,
            ClimateFields = choice with { ServiceAddress = manual with { PostalCode = "123" } } }, ct));
        await work.EditAsync(id, edit with { Version = current.Order.Version, ClimateFields = choice with { ServiceAddress = manual } }, ct);
        var revised = (await work.GetAsync(id, false, ct)).ClimateOpening!.ServiceAddress!;
        Assert.Equal("Avenida fictícia", revised.Street);
        Assert.Equal("MG", revised.State);

        var otherBranch = admin.Units.First(row => row.Administrator && row.BranchId != admin.BranchId);
        var outside = await SignIn(db, "admin", otherBranch.CompanyId, otherBranch.BranchId);
        var (outsideWork, outsideIntake, _, _) = ConfigureClimateOrderIntake(db, outside, product);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideIntake.AddressOptionsAsync(fixture.Client, fixture.Place, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsideWork.GetAsync(id, false, ct));
        await transaction.RollbackAsync(ct);
    }
}
