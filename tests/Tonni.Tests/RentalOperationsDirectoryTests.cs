using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalOperationsDirectoryCountsPhysicalReturnsAndScopesQuotes()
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
        var marker = $"Carteira fictícia {Guid.NewGuid():N}";
        var document = string.Concat(Guid.NewGuid().ToString("N").Select(ch => (char)('0' + ch % 10)))[..14];
        var clientId = await company.AddClientAsync(new(marker, document, "Endereço fictício", "", ""), ct);
        var today = RentalAvailability.Today;
        var now = DateTimeOffset.UtcNow;
        var membership = await db.Memberships.SingleOrDefaultAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId
            && row.AccountId == techId, ct);
        if (membership is null)
        {
            membership = new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = techId, Role = Roles.Technician };
            db.Memberships.Add(membership);
        }
        membership.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);

        var due = await CreateContractAsync("hoje", today, true, techId, 2);
        var overdue = await CreateContractAsync("atrasada", today.AddDays(-1), true, null, 1);
        var returned = await CreateContractAsync("devolvida", today.AddDays(-1), true, null, 1);
        var waiting = await CreateContractAsync("aguarda retirada", today, false, null, 1);
        var proposal = AddQuote("proposta", null, RentalQuotes.Presented);
        AddQuote("convertida", due, RentalQuotes.Approved);
        AddQuote("recusada", null, RentalQuotes.Declined);
        for (var i = 0; i < RentalAvailability.PageSize; i++) AddQuote($"rascunho {i}", null, RentalQuotes.Draft);
        db.WorkEvents.Add(Event(due, "devolucoes", 1));
        db.WorkEvents.Add(Event(due, "devolucoes", 1, held: true));
        db.WorkEvents.Add(Event(returned, "devolucoes", 1));
        await db.SaveChangesAsync(ct);

        var directory = Service(admin);
        var list = await directory.ListAsync(new(marker, null, null, null), ct);
        Assert.Equal(new(2, RentalAvailability.PageSize + 1, 1, 1), list.Counts);
        Assert.Contains(list.Rows, row => row.Id == waiting && row.Status == "Aguardando retirada");
        Assert.Contains(list.Rows, row => row.Id == returned && row.Status == "Devolvida" && row.Remaining == 0);
        Assert.True(list.More);
        var nextPage = await directory.ListAsync(new(marker, null, null, null, 2), ct);
        Assert.Equal(5, nextPage.Rows.Count);
        Assert.All(nextPage.Rows, row => Assert.True(row.IsQuote));
        Assert.Contains(list.Rows.Concat(nextPage.Rows), row => row.Id == proposal);
        Assert.DoesNotContain(nextPage.Rows, row => list.Rows.Any(first => first.Id == row.Id));
        Assert.False(nextPage.More);
        var masked = $"{document[..2]}.{document[2..5]}.{document[5..8]}/{document[8..12]}-{document[12..]}";
        var todayRow = Assert.Single((await directory.ListAsync(new(masked, RentalOperationsDirectory.DueToday, today, today), ct)).Rows);
        Assert.Equal(due, todayRow.Id);
        Assert.Equal(1, todayRow.Remaining);
        var late = Assert.Single((await directory.ListAsync(new(marker, RentalOperationsDirectory.Overdue, null, null), ct)).Rows);
        Assert.Equal(overdue, late.Id);
        Assert.Equal(late, Assert.Single((await directory.ListAsync(new(late.Code.ToLowerInvariant(), null, null, null), ct)).Rows));
        Assert.Empty((await directory.ListAsync(new(marker, null, today.AddDays(5), null), ct)).Rows);
        await Assert.ThrowsAsync<InvalidData>(() => directory.ListAsync(new(marker, null, today, today.AddDays(-1)), ct));

        var otherBranch = await company.AddBranchAsync("Filial fictícia sem locações", "Belo Horizonte", ct);
        var otherAdmin = await SignIn(db, "admin", admin.CompanyId, otherBranch);
        Assert.Empty((await Service(otherAdmin).ListAsync(new(marker, null, null, null), ct)).Rows);

        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var technicianDirectory = Service(technician);
        var assigned = await technicianDirectory.ListAsync(new(marker, null, null, null), ct);
        Assert.Equal(new(1, null, 1, 0), assigned.Counts);
        Assert.Equal(due, Assert.Single(assigned.Rows).Id);
        await Assert.ThrowsAsync<AccessDenied>(() => technicianDirectory.ListAsync(new(null, RentalOperationsDirectory.Quotes, null, null), ct));

        RentalOperationsDirectory Service(Access actor)
        {
            var log = new AccessService(db, actor);
            var directoryWork = new WorkService(db, actor, log, product);
            var directoryCompany = new CompanyService(db, actor, log);
            var pricing = new RentalPricing(db, actor, log, product);
            var quotes = new RentalQuotes(db, actor, log, directoryWork, directoryCompany, pricing);
            return new(db, actor, log, new(db, actor, log, product, directoryWork, directoryCompany, quotes, pricing), quotes);
        }

        async Task<Guid> CreateContractAsync(string title, DateOnly ends, bool handoff, Guid? assigned, int units)
        {
            var order = await work.CreateAsync(new(title, clientId, assigned, today), ct);
            db.WorkEvents.Add(Event(order, handoff ? "saidas" : "contratos"));
            for (var i = 0; i < units; i++)
                db.Reservations.Add(new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = order,
                    Asset = $"{marker}-{title}-{i}", Starts = ends.AddDays(-2), Ends = ends });
            await db.SaveChangesAsync(ct);
            return order;
        }

        WorkEvent Event(Guid order, string stage, int? quantity = null, bool held = false) => new()
        {
            CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = order, ActorId = admin.User.Id, Stage = stage,
            OperationId = Guid.NewGuid(), Created = now, Held = held, ResultVersion = 1,
            Values = quantity is int amount ? JsonSerializer.Serialize(new { quantidade = amount.ToString(), data = today.ToString("yyyy-MM-dd") }) : "{}"
        };

        Guid AddQuote(string title, Guid? order, string state)
        {
            var id = Guid.NewGuid();
            db.RentalQuotes.Add(new() { Id = id, CompanyId = admin.CompanyId, BranchId = admin.BranchId, ClientUnitId = clientId,
                OwnerId = admin.User.Id, OrderId = order, Title = title, Starts = today, Ends = today.AddDays(1), State = state,
                Created = now, Snapshot = "{}" });
            return id;
        }
    }
}
