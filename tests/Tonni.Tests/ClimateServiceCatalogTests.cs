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
    public async Task ClimateServiceCatalogKeepsBranchScopeAndPreservesQuoteItems()
    {
        var product = Products.Find("climatizacao")!;
        var ct = CancellationToken.None;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var tech = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", tech.CompanyId, tech.BranchId);
        var (catalog, commercial, clients) = Services(admin);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var draft = new ClimateServiceCatalogInput(Guid.NewGuid(), 0, "Medição fictícia " + stamp, "Hora", 140.25m, true);
        await Assert.ThrowsAsync<InvalidData>(() => catalog.SaveAsync(null, draft with { Unit = "Pacote" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => catalog.SaveAsync(null, draft with { DefaultPrice = 1.001m }, ct));
        var service = await catalog.SaveAsync(null, draft, ct);
        Assert.Equal(service, await catalog.SaveAsync(null, draft, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => catalog.SaveAsync(null, draft with { DefaultPrice = null }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => catalog.SaveAsync(null, draft with { Operation = Guid.NewGuid() }, ct));
        var saved = await catalog.ReadAsync(service, ct);
        Assert.Matches("^[A-Z]{2}[0-9]{3}$", saved.Code);
        Assert.Equal(service, Assert.Single((await catalog.DirectoryAsync(saved.Code, "ativos", 1, 10, ct)).Rows).Id);
        Assert.Equal(140.25m, Assert.Single(await commercial.QuoteServiceOptionsAsync(ct), row => row.Id == service).DefaultPrice);
        var separate = await catalog.SaveAsync(null, draft with { Operation = Guid.NewGuid(), Unit = "Visita", DefaultPrice = null }, ct);
        Assert.Null((await catalog.ReadAsync(separate, ct)).DefaultPrice);

        var client = await clients.AddClientAsync(new("Cliente catálogo " + stamp, null, "", "", ""), ct);
        var until = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(5);
        var item = new ClimateQuoteItem("Serviço", draft.Name!, 2, 135.50m, ServiceId: service, ServiceUnit: "Remetido pelo cliente");
        var input = new ClimateQuoteInput(Guid.NewGuid(), client, null, null, "Proposta " + stamp, null, [item], 0m, 0m,
            until, "Pix", null, null, null, ClimateCommercial.WorkOrderDestination, null, null, false);
        await Assert.ThrowsAsync<InvalidData>(() => commercial.SaveQuoteAsync(null, input with { Items = [item with { Kind = "Peça" }] }, ct));
        var quote = await commercial.SaveQuoteAsync(null, input, ct);
        Assert.Equal(quote, await commercial.SaveQuoteAsync(null, input, ct));
        var result = await commercial.QuoteAsync(quote, ct);
        Assert.Equal(271m, result.Record.Total);
        Assert.Equal("Hora", Assert.Single(result.Items).ServiceUnit);
        Assert.Equal(135.50m, Assert.Single(result.Items).UnitPrice);

        await catalog.SaveAsync(service, draft with { Version = saved.Version, Name = "Revisão " + stamp, Unit = "Serviço", DefaultPrice = 175m }, ct);
        var newQuote = await commercial.SaveQuoteAsync(null, input with { Operation = Guid.NewGuid(), Items = [item with { UnitPrice = 175m }] }, ct);
        Assert.Equal("Serviço", Assert.Single((await commercial.QuoteAsync(newQuote, ct)).Items).ServiceUnit);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => catalog.SaveAsync(service, draft with { Version = saved.Version, Active = false }, ct));
        var latest = await catalog.ReadAsync(service, ct);
        await catalog.SaveAsync(service, new(draft.Operation, latest.Version, latest.Name, latest.Unit, latest.DefaultPrice, false), ct);
        Assert.Equal(service, Assert.Single((await catalog.DirectoryAsync("Revisão " + stamp, "inativos", 1, 10, ct)).Rows).Id);
        Assert.DoesNotContain(await commercial.QuoteServiceOptionsAsync(ct), row => row.Id == service);
        await Assert.ThrowsAsync<InvalidData>(() => commercial.SaveQuoteAsync(null, input with { Operation = Guid.NewGuid() }, ct));
        await commercial.SaveQuoteAsync(quote, input with { Version = result.Record.Version, Title = "Edição do rascunho" }, ct);
        var current = await commercial.QuoteAsync(quote, ct);
        Assert.Equal("Hora", Assert.Single(current.Items).ServiceUnit);
        Assert.Contains("Hora", Encoding.Latin1.GetString((await commercial.QuotePdfAsync(quote, ct)).Content));
        Assert.Contains("135,50", Encoding.Latin1.GetString((await commercial.QuotePdfAsync(quote, ct)).Content));
        foreach (var state in new[] { ClimateCommercial.Presented, ClimateCommercial.Approved })
        {
            await commercial.DecideAsync(quote, new(current.Record.Version, state, "Decisão fictícia do catálogo"), ct);
            current = await commercial.QuoteAsync(quote, ct);
        }
        var converted = await commercial.ConvertAsync(quote, new(Guid.NewGuid(), current.Record.Version, until, null, 1, null), ct);
        Assert.NotNull(converted.OrderId);

        var branch = admin.Units.First(unit => unit.BranchId != admin.BranchId && unit.CompanyId == admin.CompanyId && unit.Administrator);
        var other = await SignIn(db, "admin", branch.CompanyId, branch.BranchId);
        var (outsideCatalog, outsideQuotes, outsideClients) = Services(other);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideCatalog.ReadAsync(service, ct));
        var otherClient = await outsideClients.AddClientAsync(new("Cliente outra filial " + stamp, null, "", "", ""), ct);
        await Assert.ThrowsAsync<InvalidData>(() => outsideQuotes.SaveQuoteAsync(null, input with { Operation = Guid.NewGuid(), ClientId = otherClient }, ct));

        _ = await SignIn(db, "tecnico", tech.CompanyId, tech.BranchId);
        var membership = await db.Memberships.SingleAsync(row => row.AccountId == tech.User.Id && row.BranchId == tech.BranchId, ct);
        membership.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        var reader = await SignIn(db, "tecnico", tech.CompanyId, tech.BranchId);
        var (readOnly, readerQuotes, _) = Services(reader);
        Assert.Null((await readOnly.ReadAsync(service, ct)).DefaultPrice);
        await Assert.ThrowsAsync<AccessDenied>(() => readOnly.SaveAsync(null, draft, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => readerQuotes.QuoteServiceOptionsAsync(ct));
        await transaction.RollbackAsync(ct);

        (ClimateServiceCatalog, ClimateCommercial, CompanyService) Services(Access scope)
        {
            var audit = new AccessService(db, scope);
            var company = new CompanyService(db, scope, audit);
            var work = new WorkService(db, scope, audit, product);
            return (new(db, scope, audit, product), new(db, scope, audit, product, work, new(db, scope, audit, work, product), company), company);
        }
    }
}
