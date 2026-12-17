using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WorkshopCatalogServicesKeepQuoteAndCounterSelectionsScopedAndHistorical()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var tech = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", tech.CompanyId, tech.BranchId);
        var audit = new AccessService(db, admin);
        var catalog = new WorkshopServiceCatalog(db, admin, audit, product);
        var quotes = new WorkshopQuotes(db, admin, audit, product, new(db, admin, audit, product));
        var counter = new WorkshopCounter(db, admin, audit, product);
        var work = new WorkService(db, admin, audit, product);
        var companies = new CompanyService(db, admin, audit);
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var client = await companies.AddClientAsync(new("Cliente catálogo " + stamp, null, "Rua de teste, 101", "", ""), ct);

        var input = new WorkshopCatalogServiceInput(Guid.NewGuid(), 0, "Recarga de teste " + stamp, WorkshopQuotes.Recharge,
            "140101", 2.50m, 75.50m, true);
        await Assert.ThrowsAsync<InvalidData>(() => catalog.SaveAsync(null, input with { TaxCode = "12345" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => catalog.SaveAsync(null, input with { TaxCode = null }, ct));
        var catalogId = await catalog.SaveAsync(null, input, ct);
        Assert.Equal(catalogId, await catalog.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => catalog.SaveAsync(null, input with { DefaultPrice = 25 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => catalog.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct));
        var saved = await catalog.ReadAsync(catalogId, ct);
        Assert.Matches("^[A-Z]{2}[0-9]{3}$", saved.Code);
        Assert.Equal(catalogId, Assert.Single((await catalog.BrowseAsync(saved.Code, "ativos", 1, ct)).Rows).Id);

        var today = WorkshopPayables.Today;
        var serial = "QA-SV-" + stamp;
        var asset = await new CatalogService(db, admin, audit, product).CreateAsync(new(serial, "Extintor fictício", "Oficina", null, null), ct);
        var order = await work.CreateAsync(new("Oficina " + stamp, client, tech.User.Id, today), ct);
        async Task Advance(string stage, Dictionary<string, string?> values)
        {
            var current = await work.GetAsync(order, false, ct);
            Assert.Equal(stage, current.Next?.Key);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), current.Order.Version, stage, values), false, ct);
        }
        await Advance("recebimentos", new() { ["ponto"] = "Oficina", ["data"] = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["origem"] = "Balcão", ["responsavel_entrada"] = "Recepção", ["equipamentos"] = serial });
        await Advance("lotes", []);
        await Advance("inspecoes", new()
        {
            [$"inspecao_{asset:N}_lacre"] = "Não", [$"inspecao_{asset:N}_visual"] = "Requer revisão",
            [$"inspecao_{asset:N}_manometro"] = "Não se aplica", [$"inspecao_{asset:N}_resultado"] = "Recarga indicada"
        });

        var item = new WorkshopQuoteLineInput(asset, null, null, null, catalogId);
        var request = new WorkshopQuoteInput(Guid.NewGuid(), order, today.AddDays(10), [item]);
        await Assert.ThrowsAsync<InvalidData>(() => quotes.SaveAsync(null,
            request with { Items = [item with { Service = WorkshopQuotes.Maintenance }] }, ct));
        var quoteId = await quotes.SaveAsync(null, request, ct);
        Assert.Equal(quoteId, await quotes.SaveAsync(null, request, ct));
        var quote = await quotes.DetailAsync(quoteId, ct);
        var quoted = Assert.Single(quote.Items);
        Assert.Equal(WorkshopQuotes.Recharge, quoted.Service);
        Assert.Equal(75.50m, quoted.Amount);
        Assert.Equal(new WorkshopCatalogSnapshot(catalogId, input.Name!, "140101", 2.50m), quoted.Catalog);
        Assert.Equal(input.Name, quoted.Description);

        var line = new WorkshopCounterItemInput(null, null, "2", null, catalogId);
        var purchase = new WorkshopCounterInput(Guid.NewGuid(), client, "Balcão " + stamp, "Pix", null, [line]);
        var preview = await counter.PreviewAsync(null, purchase, ct);
        Assert.Equal(151m, preview.Total);
        Assert.Null(Assert.Single(preview.Items).MaterialId);
        await Assert.ThrowsAsync<InvalidData>(() => counter.PreviewAsync(null, purchase with { Items = [line, line] }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => counter.PreviewAsync(null, purchase with { Items = [line with { Material = "AT001" }] }, ct));
        var sale = await counter.SaveAsync(null, purchase, ct);
        Assert.Equal(sale, await counter.SaveAsync(null, purchase, ct));

        var updated = input with { Version = 1, Name = input.Name + " atualizada", IssRate = 3m, DefaultPrice = 125m, Active = false };
        await catalog.SaveAsync(catalogId, updated, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => catalog.SaveAsync(catalogId, updated, ct));
        Assert.Empty((await catalog.BrowseAsync(saved.Code, "ativos", 1, ct)).Rows);
        Assert.Equal(catalogId, Assert.Single((await catalog.BrowseAsync(saved.Code, "inativos", 1, ct)).Rows).Id);
        await Assert.ThrowsAsync<InvalidData>(() => counter.PreviewAsync(null, purchase, ct));
        Assert.Equal(151m, (await counter.PreviewAsync(sale, purchase with { Version = 1 }, ct)).Total);
        await counter.SaveAsync(sale, purchase with { Version = 1, Discount = "1" }, ct);
        Assert.Equal(quoted.Catalog, Assert.Single((await counter.DetailAsync(sale, ct)).Values.Items).Catalog);
        await counter.PostAsync(sale, 2, ct);
        Assert.Contains(input.Name!, Encoding.Latin1.GetString((await counter.ReceiptAsync(sale, ct)).Content));
        await quotes.SaveAsync(quoteId, request with { Version = 1, ValidUntil = today.AddDays(15) }, ct);
        var savedQuote = await quotes.DetailAsync(quoteId, ct);
        Assert.Equal(quoted.Catalog, Assert.Single(savedQuote.Items).Catalog);
        Assert.Equal(75.50m, savedQuote.Quote.Total);
        await quotes.PresentAsync(quoteId, 2, ct);
        await quotes.DecideAsync(quoteId, new(3, true, "Cliente fictício", "Presencial", null), ct);
        Assert.Contains(input.Name!, Encoding.Latin1.GetString((await quotes.DocumentAsync(quoteId, ct)).Content));

        var member = await db.Memberships.SingleAsync(row => row.AccountId == tech.User.Id && row.BranchId == admin.BranchId, ct);
        member.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        tech = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var techCatalog = new WorkshopServiceCatalog(db, tech, new(db, tech), product);
        var masked = await techCatalog.ReadAsync(catalogId, ct);
        Assert.Null(masked.TaxCode);
        Assert.Null(masked.IssRate);
        Assert.Null(masked.DefaultPrice);
        await Assert.ThrowsAsync<AccessDenied>(() => techCatalog.SaveAsync(catalogId, updated, ct));

        var other = admin.Units.First(unit => unit.BranchId != admin.BranchId && unit.Administrator && unit.Can(Permission.Finance));
        var outsider = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var outsideAudit = new AccessService(db, outsider);
        var outsideCatalog = new WorkshopServiceCatalog(db, outsider, outsideAudit, product);
        var outsideCounter = new WorkshopCounter(db, outsider, outsideAudit, product);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideCatalog.ReadAsync(catalogId, ct));
        await Assert.ThrowsAsync<InvalidData>(() => outsideCounter.PreviewAsync(null, purchase with { Client = null }, ct));
        await tx.RollbackAsync(ct);
    }
}
