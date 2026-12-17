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
    public async Task ClimateDeadlinesCombineCurrentSourcesWithStablePagingAndInheritedPermissions()
    {
        var product = Products.Find("climatizacao")!;
        var ct = CancellationToken.None;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var tech = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", tech.CompanyId, tech.BranchId);
        var actual = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var day = actual.AddDays(2);
        var clock = new ClimateTodayTestClock(ClimateAgenda.StartOfLocalDay(day).AddHours(11));
        var (panel, pmoc, plans, aftercare, commercial, visits) = Services(admin);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var marker = fixture.Unique;
        var e = fixture.Assets[0];
        var month = 1;

        var contract = await plans.SaveContractAsync(null, new(Guid.NewGuid(), fixture.Client,
            "Contrato " + marker, "Escopo fictício", actual, day, month, null, [e]), ct);
        var expiredContract = await plans.SaveContractAsync(null, new(Guid.NewGuid(), fixture.Client,
            "Contrato arquivado " + marker, "Escopo fictício", actual, day, month, null, [e]), ct);
        await plans.SetContractActiveAsync(expiredContract, false, 1, ct);

        var quoteInput = new ClimateQuoteInput(Guid.NewGuid(), fixture.Client, null, null, "Proposta " + marker, null,
            [new("Serviço", "Visita de teste", 1, 150)], 0, 0, actual, "Pix", null, null, null,
            ClimateCommercial.WorkOrderDestination, null, null, false);
        var quote = await commercial.SaveQuoteAsync(null, quoteInput, ct);
        var edge = await commercial.SaveQuoteAsync(null, quoteInput with { Operation = Guid.NewGuid(), ValidUntil = day.AddDays(7) }, ct);
        var beyond = await commercial.SaveQuoteAsync(null, quoteInput with { Operation = Guid.NewGuid(), ValidUntil = day.AddDays(8) }, ct);
        var cancelled = await commercial.SaveQuoteAsync(null, quoteInput with { Operation = Guid.NewGuid() }, ct);
        await commercial.DecideAsync(cancelled, new(1, ClimateCommercial.Cancelled, "Cancelamento fictício"), ct);

        var ownRoutines = new List<Guid>();
        for (var index = 0; index < 11; index++)
            ownRoutines.Add(await plans.SaveRoutineAsync(null, new(Guid.NewGuid(), e, null, tech.User.Id,
                $"Rotina {index:00} {marker}", "Inspeção fictícia", day.AddDays(1), month), ct));
        var assignedToAdmin = await plans.SaveRoutineAsync(null, new(Guid.NewGuid(), e, null, admin.User.Id,
            "Rotina de outro técnico " + marker, "Inspeção fictícia", day.AddDays(1), month), ct);
        var outsideTerm = await plans.SaveRoutineAsync(null, new(Guid.NewGuid(), e, contract, admin.User.Id,
            "Rotina no contrato " + marker, "Inspeção fictícia", day, month), ct);
        var sameDate = await plans.RoutineAsync(outsideTerm, ct);
        await plans.SetRoutineActiveAsync(outsideTerm, false, sameDate.Version, ct);
        var used = await visits.SaveAsync(null, new(Guid.NewGuid(), fixture.Client, e, actual.AddDays(-3), new(10, 0),
            "Corretiva", tech.User.Id, null, "Reparo fictício", null, null, null, null,
            Repair: new(fixture.Place, "Desgaste fictício", [])), [], ct);
        var warranty = await aftercare.SaveAsync(null, new(Guid.NewGuid(), used, "Garantia " + marker, actual, 6, "Condição fictícia"), ct);
        await aftercare.IssueAsync(warranty, 1, ct);
        var otherOrder = await visits.SaveAsync(null, new(Guid.NewGuid(), fixture.Client, e, actual.AddDays(-2), new(10, 0),
            "Corretiva", admin.User.Id, null, "Reparo de outro técnico", null, null, null, null,
            Repair: new(fixture.Place, "Desgaste fictício", [])), [], ct);
        var otherWarranty = await aftercare.SaveAsync(null, new(Guid.NewGuid(), otherOrder, "Garantia restrita " + marker, actual, 6, "Condição fictícia"), ct);
        await aftercare.IssueAsync(otherWarranty, 1, ct);

        var pmocInput = new ClimateSitePmocInput(Guid.NewGuid(), 0, fixture.Client, fixture.Place,
            new("Predial e comercial", "Responsável fictício", "Preposto", null, "Profissional fictício",
                "Registro de teste", "Documento de teste", actual, day.AddDays(2), "Orientações fictícias", null, [e]));
        var draft = await pmoc.SaveAsync(null, pmocInput, ct);
        Assert.Empty((await panel.ReadAsync(new(marker, ClimateDeadlines.Pmoc, Days: 7), ct)).Rows);
        var ready = await pmoc.PreviewAsync(draft, ct);
        Assert.True(ready.Ready, string.Join(", ", ready.Pending));
        var edition = await pmoc.IssueAsync(draft, new(Guid.NewGuid(), ready.Version, ready.Digest), ct);
        var latest = await pmoc.ReadAsync(draft, 1, ct);
        await pmoc.SaveAsync(draft, pmocInput with { Version = latest.Plan.Version,
            Data = pmocInput.Data! with { ValidUntil = day.AddDays(50) } }, ct);

        var page = await panel.ReadAsync(new(marker, Days: 7, Size: 10), ct);
        Assert.Equal(day, page.Today);
        Assert.Equal(day.AddDays(7), page.Until);
        Assert.Equal((18, 1, 1, 16, 2), (page.Total, page.Overdue, page.DueToday, page.Upcoming, page.Pages));
        Assert.Equal(contract, page.Rows.First().Id);
        var following = await panel.ReadAsync(page.Filter with { Page = 2 }, ct);
        Assert.Empty(page.Rows.Select(row => row.Id).Intersect(following.Rows.Select(row => row.Id)));
        var visible = page.Rows.Concat(following.Rows).ToArray();
        Assert.Contains(visible, row => row.Id == edge && row.Due == page.Until);
        Assert.DoesNotContain(visible, row => row.Id == beyond || row.Id == cancelled || row.Id == expiredContract || row.Id == outsideTerm);
        var overdue = await panel.ReadAsync(new(marker, State: ClimateDeadlines.Overdue, Days: 7), ct);
        Assert.Equal(quote, Assert.Single(overdue.Rows).Id);
        var pmocRow = Assert.Single((await panel.ReadAsync(new(marker, ClimateDeadlines.Pmoc, Days: 7), ct)).Rows);
        Assert.Equal((draft, day.AddDays(2)), (pmocRow.Id, pmocRow.Due));
        Assert.Equal("/pmoc/" + draft.ToString("D"), pmocRow.Path);
        Assert.Equal(draft, Assert.Single((await panel.ReadAsync(new(pmocRow.Code), ct)).Rows).Id);
        await Assert.ThrowsAsync<InvalidData>(() => panel.ReadAsync(new(Days: 2), ct));

        var grant = await db.Memberships.SingleAsync(row => row.AccountId == tech.User.Id && row.BranchId == admin.BranchId, ct);
        grant.Permissions = [Permission.Operations, Permission.Reports];
        await db.SaveChangesAsync(ct);
        var staff = Services(await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId)).Panel;
        var staffPage = await staff.ReadAsync(new(marker, Days: 7), ct);
        Assert.DoesNotContain(staffPage.Rows, row => row.Id == otherWarranty || row.Id == assignedToAdmin || row.Id == contract || row.Id == quote);
        Assert.Contains(staffPage.Rows, row => row.Id == warranty);
        Assert.Contains(staffPage.Rows, row => row.Id == draft);
        Assert.Equal(ownRoutines.Order(), staffPage.Rows.Where(row => row.Category == ClimateDeadlines.Routine).Select(row => row.Id).Order());
        await Assert.ThrowsAsync<AccessDenied>(() => staff.ReadAsync(new(Category: ClimateDeadlines.Quote, Search: marker), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => staff.ReadAsync(new(Category: ClimateDeadlines.Contract), ct));
        grant.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        var field = Services(await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId)).Panel;
        Assert.DoesNotContain((await field.ReadAsync(new(marker), ct)).Rows, row => row.Id == draft);
        await Assert.ThrowsAsync<AccessDenied>(() => field.ReadAsync(new(Category: ClimateDeadlines.Pmoc), ct));

        var otherBranch = admin.Units.First(row => row.BranchId != admin.BranchId && row.Administrator && row.Can(Permission.Operations));
        var outside = Services(await SignIn(db, "admin", otherBranch.CompanyId, otherBranch.BranchId)).Panel;
        Assert.Empty((await outside.ReadAsync(new(marker), ct)).Rows);
        (panel, pmoc, plans, aftercare, commercial, visits) = Services(await SignIn(db, "admin", admin.CompanyId, admin.BranchId));
        latest = await pmoc.ReadAsync(draft, 1, ct);
        await pmoc.RevokeAsync(draft, edition, new(latest.Plan.Version, "Revogação fictícia"), ct);
        Assert.Empty((await panel.ReadAsync(new(marker, ClimateDeadlines.Pmoc), ct)).Rows);
        await tx.RollbackAsync(ct);

        (ClimateDeadlines Panel, ClimateSitePmocs Pmoc, ClimatePlans Plans, ClimateAftercare Aftercare,
            ClimateCommercial Commercial, ClimateVisitRegistration Visits) Services(Access scope)
        {
            var audit = new AccessService(db, scope);
            var work = new WorkService(db, scope, audit, product);
            var plan = new ClimatePlans(db, scope, audit, work, product);
            var site = new ClimateSitePmocs(db, scope, audit, product);
            var terms = new ClimateAftercare(db, scope, audit, product);
            var proposals = new ClimateCommercial(db, scope, audit, product, work, plan, new(db, scope, audit));
            var visits = new ClimateVisitRegistration(db, scope, audit, product, work, new FileVerification(null, 0, false));
            return (new(db, scope, audit, product, site, plan, terms, proposals, clock), site, plan, terms, proposals, visits);
        }
    }
}
