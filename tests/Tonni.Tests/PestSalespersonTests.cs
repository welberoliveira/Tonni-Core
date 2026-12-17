using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task PestSalespersonFollowsApprovedQuoteToRevenueAndRemainsScopedToBranch()
    {
        var product = Products.Find("dedetizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "tecnico");
        var seller = access.User;
        var admin = await SignIn(db, "admin", access.CompanyId, access.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var commercial = new PestCommercial(db, admin, audit, product, new(db, admin, audit, product, work), work);
        var reports = new PestReports(db, admin, audit, product, commercial);
        var clients = new CompanyService(db, admin, audit);
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var client = await clients.AddClientAsync(new("Cliente fictício " + stamp, null, "Rua fictícia", "Contato fictício", ""), ct);
        var today = PestMonitoring.Today;
        var opportunityInput = new PestOpportunityInput(Guid.NewGuid(), client, "Contato fictício", "Indicação", "Local fictício", "Formigas",
            "Inspeção e aplicação", today, SellerId: seller.Id);
        Assert.Contains(await commercial.SellersAsync(null, null, ct), row => row.Id == seller.Id);
        await Assert.ThrowsAsync<InvalidData>(() => commercial.SaveOpportunityAsync(null, opportunityInput with { SellerId = Guid.NewGuid() }, ct));
        var opportunity = await commercial.SaveOpportunityAsync(null, opportunityInput, ct);
        Assert.Equal(opportunity, await commercial.SaveOpportunityAsync(null, opportunityInput, ct));

        var quoteInput = new PestQuoteInput(Guid.NewGuid(), client, opportunity, "Local fictício", "Manejo de formigas", "Única", 399.15m, today.AddDays(7));
        var quote = await commercial.SaveQuoteAsync(null, quoteInput, ct);
        Assert.Equal(seller.Id, (await commercial.QuoteAsync(quote, ct)).Record.SellerId);
        await commercial.SaveQuoteAsync(quote, quoteInput with { Version = 1, SellerId = Guid.Empty }, ct);
        Assert.Null((await commercial.QuoteAsync(quote, ct)).Record.SellerId);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => commercial.SaveQuoteAsync(quote, quoteInput with { Version = 1, SellerId = seller.Id }, ct));
        await commercial.SaveQuoteAsync(quote, quoteInput with { Version = 2, SellerId = seller.Id }, ct);
        await commercial.DecideQuoteAsync(quote, PestCommercial.Approved, new(3, "Aceite fictício"), ct);
        var conversion = new PestConversionInput(Guid.NewGuid(), 4, today.AddDays(1), admin.User.Id);
        var order = await commercial.ConvertAsync(quote, conversion, ct);
        Assert.Equal(order, await commercial.ConvertAsync(quote, conversion, ct));

        var application = await PreparePestApplicationAsync(db, admin, audit, product, work, client);
        for (var step = 0; step < product.Stages.Length; step++)
        {
            var view = await work.GetAsync(order, false, ct);
            if (view.Next is not { } stage) break;
            var values = stage.Key switch
            {
                "oportunidades" or "orcamentos" => [],
                PestInventory.ApplicationStage => application,
                "recebiveis" => new Dictionary<string, string?>(Values(product.Slug, stage)) { ["valor"] = "399.15" },
                _ => Values(product.Slug, stage)
            };
            await work.AdvanceAsync(order, new(Guid.NewGuid(), view.Order.Version, stage.Key, values), false, ct);
        }
        Assert.NotNull((await work.GetAsync(order, false, ct)).Order.Closed);
        var title = await db.WorkshopReceivables.AsNoTracking().SingleAsync(row => row.OrderId == order, ct);
        Assert.Equal(399.15m, title.Amount);

        var filter = new PestReportFilter(PestReports.Commercial, today, today, stamp, null, null, null, order, seller.Id);
        var sold = await reports.ReadAsync(filter, 1, false, ct);
        Assert.Equal(2, sold.Count);
        Assert.All(sold.Rows, row => Assert.Equal(seller.Name, row.SellerName));
        Assert.All(sold.Rows, row => Assert.Equal(admin.User.Name, row.Person));
        var rank = Assert.Single(sold.Groups, row => row.Group == "Ranking por vendedor");
        Assert.Equal((seller.Name, 1, 399.15m), (rank.Name, rank.Count, rank.Amount));
        Assert.Empty((await reports.ReadAsync(filter with { SellerId = admin.User.Id }, 1, false, ct)).Rows);

        var financial = filter with { View = PestReports.Financial };
        var sales = await reports.ReadAsync(financial, 1, false, ct);
        var revenue = Assert.Single(sales.Rows);
        Assert.Equal((title.Id, seller.Id, seller.Name, admin.User.Name, title.Amount),
            (revenue.Id, revenue.SellerId, revenue.SellerName, revenue.Person, revenue.Amount));
        var export = await reports.ReadAsync(financial, null, true, ct);
        Assert.Equal(sales.Rows, export.Rows);
        Assert.Equal(sales.Metrics, export.Metrics);

        var membership = await db.Memberships.SingleAsync(row => row.BranchId == admin.BranchId && row.AccountId == seller.Id, ct);
        membership.Active = false;
        await db.SaveChangesAsync(ct);
        Assert.DoesNotContain(await commercial.SellersAsync(null, null, ct), row => row.Id == seller.Id);
        await Assert.ThrowsAsync<InvalidData>(() => commercial.SaveOpportunityAsync(null, opportunityInput with { Operation = Guid.NewGuid() }, ct));
        Assert.Equal(seller.Name, Assert.Single((await reports.ReadAsync(financial, 1, false, ct)).Rows).SellerName);

        var branch = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var sibling = await SignIn(db, "admin", branch.CompanyId, branch.BranchId);
        var siblingAudit = new AccessService(db, sibling);
        var siblingWork = new WorkService(db, sibling, siblingAudit, product);
        var siblingCommercial = new PestCommercial(db, sibling, siblingAudit, product, new(db, sibling, siblingAudit, product, siblingWork), siblingWork);
        var siblingReports = new PestReports(db, sibling, siblingAudit, product, siblingCommercial);
        await Assert.ThrowsAsync<MissingRecord>(() => siblingReports.ReadAsync(financial, 1, false, ct));
        Assert.Empty((await siblingReports.ReadAsync(financial with { Order = null }, null, true, ct)).Sellers);
        await transaction.RollbackAsync(ct);
    }
}
