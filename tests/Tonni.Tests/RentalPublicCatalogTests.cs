using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalCatalogPublishesOnlyItsOwnEquipmentAndConvertsRequestsWithoutReservingEarly()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var company = new CompanyService(db, admin, audit);
        var pricing = new RentalPricing(db, admin, audit, product);
        var quotes = new RentalQuotes(db, admin, audit, work, company, pricing);
        var bookings = new RentalBookings(db, admin, audit, product, work, company, quotes, pricing);
        var service = new RentalPublicCatalog(db, admin, audit, product, pricing, quotes);
        var visitor = new Access();
        var visitorAudit = new AccessService(db, visitor);
        var anonymous = new RentalPublicCatalog(db, visitor, visitorAudit, product, new(db, visitor, visitorAudit, product), quotes);
        var assets = new CatalogService(db, admin, audit, product);
        var marker = "TST-CAT-" + Guid.NewGuid().ToString("N")[..8];
        var asset = await assets.CreateAsync(new(marker, "Betoneira fictícia " + marker, "Observação interna reservada", null, null), ct);
        var hidden = await assets.CreateAsync(new(marker + "-O", "Equipamento oculto " + marker, "Uso interno", null, null), ct);
        var listingInput = new RentalListingInput(Guid.NewGuid(), asset, true, "Construção", "Ficha publicada fictícia", "Canal comercial");
        var listing = await service.SaveAsync(null, listingInput, ct);
        Assert.Equal(listing, await service.SaveAsync(null, listingInput, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveAsync(null, listingInput with { Operation = Guid.NewGuid() }, ct));
        var hiddenListing = await service.SaveAsync(null, listingInput with { Operation = Guid.NewGuid(), Asset = hidden, Visible = false }, ct);
        await service.SaveAsync(listing, listingInput with { Description = "Apresentação editada", Version = 1 }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveAsync(listing, listingInput with { Version = 1 }, ct));
        var today = RentalAvailability.Today;
        var from = today.AddDays(8);
        var until = from.AddDays(3);
        var rateInput = new RentalRateInput(Guid.NewGuid(), asset, today, "80", null, null, null, "25");
        var rate = await pricing.SaveAsync(null, rateInput, ct);
        var page = await service.ListAsync(marker, false, 1, ct);
        var key = page.Publication.Key!.Value;
        if (page.Publication.Active) await service.SetPublishedAsync(page.Publication.Version, false, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => anonymous.PublicCatalogAsync(key, null, 1, ct));
        var staffPreview = Assert.Single((await service.PreviewCatalogAsync(marker, 1, ct)).Items);
        Assert.Equal("Apresentação editada", staffPreview.Description);
        page = await service.ListAsync(marker, false, 1, ct);
        await service.SetPublishedAsync(page.Publication.Version, true, ct);
        DbScope.Actor(db, Guid.Empty, false, "");
        DbScope.Context(db, Guid.Empty, [], null);
        var visible = Assert.Single((await anonymous.PublicCatalogAsync(key, marker, 1, ct)).Items);
        Assert.Equal(listing, visible.Id);
        Assert.True(visible.AvailableToday);
        Assert.Equal(80m, visible.Daily);
        Assert.DoesNotContain("Observação interna", visible.Description);
        await Assert.ThrowsAsync<MissingRecord>(() => anonymous.PublicItemAsync(key, hiddenListing, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => anonymous.ListRequestsAsync(null, null, 1, ct));

        var requested = new RentalCatalogRequestInput(Guid.NewGuid(), listing, from, until, "Solicitante fictício", "(31) 90000-0000",
            "Obra fictícia de teste", "Atenção ao acesso.");
        var estimate = await anonymous.PreviewRequestAsync(key, requested, ct);
        Assert.True(estimate.Available);
        Assert.Equal(240m, estimate.Amount);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await pricing.SaveAsync(rate, rateInput with { Daily = "90", Version = 1 }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => anonymous.SubmitAsync(key, requested, estimate.Revision, ct));
        estimate = await anonymous.PreviewRequestAsync(key, requested, ct);
        Assert.Equal(270m, estimate.Amount);
        var client = (await company.OperationClientsAsync(ct)).First().LocalId;
        var booking = await bookings.SaveAsync(null, new(Guid.NewGuid(), client, null, [asset], from, until, today.AddDays(2), "270"), ct);
        await bookings.HoldAsync(booking, 1, ct);
        Assert.False((await anonymous.PreviewRequestAsync(key, requested, ct)).Available);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => anonymous.SubmitAsync(key, requested, estimate.Revision, ct));
        await bookings.CancelAsync(booking, 2, "Encerramento de cenário fictício.", ct);

        var protocol = await anonymous.SubmitAsync(key, requested, estimate.Revision, ct);
        Assert.Equal(protocol, await anonymous.SubmitAsync(key, requested, estimate.Revision, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => anonymous.SubmitAsync(key, requested with { Site = "Local divergente" }, estimate.Revision, ct));
        var request = Assert.Single((await service.ListRequestsAsync(protocol, RentalPublicCatalog.Awaiting, 1, ct)).Rows);
        var details = await service.ReadRequestAsync(request.Id, ct);
        Assert.Equal("31900000000", details.Phone);
        Assert.Equal(270m, details.Row.Estimate);
        Assert.Null(details.Quote);
        Assert.Null(details.Client);
        var linkedInput = new ClientInput(requested.Customer! + " " + marker, null, "Endereço comercial fictício", details.Phone, "");
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.RegisterClientAsync(request.Id, 0, linkedInput, ct));
        var contact = await service.RegisterClientAsync(request.Id, details.Version, linkedInput, ct);
        var preparedRequest = await service.ReadRequestAsync(request.Id, ct);
        Assert.Equal(contact, preparedRequest.Client);
        Assert.Equal(details.Version + 1, preparedRequest.Version);
        Assert.Equal(details.Phone, (await company.ClientAsync(contact, ct)).Contact);
        await Assert.ThrowsAsync<InvalidData>(() => service.RegisterClientAsync(request.Id, preparedRequest.Version, linkedInput, ct));
        var clock = new RentalAvailability(db, admin, product);
        var before = await clock.ReadAsync(new(null, marker, from, until), ct);
        Assert.Empty(Assert.Single(before.Items, row => row.Id == asset).Blocks);
        var draft = new RentalCatalogPreparation(contact, preparedRequest.Version);
        var prepared = await service.PreviewPreparationAsync(request.Id, draft, ct);
        Assert.Equal(295m, prepared.Snapshot.Total);
        await Assert.ThrowsAsync<InvalidData>(() => service.GenerateQuoteAsync(request.Id, draft, ct));
        var linked = await service.GenerateQuoteAsync(request.Id, draft with { PricingProof = prepared.PricingProof }, ct);
        Assert.Equal(linked, await service.GenerateQuoteAsync(request.Id, draft with { PricingProof = prepared.PricingProof }, ct));
        var quote = await quotes.ReadAsync(linked, ct);
        Assert.Equal(contact, quote.Record.ClientUnitId);
        Assert.Equal(requested.Site, quote.Record.Site);
        Assert.Equal(295m, quote.Record.Total);
        Assert.Contains(protocol, quote.Record.Title);
        Assert.Equal(request.Id, Assert.Single((await service.ListRequestsAsync(protocol, RentalPublicCatalog.Quoted, 1, ct)).Rows).Id);

        var second = requested with { Operation = Guid.NewGuid() };
        var otherProtocol = await anonymous.SubmitAsync(key, second, (await anonymous.PreviewRequestAsync(key, second, ct)).Revision, ct);
        var toReject = Assert.Single((await service.ListRequestsAsync(otherProtocol, RentalPublicCatalog.Awaiting, 1, ct)).Rows);
        await service.RejectAsync(toReject.Id, 1, "Pedido de demonstração recusado.", ct);
        Assert.Equal(toReject.Id, Assert.Single((await service.ListRequestsAsync(otherProtocol, RentalPublicCatalog.Rejected, 1, ct)).Rows).Id);
        await service.SetArchivedAsync(listing, 2, true, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => anonymous.PublicItemAsync(key, listing, ct));
        await service.SetArchivedAsync(listing, 3, false, ct);
        Assert.False((await service.ReadAsync(listing, ct)).Visible);
        page = await service.ListAsync(marker, false, 1, ct);
        await service.SetPublishedAsync(page.Publication.Version, false, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => anonymous.PublicCatalogAsync(key, null, 1, ct));
        Assert.Equal(linked, (await service.ReadRequestAsync(request.Id, ct)).Quote);

        await work.ConfigureAsync(new([], product.CaseName), ct);
        await quotes.ChangeAsync(linked, new(quote.Record.Version, "aprovar", "Cliente fictício"), ct);
        var result = await quotes.ConvertAsync(linked, 2, ct);
        Assert.True(result.Reserved);
        Assert.Equal("contratos", result.NextStage);
        var after = await clock.ReadAsync(new(null, marker, from, until), ct);
        Assert.Equal(result.Order, Assert.Single(Assert.Single(after.Items, row => row.Id == asset).Blocks).Order);

        var otherUnit = admin.Units.First(unit => unit.BranchId != admin.BranchId);
        var other = await SignIn(db, "admin", otherUnit.CompanyId, otherUnit.BranchId);
        var outside = new RentalPublicCatalog(db, other, new AccessService(db, other), product, new(db, other, new(db, other), product), quotes);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReadAsync(listing, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReadRequestAsync(request.Id, ct));
    }
}
