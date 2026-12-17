using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ExtinguisherBoardUsesRecordedWorkshopStagesAndBookingAttemptsWithinTheBranch()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var main = admin.Unit;
        var sibling = admin.Units.First(unit => unit.CompanyId == main.CompanyId && unit.BranchId != main.BranchId && unit.Administrator);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var board = new ExtinguisherBoard(db, admin, audit, work, product);
        var schedule = new ExtinguisherSchedule(db, admin, audit, work, product);
        var clients = new CompanyService(db, admin, audit);
        var tag = "Quadro fictício " + Guid.NewGuid().ToString("N")[..8];
        var client = await clients.AddClientAsync(new(tag, null, "Rua de testes", "", ""), ct);
        var day = ExtinguisherBoard.Today.AddDays(15);
        var intake = await Create("Recebimento", technician.User.Id);
        var inService = await Create("Manutenção");
        var ready = await Create("Pronta");
        var delivered = await Create("Entregue");
        var trying = await Create("Tentativa", technician.User.Id);
        var planned = await Create("Agendamento");
        var finished = await Create("Encerrada");
        var beyond = await work.CreateAsync(new(tag + " Fora do período", client, null, day.AddDays(1)), ct);
        db.ExtinguisherReceipts.AddRange(Receipt(intake), Receipt(inService, batch: day), Receipt(delivered, release: day));
        db.WorkEvents.Add(Event(ready, "selos"));
        var closed = await db.Orders.SingleAsync(row => row.Id == finished, ct);
        closed.Closed = DateTimeOffset.UtcNow;
        db.WorkshopReceivables.Add(new WorkshopReceivable { CompanyId = main.CompanyId, BranchId = main.BranchId, ClientUnitId = client,
            OrderId = delivered, ClientName = tag, Description = tag, IssuedOn = day, DueOn = day, Amount = 85, Received = 15 });
        await db.SaveChangesAsync(ct);

        var filter = new ExtinguisherBoardFilter(ExtinguisherBoard.Workshop, tag, null, day, day);
        var office = await board.ReadAsync(filter, ct);
        Assert.Equal(70m, office.OpenPrincipal);
        Assert.Contains(office.Columns.Single(column => column.State.Key == ExtinguisherBoard.Intake).Cards, card => card.Id == intake && card.Received);
        Check(office, ExtinguisherBoard.InService, inService);
        Check(office, ExtinguisherBoard.Ready, ready);
        Assert.Contains(office.Columns.Single(column => column.State.Key == ExtinguisherBoard.Delivered).Cards, card => card.Id == delivered);
        Assert.DoesNotContain(office.Columns.SelectMany(column => column.Cards), card => card.Id == beyond);

        var attempt = new ExtinguisherAttemptInput(Guid.NewGuid(), "Aguardando retorno", "Telefone", "Observação fictícia");
        Assert.Equal(attempt.Operation, await board.AddAttemptAsync(trying, attempt, ct));
        Assert.Equal(attempt.Operation, await board.AddAttemptAsync(trying, attempt, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => board.AddAttemptAsync(trying, attempt with { Note = "Diferente" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => board.AddAttemptAsync(finished, attempt with { Operation = Guid.NewGuid() }, ct));
        Assert.Equal(admin.User.Name, Assert.Single((await board.HistoryAsync(trying, ct)).Rows).Actor);
        var appointment = await schedule.SaveAsync(null, new(Guid.NewGuid(), "Coleta", client, planned, null, null, null, null,
            day, new TimeOnly(10, 30), 30, null), ct);
        var booking = await board.ReadAsync(filter with { View = ExtinguisherBoard.Booking }, ct);
        Check(booking, ExtinguisherBoard.Pending, trying);
        Check(booking, ExtinguisherBoard.Finished, finished);
        var scheduled = Check(booking, ExtinguisherBoard.Scheduled, planned);
        Assert.Equal(appointment, scheduled.Appointment);
        Assert.Equal(630, scheduled.StartMinute);
        await schedule.CancelAsync(appointment, 1, ct);
        await board.AddAttemptAsync(trying, new(Guid.NewGuid(), ExtinguisherBoard.ClosedAttempt, "Telefone", "Encerrada"), ct);
        var after = await board.ReadAsync(filter with { View = ExtinguisherBoard.Booking }, ct);
        Assert.Empty(after.Columns.Single(column => column.State.Key == ExtinguisherBoard.Scheduled).Cards);
        Assert.Empty(after.Columns.Single(column => column.State.Key == ExtinguisherBoard.Pending).Cards);
        Assert.Contains(after.Columns.Single(column => column.State.Key == ExtinguisherBoard.Todo).Cards, item => item.Id == trying);
        for (var index = 0; index < 11; index++) await Create("Paginada " + index);
        var second = await board.ReadAsync(filter with { View = ExtinguisherBoard.Booking, Column = ExtinguisherBoard.Todo, Page = 2 }, ct);
        var paginated = second.Columns.Single(column => column.State.Key == ExtinguisherBoard.Todo);
        Assert.Equal(17, paginated.Count);
        Assert.Equal(2, paginated.Page);
        Assert.Equal(7, paginated.Cards.Count);

        var actor = await SignIn(db, "tecnico", main.CompanyId, main.BranchId);
        var technical = For(actor);
        var own = await technical.ReadAsync(filter, ct);
        Assert.Null(own.OpenPrincipal);
        Assert.Equal(2, own.Columns.Sum(column => column.Count));
        Assert.All(own.Columns.SelectMany(column => column.Cards), card => Assert.Null(card.Amount));
        Assert.False((await technical.HistoryAsync(trying, ct)).MayAdd);
        await Assert.ThrowsAsync<AccessDenied>(() => technical.AddAttemptAsync(trying, attempt, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => technical.HistoryAsync(finished, ct));
        var foreign = For(await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
        Assert.All((await foreign.ReadAsync(filter, ct)).Columns, column => Assert.Empty(column.Cards));
        await Assert.ThrowsAsync<MissingRecord>(() => foreign.HistoryAsync(trying, ct));
        await transaction.RollbackAsync(ct);

        Task<Guid> Create(string title, Guid? assigned = null) => work.CreateAsync(new(tag + " " + title, client, assigned, day), ct);
        ExtinguisherReceipt Receipt(Guid order, DateOnly? batch = null, DateOnly? release = null) => new()
        {
            CompanyId = main.CompanyId, BranchId = main.BranchId, OrderId = order, ReceivedOn = day, BatchedOn = batch, ReleasedOn = release
        };
        WorkEvent Event(Guid order, string stage) => new()
        {
            CompanyId = main.CompanyId, BranchId = main.BranchId, OrderId = order, ActorId = admin.User.Id,
            OperationId = Guid.NewGuid(), Stage = stage, Created = DateTimeOffset.UtcNow, ResultVersion = 1
        };
        ExtinguisherBoard For(Access scope) => new(db, scope, new(db, scope), new(db, scope, new(db, scope), product), product);
        static ExtinguisherBoardCard Check(ExtinguisherBoardResult value, string column, Guid id)
        {
            var item = Assert.Single(value.Columns.Single(row => row.State.Key == column).Cards);
            Assert.Equal(id, item.Id);
            return item;
        }
    }
}
