using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task PestOriginsFollowConversationsApprovalsAppointmentsAndBilledRevenue()
    {
        var product = Products.Find("dedetizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var work = new WorkService(db, access, audit, product);
        var monitoring = new PestMonitoring(db, access, audit, product, work);
        var sales = new PestCommercial(db, access, audit, product, monitoring, work);
        var visits = new PestVisits(db, access, audit, product, work, monitoring);
        var reports = new PestReports(db, access, audit, product, sales);
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var today = PestMonitoring.Today;
        var clients = new CompanyService(db, access, audit);
        var person = await clients.AddClientAsync(new("Cliente fictício " + stamp, null, "Rua fictícia", "", ""), ct);
        var address = await new ClientDirectory(db, access, audit).SaveAddressAsync(null,
            new(person, "Loja", null, "Rua fictícia", "100", null, "Belo Horizonte", "MG"), ct);
        var input = new PestOpportunityInput(Guid.NewGuid(), person, "Contato fictício", "Indicação", null, "Formigas", "Inspeção", null,
            AddressId: address, Phone: "(00) 91234-0062");
        var lead = await sales.SaveOpportunityAsync(null, input, ct);
        var other = await sales.SaveOpportunityAsync(null, input with { Operation = Guid.NewGuid(), Origin = "Telefone", Phone = "" }, ct);
        await sales.SaveOpportunityAsync(lead, input with { Phone = null, Version = 1 }, ct);
        Assert.Equal(input.Phone, (await sales.OpportunityAsync(lead, ct)).Record.Phone);
        var tracked = await db.PestOpportunities.SingleAsync(row => row.Id == lead, ct);
        tracked.Created = ClimateAgenda.At(today.AddDays(-8), new(8, 0));
        await db.SaveChangesAsync(ct);

        var contact = new PestConversationInput(Guid.NewGuid(), today.AddDays(-9), new(10, 0), "Telefone", "Contato inicial");
        var first = await sales.SaveConversationAsync(lead, null, contact, ct);
        Assert.Equal(first, await sales.SaveConversationAsync(lead, null, contact, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => sales.SaveConversationAsync(other, null, contact, ct));
        var corrected = await sales.SaveConversationAsync(lead, null, contact with { Operation = Guid.NewGuid(), Day = today.AddDays(-5) }, ct);
        await sales.SaveConversationAsync(lead, corrected, contact with { Day = today.AddDays(-3), Channel = "WhatsApp", Version = 1 }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => sales.SaveConversationAsync(lead, corrected, contact with { Version = 1 }, ct));
        var archived = await sales.SaveConversationAsync(lead, null, contact with { Operation = Guid.NewGuid(), Day = today.AddDays(-2) }, ct);
        await sales.SetConversationArchivedAsync(lead, archived, true, 1, ct);
        Assert.Equal(archived, Assert.Single((await sales.ConversationsAsync(lead, true, 1, ct)).Items).Id);
        await sales.SetConversationArchivedAsync(lead, archived, false, 2, ct);
        Assert.Equal(3, (await sales.ConversationsAsync(lead, false, 1, ct)).Items.Count);
        await sales.SetConversationArchivedAsync(lead, archived, true, 3, ct);

        var rejected = await sales.SaveQuoteAsync(null, new(Guid.NewGuid(), person, lead, null, "Primeira proposta", "Única", 390m, today.AddDays(20)), ct);
        await sales.DecideQuoteAsync(rejected, PestCommercial.Rejected, new(1, "Recusa fictícia"), ct);
        var accepted = await sales.SaveQuoteAsync(null, new(Guid.NewGuid(), person, lead, null, "Proposta aceita", "Única", 450m, today.AddDays(20)), ct);
        await sales.DecideQuoteAsync(accepted, PestCommercial.Approved, new(1, "Aceite fictício"), ct);
        var order = await sales.ConvertAsync(accepted, new(Guid.NewGuid(), 2, today.AddDays(40), access.User.Id), ct);
        var day = today.AddDays(-1);
        var appointment = await visits.SaveAsync(null, new(Guid.NewGuid(), order, person, access.User.Id, PestVisits.Appointment, null,
            today.AddDays(40), new(9, 40), 30, "Visita de demonstração", null, null, null), ct);
        var scheduled = await db.PestVisits.SingleAsync(row => row.Id == appointment, ct);
        scheduled.Starts = ClimateAgenda.At(day, new(9, 40));
        scheduled.Ends = scheduled.Starts.AddMinutes(30);
        await db.SaveChangesAsync(ct);
        await visits.ChangeAsync(appointment, new(1, "Atendimento concluído no teste"), false, ct);
        var application = await PreparePestApplicationAsync(db, access, audit, product, work, person);
        for (var step = 0; step < product.Stages.Length; step++)
        {
            var detail = await work.GetAsync(order, false, ct);
            if (detail.Next is not { } stage) break;
            var values = stage.Key switch
            {
                "oportunidades" or "orcamentos" => [],
                "visitas" => new Dictionary<string, string?> { ["parada"] = "1" },
                PestInventory.ApplicationStage => application,
                "recebiveis" => new Dictionary<string, string?>(Values(product.Slug, stage)) { ["valor"] = "450.00" },
                _ => Values(product.Slug, stage)
            };
            await work.AdvanceAsync(order, new(Guid.NewGuid(), detail.Order.Version, stage.Key, values), false, ct);
        }
        var filter = new PestOriginFilter(today.AddDays(-10), today, false, null, stamp);
        var all = await reports.ReadOriginsAsync(filter, 1, false, ct);
        Assert.Equal((2, 1, 50m, 2, 1, 50m, 450m, 450m), (all.Totals.Opportunities, all.Totals.Converted, all.Totals.ConversionRate,
            all.Totals.Quotes, all.Totals.Approved, all.Totals.ApprovalRate, all.Totals.ApprovedValue, all.Totals.Billed));
        Assert.Equal(new[] { (1, 1), (1, 0) }, all.Weeks.Select(week => (week.Opportunities, week.Converted)));
        Assert.All(all.Weeks, week => Assert.Equal(DayOfWeek.Monday, week.Start.DayOfWeek));
        Assert.Null(all.Rows.Single(row => row.Id == other).FirstConversation);
        var matched = await reports.ReadOriginsAsync(filter with { Search = "00912340062", Origin = "Indicação" }, 2, true, ct);
        var detailRow = Assert.Single(matched.Rows);
        Assert.Equal((lead, accepted, "Belo Horizonte", "MG"), (detailRow.Id, detailRow.QuoteId, detailRow.City, detailRow.State));
        Assert.Equal(ClimateAgenda.At(today.AddDays(-9), new(10, 0)), detailRow.FirstConversation);
        Assert.Equal(ClimateAgenda.At(today.AddDays(-3), new(10, 0)), detailRow.LastConversation);
        Assert.Equal(ClimateAgenda.At(day, new(9, 40)), detailRow.FirstAppointment);
        Assert.Equal(2, (await reports.ReadOriginsAsync(filter with { Search = "belo horizonte" }, 1, false, ct)).Rows.Count(row => row.Id == lead || row.Id == other));

        var siblingUnit = access.Units.First(unit => unit.CompanyId == access.CompanyId && unit.BranchId != access.BranchId);
        var sibling = await SignIn(db, "admin", siblingUnit.CompanyId, siblingUnit.BranchId);
        var siblingAudit = new AccessService(db, sibling);
        var siblingWork = new WorkService(db, sibling, siblingAudit, product);
        var siblingSales = new PestCommercial(db, sibling, siblingAudit, product, new PestMonitoring(db, sibling, siblingAudit, product, siblingWork), siblingWork);
        Assert.Empty((await new PestReports(db, sibling, siblingAudit, product, siblingSales).ReadOriginsAsync(filter, 1, true, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => siblingSales.ConversationsAsync(lead, false, 1, ct));

        var admin = await SignIn(db, "admin", access.CompanyId, access.BranchId);
        var grant = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id && row.BranchId == admin.BranchId, ct);
        grant.Permissions = grant.Permissions.Where(permission => permission != Permission.Finance).ToArray();
        await db.SaveChangesAsync(ct);
        admin = await SignIn(db, "admin", access.CompanyId, access.BranchId);
        var restrictedAudit = new AccessService(db, admin);
        var restrictedWork = new WorkService(db, admin, restrictedAudit, product);
        var restrictedSales = new PestCommercial(db, admin, restrictedAudit, product,
            new PestMonitoring(db, admin, restrictedAudit, product, restrictedWork), restrictedWork);
        var restricted = await new PestReports(db, admin, restrictedAudit, product, restrictedSales).ReadOriginsAsync(filter, 1, true, ct);
        Assert.False(restricted.Finance);
        Assert.Null(restricted.Totals.Billed);
        Assert.Null(restricted.Totals.Quotes);
        var restrictedLead = restricted.Rows.Single(row => row.Id == lead);
        Assert.Null(restrictedLead.QuoteId);
        Assert.Null(restrictedLead.ApprovedValue);
        Assert.Equal(detailRow.FirstAppointment, restrictedLead.FirstAppointment);
    }
}
