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
    public async Task RentalOperationalReportsUseActualHandoffsAndSeparateIdentifiedAndLegacyReturns()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = (await SignIn(db, "tecnico")).User.Id;
        var head = await SignIn(db, "admin");
        var branch = await new CompanyService(db, head, new(db, head)).AddBranchAsync("Filial fictícia de indicadores de frota", "Contagem", ct);
        var access = await SignIn(db, "admin", head.CompanyId, branch);
        var company = head.CompanyId;
        var audit = new AccessService(db, access);
        var customer = await new CompanyService(db, access, audit).AddClientAsync(new("Cliente fictício do acervo", null, "Rua fictícia", "", ""), ct);
        var today = RentalAvailability.Today;
        var start = today.AddDays(-5);
        var deadline = today.AddDays(-2);
        var back = today.AddDays(-1);
        var catalog = new CatalogService(db, access, audit, product);
        var work = new WorkService(db, access, audit, product);
        db.Memberships.Add(new Membership { CompanyId = company, BranchId = branch, AccountId = technician,
            Role = Roles.Technician, Permissions = [Permission.Operations, Permission.Reports] });
        var construction = new RentalAssetCategory { CompanyId = company, BranchId = branch, Name = "Construção" };
        db.RentalAssetCategories.Add(construction);
        await db.SaveChangesAsync(ct);
        var asset = await Equipment("BT-01", "Betoneira", "Categoria anterior", construction.Id);
        await Equipment("BT-02", "Betoneira", "Construção");
        await Equipment("FU-01", "Furadeira", "Ferramentas");
        await Equipment("MA-01", "Martelete", "Ferramentas");
        await Equipment("ES-01", "Escada", "Acesso");
        await Equipment("AN-01", "Andaime", "Acesso");

        var main = await Lease("Saída com duas unidades", deadline, ["BT-01", "BT-02"], technician);
        var received = Entry(main, WorkService.RentalReturnStage, back, 1);
        var knownUnit = await db.Reservations.SingleAsync(row => row.OrderId == main && row.Asset == "BT-01", ct);
        db.WorkEvents.Add(received);
        db.RentalReturnedUnits.Add(new RentalReturnedUnit { Id = knownUnit.Id, CompanyId = company, BranchId = branch, OrderId = main,
            ReturnEventId = received.Id, ExpectedOn = deadline, ReturnedOn = back });
        db.WorkEvents.Add(Entry(main, WorkService.RentalReturnStage, back, 1, held: true));

        var old = await Lease("Devolução antiga homogênea", today.AddDays(-3), ["FU-01"]);
        db.WorkEvents.Add(Entry(old, WorkService.RentalReturnStage, back, 1));
        var mixed = await Lease("Devolução antiga de vários produtos", deadline, ["MA-01", "ES-01"]);
        db.WorkEvents.Add(Entry(mixed, WorkService.RentalReturnStage, back, 1));
        await Lease("Saída sem aprovação", deadline, ["AN-01"], held: true);
        var quote = new RentalQuote { Id = Guid.NewGuid(), CompanyId = company, BranchId = branch, ClientUnitId = customer, OwnerId = access.User.Id,
            OrderId = main, Title = "Orçamento fictício", Starts = start, Ends = deadline, State = RentalQuotes.Approved,
            Total = 72m, Created = DateTimeOffset.UtcNow,
            Snapshot = JsonSerializer.Serialize(new RentalQuoteSnapshot(
                [new(asset, "BT-01", "Betoneira", Guid.NewGuid(), "TP-001", 1, start, new(3, 3, [], 72m, 0m))],
                72m, 0m, null, 0m, RentalQuotes.FixedDiscount, 0m, 0m, 72m)) };
        db.RentalQuotes.Add(quote);
        await db.SaveChangesAsync(ct);
        db.RentalBookings.Add(new RentalBooking { Id = Guid.NewGuid(), CompanyId = company, BranchId = branch, ClientUnitId = customer, OwnerId = access.User.Id,
            OrderId = main, QuoteId = quote.Id, Starts = start.AddDays(-1), Ends = deadline, Confirmed = DateTimeOffset.UtcNow,
            Created = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);

        var reports = RentalReports(db, access, product);
        async Task<RentalManagementReport> Read(string view, DateOnly from, DateOnly to) =>
            await reports.ReadAsync(view, from, to, null, null, null, false, ct);

        var started = await Read(RentalManagementReports.Started, start, start);
        Assert.Equal(new object?[] { 3, 5 }, Assert.Single(started.Sections[0].Rows).Cells);
        Assert.Empty((await Read(RentalManagementReports.Started, start.AddDays(-1), start.AddDays(-1))).Sections[1].Rows);
        Assert.Contains(started.Sections[1].Rows, row => row.Path == $"/ordens/{main:D}");

        var ranking = await Read(RentalManagementReports.Popular, start, start);
        Assert.Equal(new object?[] { "Betoneira", "Construção", 2, 1, 1, 72m, null }, ranking.Sections[0].Rows[0].Cells);
        Assert.DoesNotContain(ranking.Sections[0].Rows, row => Equals(row.Cells[0], "Andaime"));

        var occupancy = await Read(RentalManagementReports.Occupancy, start, start);
        Assert.Equal(today, occupancy.Filter.To);
        Assert.Equal(new object?[] { "Betoneira", "Construção", 2, 1, 0 }, Find(occupancy, "Betoneira").Cells.Take(5));
        Assert.Equal(0, Find(occupancy, "Furadeira").Cells[3]);
        Assert.Equal(0, Find(occupancy, "Andaime").Cells[3]);
        Assert.Equal(1, Find(occupancy, "Martelete").Cells[4]);
        Assert.Null(Find(occupancy, "Escada").Cells[5]);

        var durations = await Read(RentalManagementReports.Duration, back, back);
        Assert.Equal(new object?[] { "Construção", 1, "4,0" }, Find(durations, "Construção").Cells);
        Assert.Equal(new object?[] { "Ferramentas", 1, "4,0" }, Find(durations, "Ferramentas").Cells);
        Assert.Equal(1, Assert.Single(durations.Sections[1].Rows).Cells[0]);

        var delays = await Read(RentalManagementReports.LateReturns, today.AddDays(-3), deadline);
        Assert.Equal(new object?[] { 3, 2, 3, 0 }, Assert.Single(delays.Sections[0].Rows).Cells);
        Assert.Contains(delays.Sections[1].Rows, row => row.Path == $"/ordens/{main:D}"
            && Equals(row.Cells[3], 1) && Equals(row.Cells[4], 1) && Equals(row.Cells[6], 2));
        Assert.Contains("Betoneira", Encoding.UTF8.GetString(RentalManagementReportOutput.Csv(ranking)));
        Assert.Contains("Betoneira", Encoding.Latin1.GetString(RentalManagementReportOutput.Pdf(ranking)));

        var tech = await SignIn(db, "tecnico", company, branch);
        var limited = RentalReports(db, tech, product);
        var techRows = await limited.ReadAsync(RentalManagementReports.Started, start, start, null, null, null, false, ct);
        Assert.Equal($"/ordens/{main:D}", Assert.Single(techRows.Sections[1].Rows).Path);
        var techRanking = await limited.ReadAsync(RentalManagementReports.Popular, start, start, null, null, null, true, ct);
        Assert.Equal(4, techRanking.Sections[0].Columns.Count);
        Assert.Equal("Betoneira", Assert.Single(techRanking.Sections[0].Rows).Cells[0]);
        await Assert.ThrowsAsync<AccessDenied>(() => limited.ReadAsync(RentalManagementReports.Occupancy, null, null, null, null, null, true, ct));
        var elsewhere = await SignIn(db, "admin", company, head.BranchId);
        var outside = await RentalReports(db, elsewhere, product).ReadAsync(RentalManagementReports.Started, start, start, null, null, null, false, ct);
        Assert.All(outside.Sections[1].Rows, row => Assert.NotEqual($"/ordens/{main:D}", row.Path));
        await tx.RollbackAsync(ct);

        async Task<Guid> Equipment(string code, string name, string category, Guid? currentCategory = null)
        {
            var id = await catalog.CreateAsync(new(code, name, "Equipamento fictício", null, null), ct);
            db.RentalAssetProfiles.Add(new RentalAssetProfile { Id = id, CompanyId = company, BranchId = branch,
                Category = category, AssetCategoryId = currentCategory });
            await db.SaveChangesAsync(ct);
            return id;
        }

        async Task<Guid> Lease(string title, DateOnly due, string[] codes, Guid? assigned = null, bool held = false)
        {
            var id = await work.CreateAsync(new(title, customer, assigned, today), ct);
            db.WorkEvents.Add(Entry(id, RentalDeliveries.StageKey, start, codes.Length, held));
            db.Reservations.AddRange(codes.Select(code => new Reservation { CompanyId = company, BranchId = branch,
                OrderId = id, Asset = code, Starts = start.AddDays(-1), Ends = due }));
            await db.SaveChangesAsync(ct);
            return id;
        }

        WorkEvent Entry(Guid order, string stage, DateOnly day, int quantity, bool held = false) => new()
        {
            CompanyId = company, BranchId = branch, OrderId = order, ActorId = access.User.Id, OperationId = Guid.NewGuid(),
            Stage = stage, Created = DateTimeOffset.UtcNow, Held = held, ResultVersion = 1,
            Values = JsonSerializer.Serialize(new { data = day.ToString("yyyy-MM-dd"), quantidade = quantity.ToString() })
        };

        static RentalReportRow Find(RentalManagementReport report, string title) =>
            Assert.Single(report.Sections[0].Rows, row => Equals(row.Cells[0], title));
    }
}
