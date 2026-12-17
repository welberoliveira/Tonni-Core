using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ExtinguisherOrderDirectoryCombinesDateFiltersStatusAndTotalsWithoutLeakingBranchOrTechnicianData()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var sibling = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId && row.Administrator);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var schedule = new ExtinguisherSchedule(db, admin, audit, work, product);
        var clients = new CompanyService(db, admin, audit);
        var contacts = new ClientDirectory(db, admin, audit);
        var today = ExtinguisherBoard.Today;
        var tomorrow = today.AddDays(1);
        var stamp = "QA-ORD-" + Guid.NewGuid().ToString("N")[..8];
        var customer = await clients.AddClientAsync(new("Alfa " + stamp, null, "Rua fictícia", "", ""), ct);
        var otherCustomer = await clients.AddClientAsync(new("Beta " + stamp, null, "Rua B fictícia", "", ""), ct);
        var city = await contacts.SaveAddressAsync(null,
            new(customer, "Filial do cliente", "30123-000", "Rua fictícia", "8", "Centro", "Belo Horizonte", "MG"), ct);
        await contacts.SaveAddressAsync(null,
            new(customer, "A endereço preferencial da lista", "32000-000", "Rua sem número", "1", "Centro", "Contagem", "MG"), ct);
        await contacts.SaveAddressAsync(null,
            new(otherCustomer, "Endereço B", "34000-000", "Rua B", "2", "Centro", "Nova Lima", "MG"), ct);
        await contacts.SaveContactAsync(null, new(customer, "Contato fictício", null, null, "3133330100", "Telefone"), ct);

        var open = await Create("Vistoria", otherCustomer, admin.User.Id, 175.40m);
        var booked = await Create("Recarga", customer, technician.User.Id, 90m, city);
        var finished = await Create("Inspeção finalizada", customer, admin.User.Id, 500m);
        var archived = await Create("Cancelamento interno", customer, admin.User.Id, 1000m);
        await work.SetArchivedAsync(archived, true, 1, ct);
        var canceled = await Book(open, otherCustomer, today, 9, "Coleta", admin.User.Id);
        await schedule.CancelAsync(canceled, 1, ct);
        await Book(booked, customer, tomorrow, 10, "Coleta", technician.User.Id);
        await Book(booked, customer, tomorrow.AddDays(1), 10, "Entrega", technician.User.Id);
        await Book(finished, customer, tomorrow, 11, "Coleta", admin.User.Id);
        var midnight = today.ToDateTime(TimeOnly.MinValue);
        var localStart = new DateTimeOffset(midnight, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo").GetUtcOffset(midnight));
        await db.Orders.Where(row => row.Id == finished).ExecuteUpdateAsync(update => update
            .SetProperty(row => row.Created, localStart.AddMinutes(-1))
            .SetProperty(row => row.Closed, localStart.AddHours(12)), ct);
        db.WorkEvents.Add(new WorkEvent { CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = finished,
            OperationId = Guid.NewGuid(), ActorId = admin.User.Id, Stage = "cobranca", ResultVersion = 2, ResultStep = 1,
            Values = "{\"valor\":\"0.00\"}", Created = localStart.AddHours(12) });
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var service = Service(admin);
        var all = await service.ReadAsync(new(stamp, Sort: "valor-desc"), ct);
        Assert.Equal((3, 3, 265.40m, 265.40m / 3), (all.Total, all.Count, all.Amount, all.Average));
        Assert.Equal(new[] { open, booked, finished }, all.Rows.Select(row => row.Id));
        Assert.Equal([1, 1, 1, 1], all.Counts.Select(row => row.Count));
        Assert.Equal((0m, false, ExtinguisherOrderDirectory.Finished), (all.Rows[2].Amount, all.Rows[2].Estimated, all.Rows[2].Status));
        Assert.True(all.Rows[0].Estimated);
        var appointment = all.Rows[1];
        Assert.Equal((tomorrow, "Belo Horizonte", 90m), (appointment.Scheduled, appointment.City, appointment.Amount));
        Assert.Equal("3133330100", Assert.Single(appointment.Phones!));
        Assert.Equal(ExtinguisherOrderDirectory.Scheduled, appointment.Status);
        Assert.Equal("Detalhe " + stamp + " Recarga", appointment.Description);
        Assert.Null(all.Rows[0].Scheduled);

        Assert.Equal(new[] { finished, booked, open }, (await service.ReadAsync(new(stamp, Sort: "cliente"), ct)).Rows.Select(row => row.Id));
        Assert.Equal(new[] { booked, finished, open }, (await service.ReadAsync(new(stamp, Sort: "cidade"), ct)).Rows.Select(row => row.Id));
        var createdToday = await service.ReadAsync(new(stamp, Creation: new(today, today)), ct);
        Assert.Equal(2, createdToday.Count);
        Assert.DoesNotContain(createdToday.Rows, row => row.Id == finished);
        var laterBooking = await service.ReadAsync(new(stamp, Booking: new(tomorrow.AddDays(1), tomorrow.AddDays(1))), ct);
        Assert.Equal(tomorrow.AddDays(1), Assert.Single(laterBooking.Rows).Scheduled);
        var finishedToday = await service.ReadAsync(new(stamp, Booking: new(tomorrow, tomorrow), Completion: new(today, today)), ct);
        Assert.Equal(finished, Assert.Single(finishedToday.Rows).Id);
        Assert.Empty((await service.ReadAsync(new(stamp, Booking: new(today, today)), ct)).Rows);
        var tab = await service.ReadAsync(new(stamp, ExtinguisherOrderDirectory.Scheduled, technician.User.Id), ct);
        Assert.Equal((booked, 90m, 90m, 1), (Assert.Single(tab.Rows).Id, tab.Amount, tab.Average, tab.Total));
        var archiveTab = await service.ReadAsync(new(stamp, ExtinguisherOrderDirectory.Archived), ct);
        Assert.Equal(archived, Assert.Single(archiveTab.Rows).Id);
        Assert.Equal(booked, Assert.Single((await service.ReadAsync(new(appointment.Code), ct)).Rows).Id);
        Assert.Equal(booked, Assert.Single((await service.ReadAsync(new("Detalhe " + stamp + " Recarga", Technician: technician.User.Id), ct)).Rows).Id);
        await Assert.ThrowsAsync<InvalidData>(() => service.ReadAsync(new(stamp, Completion: new(tomorrow, today)), ct));

        var member = await db.Memberships.SingleAsync(row => row.BranchId == admin.BranchId && row.AccountId == technician.User.Id, ct);
        member.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        var restricted = Service(await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId));
        var techPage = await restricted.ReadAsync(new(stamp), ct);
        var assigned = Assert.Single(techPage.Rows);
        Assert.Equal(booked, assigned.Id);
        Assert.Null(assigned.Phones);
        Assert.Null(assigned.City);
        Assert.Null(assigned.Amount);
        Assert.Null(techPage.Amount);
        Assert.Null(techPage.Average);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.ReadAsync(new(stamp, Sort: "cidade"), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.ReadAsync(new(stamp, Sort: "valor"), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.ReadAsync(new(stamp, Technician: admin.User.Id), ct));
        Assert.Empty((await Service(await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId)).ReadAsync(new(stamp), ct)).Rows);

        for (var index = 0; index <= ExtinguisherOrderDirectory.PageSize; index++)
            await Create("Paginação " + index, customer, admin.User.Id, 10m);
        var first = await service.ReadAsync(new(stamp + " Paginação", Sort: "valor"), ct);
        var last = await service.ReadAsync(first.Filter with { Page = 1000 }, ct);
        Assert.Equal((26, 260m, 2), (first.Count, first.Amount, first.Pages));
        Assert.Equal(25, first.Rows.Count);
        Assert.Equal(2, last.Filter.Page);
        Assert.DoesNotContain(first.Rows, row => row.Id == Assert.Single(last.Rows).Id);
        Assert.True(await db.Audit.AnyAsync(row => row.BranchId == admin.BranchId && row.Action == "oficina.ordens_consultar", ct));
        await transaction.RollbackAsync(ct);

        ExtinguisherOrderDirectory Service(Access actor)
        {
            var log = new AccessService(db, actor);
            var orders = new WorkService(db, actor, log, product);
            return new(db, actor, log, orders, new(db, actor, log, orders, product));
        }

        Task<Guid> Create(string title, Guid client, Guid user, decimal amount, Guid? address = null) => work.CreateAsync(
            new(stamp + " " + title, client, user, today, WorkshopOpening: new("Detalhe " + stamp + " " + title, null, address, EstimatedAmount: amount)), ct);

        Task<Guid> Book(Guid order, Guid client, DateOnly day, int hour, string kind, Guid assignee) => schedule.SaveAsync(null,
            new(Guid.NewGuid(), kind, client, order, null, null, null, assignee, day, new TimeOnly(hour, 0), 15, null), ct);
    }
}
