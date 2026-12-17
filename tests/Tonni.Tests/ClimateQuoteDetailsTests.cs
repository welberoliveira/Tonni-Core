using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateQuoteDetailsKeepStockReferencesAndTheCommercialRevisionThroughAcceptance()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var admin = await SignIn(db, "admin");
        var site = await PrepareJointVisitAsync(db, product, admin, ct);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var plans = new ClimatePlans(db, admin, audit, work, product);
        var company = new CompanyService(db, admin, audit);
        var service = new ClimateCommercial(db, admin, audit, product, work, plans, company);
        var stock = new ClimateInventory(db, admin, audit, product);
        var outsideClient = await company.AddClientAsync(new("Cliente separado " + site.Unique, null, "Rua fictícia", "", ""), ct);
        var goodPart = await stock.SaveAsync(null, new(Guid.NewGuid(), "Tubulação " + site.Unique, "Almoxarifado", "m",
            null, site.Client, null, 25, Opening: 5), ct);
        var foreignPart = await stock.SaveAsync(null, new(Guid.NewGuid(), "Filtro " + site.Unique, "Outro estoque", "un",
            null, outsideClient, null, 20, Opening: 3), ct);
        var storedPart = await stock.GetAsync(goodPart, ct);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var future = today.AddDays(3);
        var terms = new ClimateQuoteInput(Guid.NewGuid(), site.Client, null, site.Assets[0], "Instalação " + site.Unique,
            "Instalar tubulação", [new("Serviço", "Instalação", 1, 100), new("Peça", "Tubulação de cobre", 1.125m, 60, goodPart)],
            10, 5, today.AddDays(20), "Pix", "Executar em um dia útil", "Margem reservada", "90 dias",
            ClimateCommercial.WorkOrderDestination, future, admin.User.Id, true, PlaceId: site.Place, ExecutionTime: new TimeOnly(13, 40),
            PaymentTerms: "Entrada de 30% e saldo na entrega", CustomerNotes: "Acesso pela portaria");
        Assert.Contains(await service.QuotePlacesAsync(ct), row => row.Id == site.Place && row.Client == site.Client);
        Assert.Contains(await service.QuotePartsAsync(ct), row => row.Id == goodPart && row.Unit == "m");
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveQuoteAsync(null, terms with { PlaceId = site.Elsewhere }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveQuoteAsync(null,
            terms with { ExecutionDay = null, AutoOrder = false }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveQuoteAsync(null, terms with
        {
            Items = [terms.Items![0], terms.Items[1] with { StockPartId = foreignPart, Quantity = 1 }]
        }, ct));
        var quote = await service.SaveQuoteAsync(null, terms, ct);
        Assert.Equal(quote, await service.SaveQuoteAsync(null, terms, ct));
        var saved = await service.QuoteAsync(quote, ct);
        Assert.Equal(162.50m, saved.Record.Total);
        Assert.Equal(site.Place, saved.Record.PlaceId);
        Assert.Equal(13, saved.Record.ExecutionTime!.Value.Hour);
        Assert.Equal(storedPart.Code, saved.Items[1].StockCode);
        Assert.Equal("m", saved.Items[1].StockUnit);
        await service.SaveQuoteAsync(quote, terms with { Version = saved.Record.Version, CustomerNotes = "Portaria lateral" }, ct);
        var edited = await service.QuoteAsync(quote, ct);
        Assert.Equal(saved.Code, edited.Code);
        Assert.Equal("Portaria lateral", edited.Record.CustomerNotes);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveQuoteAsync(quote, terms with { Version = saved.Record.Version }, ct));

        await service.DecideAsync(quote, new(2, ClimateCommercial.Presented, null), ct);
        var documents = new StageDocuments(db, work, new(db, admin, audit, product), admin, audit, product);
        var portal = new ClimatePortal(db, admin, audit, product, company, documents, service);
        var input = new ClimatePortalInput(Guid.NewGuid(), site.Client, site.Place, ClimatePortal.QuoteOrigin, quote, today.AddDays(10));
        await Assert.ThrowsAsync<InvalidData>(() => portal.SaveAsync(null, input with { ExpiresOn = today.AddDays(21) }, ct));
        var link = (await portal.SaveAsync(null, input, ct))!;
        var pdf = Encoding.Latin1.GetString((await portal.DownloadAsync(link.Secret, ct)).Content);
        Assert.Contains("13:40", pdf);
        Assert.Contains("Portaria lateral", pdf);
        Assert.Contains("Entrada de 30%", pdf);
        Assert.Contains(storedPart.Code, pdf);
        Assert.DoesNotContain("Margem reservada", pdf);

        var accepted = await service.DecideAsync(quote, new(3, ClimateCommercial.Approved, "Aceite por telefone"), ct);
        var id = Assert.IsType<Guid>(accepted.OrderId);
        var order = await work.GetAsync(id, false, ct);
        Assert.Equal(site.Assets[0], order.ClimateEquipment!.EquipmentId);
        Assert.Equal(site.Place, order.ClimateQuote!.Location!.PlaceId);
        Assert.Equal(future, order.ClimateQuote.ExecutionDay);
        Assert.Equal(terms.ExecutionTime, order.ClimateQuote.ExecutionTime);
        Assert.Null(order.ClimateVisit);
        Assert.Contains(order.ClimateQuote.PlannedItems!, item => item.StockCode == storedPart.Code && item.Quantity == 1.125m);
        Assert.Equal(5m, (await stock.GetAsync(goodPart, ct)).Balance);
        Assert.True(await db.ClimateQuotes.CountAsync(row => row.OrderId == id, ct) == 1);

        var localOnly = terms with { Operation = Guid.NewGuid(), EquipmentId = null, AutoOrder = false, Title = "Visita " + site.Unique,
            Items = [terms.Items![0]] };
        var plainQuote = await service.SaveQuoteAsync(null, localOnly, ct);
        await service.DecideAsync(plainQuote, new(1, ClimateCommercial.Presented, null), ct);
        var plainLink = (await portal.SaveAsync(null, input with { Operation = Guid.NewGuid(), Document = plainQuote }, ct))!;
        Assert.Equal(site.Place, (await portal.OriginAsync(ClimatePortal.QuoteOrigin, plainQuote, ct)).Place);
        await service.DecideAsync(plainQuote, new(2, ClimateCommercial.Draft, null), ct);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.DownloadAsync(plainLink.Secret, ct));
        await service.SaveQuoteAsync(plainQuote, localOnly with { Version = 3, PaymentTerms = "Pagamento após a visita" }, ct);
        await service.DecideAsync(plainQuote, new(4, ClimateCommercial.Presented, null), ct);
        await service.DecideAsync(plainQuote, new(5, ClimateCommercial.Approved, "Aprovado por telefone"), ct);
        var conversion = await service.ConvertAsync(plainQuote, new(Guid.NewGuid(), 6, future, null, 0, admin.User.Id), ct);
        var siteOnly = await work.GetAsync(conversion.OrderId!.Value, false, ct);
        Assert.Null(siteOnly.ClimateEquipment);
        Assert.Equal(site.Place, siteOnly.ClimateQuote!.Location!.PlaceId);
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(siteOnly.Order.Id,
            new(Guid.NewGuid(), siteOnly.Order.Version, "locais", new() { ["local"] = "Outro local", ["ambiente"] = "Sala" }), false, ct));
        await work.AdvanceAsync(siteOnly.Order.Id,
            new(Guid.NewGuid(), siteOnly.Order.Version, "locais", new() { ["ambiente"] = "Sala verificada" }), false, ct);
        Assert.Equal("Local " + site.Unique, WorkService.Parse(Assert.Single((await work.GetAsync(siteOnly.Order.Id, false, ct)).History).Values)["local"]);
        var pending = terms with { Operation = Guid.NewGuid(), Title = "Proposta com peça preservada " + site.Unique };
        var pendingId = await service.SaveQuoteAsync(null, pending, ct);
        var membership = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id && row.BranchId == admin.BranchId, ct);
        var priorPermissions = membership.Permissions;
        membership.Permissions = [.. priorPermissions, ClimatePermissions.StockDenied];
        await db.SaveChangesAsync(ct);
        var restricted = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var restrictedAudit = new AccessService(db, restricted);
        var restrictedWork = new WorkService(db, restricted, restrictedAudit, product);
        var restrictedQuotes = new ClimateCommercial(db, restricted, restrictedAudit, product, restrictedWork,
            new(db, restricted, restrictedAudit, restrictedWork, product), new(db, restricted, restrictedAudit));
        Assert.Empty(await restrictedQuotes.QuotePartsAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restrictedQuotes.SaveQuoteAsync(null, pending with { Operation = Guid.NewGuid() }, ct));
        await restrictedQuotes.SaveQuoteAsync(pendingId, pending with { Version = 1, CustomerNotes = "Observação revisada" }, ct);
        var preserved = await restrictedQuotes.QuoteAsync(pendingId, ct);
        Assert.Equal((goodPart, storedPart.Code, "m"), (preserved.Items[1].StockPartId, preserved.Items[1].StockCode, preserved.Items[1].StockUnit));
        Assert.Equal("Observação revisada", preserved.Record.CustomerNotes);
        membership.Permissions = priorPermissions;
        await db.SaveChangesAsync(ct);

        var alternate = admin.Units.First(row => row.BranchId != admin.BranchId);
        var other = await SignIn(db, "admin", alternate.CompanyId, alternate.BranchId);
        var otherWork = new WorkService(db, other, new(db, other), product);
        var otherService = new ClimateCommercial(db, other, new(db, other), product, otherWork, new(db, other, new(db, other), otherWork, product),
            new(db, other, new(db, other)));
        Assert.DoesNotContain(await otherService.QuotePartsAsync(ct), row => row.Id == goodPart);
        Assert.DoesNotContain(await otherService.QuotePlacesAsync(ct), row => row.Id == site.Place);
        await Assert.ThrowsAsync<MissingRecord>(() => otherService.QuoteAsync(quote, ct));
        await transaction.RollbackAsync(ct);
    }
}
