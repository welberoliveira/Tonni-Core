using System.Data;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalWeeklyReportUsesConfirmedDatesAndRestrictsBranchAndCash()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = (await SignIn(db, "tecnico")).User.Id;
        var head = await SignIn(db, "admin");
        var branch = await new CompanyService(db, head, new(db, head)).AddBranchAsync("Filial fictícia semanal", "Contagem", ct);
        var admin = await SignIn(db, "admin", head.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente fictício semanal", null, "Rua fictícia", "", ""), ct);
        db.Memberships.Add(new() { CompanyId = head.CompanyId, BranchId = branch, AccountId = technician, Role = Roles.Technician,
            Permissions = [Permission.Operations, Permission.Reports, Permission.Finance] });
        await db.SaveChangesAsync(ct);

        var currentMonday = RentalManagementReports.WeekStart(RentalAvailability.Today);
        var monday = currentMonday.AddDays(-7);
        var sunday = monday.AddDays(-1);
        var tuesday = monday.AddDays(1);
        var work = new WorkService(db, admin, audit, product);
        var assigned = await work.CreateAsync(new("Locação atribuída fictícia", client, technician, sunday), ct);
        var other = await work.CreateAsync(new("Locação sem atribuição fictícia", client, null, monday), ct);
        db.Reservations.AddRange(Unit(assigned, "T-01"), Unit(assigned, "T-02"), Unit(other, "T-03"));
        db.WorkEvents.AddRange(
            Event(assigned, RentalDeliveries.StageKey, sunday.AddDays(-1), 2, held: true),
            Event(assigned, RentalDeliveries.StageKey, sunday, 2),
            Event(assigned, RentalDeliveries.StageKey, monday, 2),
            Event(other, RentalDeliveries.StageKey, monday, 1),
            Event(assigned, WorkService.RentalReturnStage, monday, 1),
            Event(assigned, WorkService.RentalReturnStage, tuesday, 1, held: true),
            Event(other, WorkService.RentalReturnStage, tuesday, 1));
        await db.SaveChangesAsync(ct);

        var cash = new WorkshopCash(db, admin, audit, product);
        await cash.SaveAsync(null, new(Guid.NewGuid(), sunday, WorkshopCash.EntryIn, "Receita fictícia", "", 90m), ct);
        await cash.SaveAsync(null, new(Guid.NewGuid(), monday, WorkshopCash.EntryOut, "Despesa fictícia", "", 20m), ct);
        var service = RentalReports(db, admin, product);
        Task<RentalManagementReport> Read(RentalManagementReports reports, DateOnly? start, DateOnly? end, bool amounts = true) =>
            reports.ReadAsync(RentalManagementReports.WeeklyReport, start, end, null, null, null, true, ct, includeAmounts: amounts);

        var weekly = await Read(service, sunday, tuesday);
        Assert.Equal(new object?[] { sunday, sunday, 1, 2, 0, 0 }, weekly.Sections[0].Rows[0].Cells);
        Assert.Equal(new object?[] { monday, tuesday, 1, 1, 2, 2 }, weekly.Sections[0].Rows[1].Cells);
        Assert.Equal(new object?[] { sunday, sunday, 90m, 0m, 90m }, weekly.Sections[1].Rows[0].Cells);
        Assert.Equal(new object?[] { monday, tuesday, 0m, 20m, -20m }, weekly.Sections[1].Rows[1].Cells);
        Assert.Contains("90,00", Encoding.UTF8.GetString(RentalManagementReportOutput.Csv(weekly)));
        Assert.Contains("90,00", Encoding.Latin1.GetString(RentalManagementReportOutput.Pdf(weekly)));
        var defaults = (await Read(service, null, null)).Filter;
        Assert.Equal((monday, currentMonday.AddDays(-1)), (defaults.From, defaults.To));
        Assert.Single((await Read(service, sunday, tuesday, false)).Sections);

        var tech = await SignIn(db, "tecnico", head.CompanyId, branch);
        var own = Assert.Single((await Read(RentalReports(db, tech, product), sunday, tuesday)).Sections);
        Assert.Equal(new object?[] { monday, tuesday, 0, 0, 1, 1 }, own.Rows[1].Cells);
        var elsewhere = await SignIn(db, "admin", head.CompanyId, head.BranchId);
        var outside = await Read(RentalReports(db, elsewhere, product), sunday, tuesday);
        Assert.All(outside.Sections[0].Rows, row => Assert.Equal(new object?[] { 0, 0, 0, 0 }, row.Cells.Skip(2)));

        Reservation Unit(Guid order, string code) => new() { CompanyId = head.CompanyId, BranchId = branch, OrderId = order,
            Asset = code, Starts = sunday, Ends = tuesday };
        WorkEvent Event(Guid order, string stage, DateOnly day, int quantity, bool held = false) => new() { CompanyId = head.CompanyId,
            BranchId = branch, OrderId = order, Stage = stage, ActorId = admin.User.Id, Held = held, OperationId = Guid.NewGuid(),
            Created = DateTimeOffset.UtcNow, ResultVersion = 1,
            Values = JsonSerializer.Serialize(new { data = day.ToString("yyyy-MM-dd"), quantidade = quantity.ToString() }) };
    }

    [Fact]
    public async Task RentalReportFavoritesArePrivateToTheAccountAndBranchAndFollowCurrentPermissions()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = (await SignIn(db, "tecnico")).User.Id;
        var head = await SignIn(db, "admin");
        var branch = await new CompanyService(db, head, new(db, head)).AddBranchAsync("Filial fictícia de favoritos", "Contagem", ct);
        var admin = await SignIn(db, "admin", head.CompanyId, branch);
        var member = new Membership { CompanyId = head.CompanyId, BranchId = branch, AccountId = technician, Role = Roles.Technician,
            Permissions = [Permission.Operations, Permission.Reports] };
        db.Memberships.Add(member);
        await db.SaveChangesAsync(ct);
        const string view = RentalManagementReports.WeeklyReport;

        var adminReports = RentalReports(db, admin, product);
        await adminReports.SetFavoriteAsync(view, true, ct);
        await adminReports.SetFavoriteAsync(view, true, ct);
        Assert.Equal(new[] { view }, await adminReports.FavoritesAsync(ct));
        await Assert.ThrowsAsync<MissingRecord>(() => adminReports.SetFavoriteAsync("relatorio-inexistente", true, ct));
        var elsewhere = await SignIn(db, "admin", head.CompanyId, head.BranchId);
        Assert.Empty(await RentalReports(db, elsewhere, product).FavoritesAsync(ct));

        var tech = await SignIn(db, "tecnico", head.CompanyId, branch);
        var own = RentalReports(db, tech, product);
        Assert.Empty(await own.FavoritesAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => own.SetFavoriteAsync(RentalManagementReports.Dre, true, ct));
        await own.SetFavoriteAsync(view, true, ct);

        member.Permissions = [Permission.Reports];
        await db.SaveChangesAsync(ct);
        tech = await SignIn(db, "tecnico", head.CompanyId, branch);
        own = RentalReports(db, tech, product);
        Assert.Empty(await own.FavoritesAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => own.SetFavoriteAsync(view, false, ct));
        member.Permissions = [Permission.Operations, Permission.Reports];
        await db.SaveChangesAsync(ct);
        tech = await SignIn(db, "tecnico", head.CompanyId, branch);
        own = RentalReports(db, tech, product);
        Assert.Equal(new[] { view }, await own.FavoritesAsync(ct));
        await own.SetFavoriteAsync(view, false, ct);
        await own.SetFavoriteAsync(view, false, ct);
        Assert.Empty(await own.FavoritesAsync(ct));
        admin = await SignIn(db, "admin", head.CompanyId, branch);
        Assert.Equal(new[] { view }, await RentalReports(db, admin, product).FavoritesAsync(ct));
    }
}
