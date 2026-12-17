using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalLocationsScopeMovementChoicesAndKeepTheCapturedAddressesInDocuments()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var company = new CompanyService(db, admin, audit);
        var locations = new RentalLocations(db, admin, audit, product);
        var pricing = new RentalPricing(db, admin, audit, product);
        var bookings = new RentalBookings(db, admin, audit, product, work, company, new(db, admin, audit, work, company, pricing), pricing);
        var catalog = new CatalogService(db, admin, audit, product);
        await work.ConfigureAsync(new([], product.CaseName), ct);

        var marker = Guid.NewGuid().ToString("N")[..8];
        var shop = new RentalLocationInput("Loja " + marker, "Rua Teste, 10", true, false, Operation: Guid.NewGuid());
        var depot = new RentalLocationInput("Galpão " + marker, "Rua Teste, 20", false, true, Operation: Guid.NewGuid());
        await Assert.ThrowsAsync<InvalidData>(() => locations.SaveAsync(null, shop with { Pickup = false }, ct));
        var pickup = await locations.SaveAsync(null, shop, ct);
        Assert.Equal(pickup, await locations.SaveAsync(null, shop, ct));
        await Assert.ThrowsAsync<InvalidData>(() => locations.SaveAsync(null, shop with { Operation = Guid.NewGuid() }, ct));
        var returns = await locations.SaveAsync(null, depot, ct);
        Assert.True((await locations.ListAsync(marker, false, 1, 1, ct)).HasNext);

        var otherBranch = await company.AddBranchAsync("Filial " + marker, "Belo Horizonte", ct);
        var outside = await SignIn(db, "admin", admin.CompanyId, otherBranch);
        var otherLocations = new RentalLocations(db, outside, new(db, outside), product);
        await Assert.ThrowsAsync<MissingRecord>(() => otherLocations.ReadAsync(pickup, ct));
        var foreign = await otherLocations.SaveAsync(null, shop with { Operation = Guid.NewGuid() }, ct);
        var technician = await SignIn(db, "tecnico");
        await Assert.ThrowsAsync<AccessDenied>(() => new RentalLocations(db, technician, new(db, technician), product).ListAsync(marker, false, 1, 20, ct));
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);

        var day = RentalAvailability.Today;
        var client = (await company.OperationClientsAsync(ct)).First().LocalId;
        var code = "GAL-" + marker.ToUpperInvariant();
        var asset = await catalog.CreateAsync(new(code, "Equipamento fictício", "", null, null), ct);
        var booking = await bookings.SaveAsync(null, new(Guid.NewGuid(), client, null, [asset], day, day.AddDays(4), null, "100"), ct);
        var order = (await bookings.ConfirmAsync(booking, 1, ct)).Order;
        var lease = await work.GetAsync(order, false, ct);
        await work.EditAsync(order, new(lease.Order.Title, client, admin.User.Id, day.AddDays(4), lease.Order.Version), ct);
        lease = await work.GetAsync(order, false, ct);
        await work.AdvanceAsync(order, new(Guid.NewGuid(), lease.Order.Version, "contratos", Values(product.Slug, lease.Next!)), false, ct);
        var outgoing = await work.GetAsync(order, false, ct);
        var place = Assert.Single(outgoing.RentalLocations!, option => option.Id == pickup);
        Assert.DoesNotContain(outgoing.RentalLocations!, option => option.Id == returns || option.Id == foreign);
        var field = Assert.Single(await work.FieldQueueAsync(ct), row => row.Order.Id == order);
        Assert.Contains(field.RentalLocations!, option => option.Choice == place.Choice);

        var pickupData = new Dictionary<string, string?> { ["data"] = day.ToString("yyyy-MM-dd"), ["recebedor"] = "Pessoa fictícia" };
        await Assert.ThrowsAsync<InvalidData>(() => work.PreviewRentalHandoffAsync(order, outgoing.Order.Version,
            new(pickupData) { [RentalLocations.Selection] = $"{foreign:D}/1" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => work.PreviewRentalHandoffAsync(order, outgoing.Order.Version,
            new(pickupData) { [RentalLocations.Selection] = $"{returns:D}/1" }, ct));
        await locations.SaveAsync(pickup, shop with { Address = "Rua Teste, 11", Version = 1 }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => work.PreviewRentalHandoffAsync(order, outgoing.Order.Version,
            new(pickupData) { [RentalLocations.Selection] = place.Choice }, ct));
        pickupData[RentalLocations.Selection] = $"{pickup:D}/2";
        pickupData[RentalLocations.SiteAddress] = "Endereço adulterado";
        Assert.Equal("Rua Teste, 11", (await work.PreviewRentalHandoffAsync(order, outgoing.Order.Version, pickupData, ct)).Location?.Address);
        var action = new WorkAction(Guid.NewGuid(), outgoing.Order.Version, "saidas", pickupData,
            FieldReport: new(FieldReportInput.Completed, "Registro fictício.", new(true, true, true, null)));
        await work.AdvanceAsync(order, action, true, ct);
        Assert.True((await work.AdvanceAsync(order, action, true, ct)).Repeated);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => work.AdvanceAsync(order,
            action with { Values = new(pickupData) { [RentalLocations.Selection] = "" } }, true, ct));
        await locations.SetActiveAsync(pickup, 2, false, ct);
        Assert.Equal(pickup, Assert.Single((await locations.ListAsync(marker, true, 1, 20, ct)).Rows).Id);

        var incoming = await work.GetAsync(order, false, ct);
        var returnPlace = Assert.Single(incoming.RentalLocations!, option => option.Id == returns);
        var returnData = new Dictionary<string, string?> { ["data"] = day.AddDays(2).ToString("yyyy-MM-dd"),
            ["equipamentos_devolvidos"] = code, [RentalLocations.Selection] = returnPlace.Choice };
        Assert.Equal(returnPlace, (await work.PreviewRentalIntakeAsync(order, incoming.Order.Version, returnData, ct)).Location);
        var returnAction = new WorkAction(Guid.NewGuid(), incoming.Order.Version, "devolucoes", returnData);
        await work.AdvanceAsync(order, returnAction, false, ct);
        Assert.True((await work.AdvanceAsync(order, returnAction, false, ct)).Repeated);
        await locations.SaveAsync(returns, depot with { Address = "Rua Teste, 99", Version = 1 }, ct);
        var history = (await work.GetAsync(order, false, ct)).History;
        var picked = Assert.Single(history, entry => entry.Stage == "saidas");
        var returned = Assert.Single(history, entry => entry.Stage == "devolucoes");
        Assert.Equal("Rua Teste, 11", WorkService.Parse(picked.Values)[RentalLocations.SiteAddress]);
        Assert.Equal("Rua Teste, 20", WorkService.Parse(returned.Values)[RentalLocations.SiteAddress]);
        var documents = new StageDocuments(db, work, new(db, admin, audit, product), admin, audit, product);
        var receipt = await documents.IssueAsync(order, new("recibo-devolucao", returned.Id), ct);
        var pdf = Encoding.Latin1.GetString((await documents.DownloadAsync(order, receipt.Id, ct)).Content);
        Assert.Contains("Rua Teste, 20", pdf);
        Assert.DoesNotContain("Rua Teste, 99", pdf);
        await locations.SetActiveAsync(pickup, 3, true, ct);
        await transaction.RollbackAsync(ct);
    }
}
