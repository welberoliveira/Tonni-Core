using System.Data;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalReturnDirectoryKeepsPendingBalancesAndCountsReceiptsByActualDate()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var techId = (await SignIn(db, "tecnico")).User.Id;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var directory = Service(admin);
        var marker = "DEV-TST-" + Guid.NewGuid().ToString("N")[..8];
        var taxId = string.Concat(Guid.NewGuid().ToString("N").Select(ch => (char)('0' + ch % 10)))[..14];
        var client = await company.AddClientAsync(new("Cliente " + marker, taxId, "Endereço fictício", "", ""), ct);
        var today = RentalAvailability.Today;
        if (!await db.Memberships.AnyAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId && row.AccountId == techId, ct))
        {
            db.Memberships.Add(new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = techId,
                Role = Roles.Technician, Permissions = [Permission.Operations] });
            await db.SaveChangesAsync(ct);
        }

        var partial = await AddOrderAsync("Devolução parcial", today.AddDays(-2), 3, techId);
        var completed = await AddOrderAsync("Devolução recebida", today, 2, null);
        var dueToday = await AddOrderAsync("Previsão para hoje", today, 3, null);
        var future = await AddOrderAsync("Previsão futura", today.AddDays(2), 1, null);
        await AddOrderAsync("Sem retirada", today, 1, null, handedOff: false);
        await new CatalogService(db, admin, audit, product).CreateAsync(new(marker + "-0", "Compactador " + marker, "Equipamento fictício", null, null), ct);

        db.WorkEvents.AddRange(Entry(partial, WorkService.RentalReturnStage, today.AddDays(-1), 1), Entry(partial, WorkService.RentalReturnStage, today, 1),
            Entry(completed, WorkService.RentalReturnStage, today, 1), Entry(completed, WorkService.RentalReturnStage, today, 1),
            Entry(dueToday, WorkService.RentalReturnStage, today, 3, held: true));
        await db.SaveChangesAsync(ct);

        var all = await directory.ListReturnsAsync(new(marker, null, null, null), ct);
        Assert.Equal(new(3, 2, 2), all.Counts);
        Assert.Equal(4, all.Rows.Count);
        Assert.Equal(partial, all.Rows[0].Order);
        Assert.Contains(all.Rows, row => row.Order == future && row.Status == "Pendente");
        Assert.Contains(all.Rows, row => row.Order == dueToday && row.Remaining == 3 && row.ReceivedToday == 0);
        var actual = await directory.ListReturnsAsync(new("Compactador " + marker, RentalDeliveries.ReceivedToday, null, null), ct);
        Assert.Equal(2, actual.Rows.Count);
        Assert.Contains(actual.Rows, row => row.Order == partial && row.ReceivedToday == 1 && row.ReceivedInPeriod == 2 && row.Remaining == 1);
        Assert.Contains(actual.Rows, row => row.Order == completed && row.ReceivedToday == 2 && row.Remaining == 0 && row.Status == "Recebida");
        var document = $"{taxId[..2]}.{taxId[2..5]}.{taxId[5..8]}/{taxId[8..12]}-{taxId[12..]}";
        var deadlines = await directory.ListReturnsAsync(new(document, RentalDeliveries.DueOrLate, today, today), ct);
        Assert.Equal(new(1, 2, 1), deadlines.Counts);
        Assert.Equal(dueToday, Assert.Single(deadlines.Rows).Order);
        var yesterday = today.AddDays(-1);
        var past = await directory.ListReturnsAsync(new(marker + "-0", RentalDeliveries.ReceivedReturn, yesterday, yesterday), ct);
        Assert.Equal(new(0, 0, 0), past.Counts);
        var historic = Assert.Single(past.Rows);
        Assert.Equal(partial, historic.Order);
        Assert.Equal(yesterday, historic.LastReceived);
        Assert.Equal(1, historic.ReceivedInPeriod);
        Assert.Equal(1, historic.Remaining);
        await Assert.ThrowsAsync<InvalidData>(() => directory.ListReturnsAsync(new(marker, null, today, yesterday), ct));

        var otherBranch = await company.AddBranchAsync("Outra filial fictícia", "Belo Horizonte", ct);
        var otherAdmin = await SignIn(db, "admin", admin.CompanyId, otherBranch);
        Assert.Empty((await Service(otherAdmin).ListReturnsAsync(new(marker, null, null, null), ct)).Rows);
        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var assigned = await Service(technician).ListReturnsAsync(new(marker, null, null, null), ct);
        Assert.Equal(new(1, 1, 1), assigned.Counts);
        Assert.Equal(partial, Assert.Single(assigned.Rows).Order);

        RentalDeliveries Service(Access access)
        {
            var log = new AccessService(db, access);
            return new(db, access, log, product, new(db, access, log, product), new(db, access, log, product, new EphemeralDataProtectionProvider()));
        }

        async Task<Guid> AddOrderAsync(string title, DateOnly due, int quantity, Guid? assignedTo, bool handedOff = true)
        {
            var order = await work.CreateAsync(new(title, client, assignedTo, today.AddDays(1)), ct);
            db.WorkEvents.Add(Entry(order, handedOff ? RentalDeliveries.StageKey : "contratos", today.AddDays(-6), 0));
            for (var index = 0; index < quantity; index++)
                db.Reservations.Add(new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = order,
                    Asset = $"{marker}-{index}", Starts = due.AddDays(-5), Ends = due });
            await db.SaveChangesAsync(ct);
            return order;
        }

        WorkEvent Entry(Guid order, string stage, DateOnly day, int quantity, bool held = false) => new()
        {
            CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = order, ActorId = admin.User.Id, OperationId = Guid.NewGuid(),
            ResultVersion = 1, Held = held, Stage = stage, Created = DateTimeOffset.UtcNow,
            Values = JsonSerializer.Serialize(new { data = day.ToString("yyyy-MM-dd"), quantidade = quantity.ToString() })
        };
    }
}
