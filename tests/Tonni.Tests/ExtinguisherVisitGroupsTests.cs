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
    public async Task ExtinguisherVisitGroupsKeepScopedMembershipAndRecalculateConfirmedVisits()
    {
        var product = Products.Find("extintores")!;
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, product);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var unit = admin.Unit;
        var sibling = admin.Units.First(item => item.CompanyId == unit.CompanyId && item.BranchId != unit.BranchId && item.Administrator);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var day = ExtinguisherBoard.Today.AddDays(19);
        var agenda = Schedule(admin);
        var client = await ClientAsync(admin);
        var order = await new WorkService(db, admin, new(db, admin), product)
            .CreateAsync(new("Ordem fictícia " + stamp, client, technician.User.Id, day), ct);
        var first = new ExtinguisherAppointmentInput(Guid.NewGuid(), "Coleta", client, null, null, null, null, technician.User.Id,
            day, new TimeOnly(10, 0), 30, null);
        var pickup = await agenda.SaveAsync(null, first, ct);
        var recharge = await agenda.SaveAsync(null, first with { Operation = Guid.NewGuid(), Kind = "Recarga", OrderId = order, Time = null }, ct);
        var otherTechnician = await agenda.SaveAsync(null, first with { Operation = Guid.NewGuid(), TechnicianId = admin.User.Id, Time = null }, ct);
        var later = await agenda.SaveAsync(null, first with { Operation = Guid.NewGuid(), Day = day.AddDays(1) }, ct);

        var groupInput = new ExtinguisherVisitGroupInput(Guid.NewGuid(), "Semana fictícia " + stamp, day, day, technician.User.Id);
        var group = await agenda.SaveGroupAsync(null, groupInput, ct);
        Assert.Equal(group, await agenda.SaveGroupAsync(null, groupInput, ct));
        var second = await agenda.SaveGroupAsync(null, groupInput with { Operation = Guid.NewGuid(), Title = "Outro grupo fictício " + stamp }, ct);
        var managerGroup = await agenda.SaveGroupAsync(null, groupInput with { Operation = Guid.NewGuid(), TechnicianId = admin.User.Id }, ct);
        Assert.Equal(2, (await agenda.GroupChoicesAsync(group, 1, ct)).Items.Count);
        await Assert.ThrowsAsync<InvalidData>(() => agenda.AddGroupVisitsAsync(group, 1, [otherTechnician, later], ct));
        await agenda.AddGroupVisitsAsync(group, 1, [pickup, recharge], ct);
        Assert.Empty((await agenda.GroupChoicesAsync(second, 1, ct)).Items);
        await Assert.ThrowsAsync<InvalidData>(() => agenda.AddGroupVisitsAsync(second, 1, [pickup], ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => agenda.SaveGroupAsync(group, groupInput with { Version = 1 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => agenda.SaveGroupAsync(group, groupInput with { Version = 2, TechnicianId = admin.User.Id }, ct));
        var updatedTitle = groupInput.Title + " atualizada";
        await agenda.SaveGroupAsync(group, groupInput with { Version = 2, Title = updatedTitle }, ct);

        var siblingAdmin = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var other = Schedule(siblingAdmin);
        Assert.Empty((await other.ListGroupsAsync(day, day, stamp, null, false, 1, ct)).Items);
        await Assert.ThrowsAsync<MissingRecord>(() => other.GetGroupAsync(group, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => other.ConfirmVisitAsync(pickup, 1, 0, true, ct));

        technician = await SignIn(db, "tecnico", unit.CompanyId, unit.BranchId);
        var limited = Schedule(technician);
        await Assert.ThrowsAsync<MissingRecord>(() => limited.GetGroupAsync(managerGroup, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => limited.AddGroupVisitsAsync(second, 1, [later], ct));
        await Assert.ThrowsAsync<MissingRecord>(() => limited.ConfirmVisitAsync(otherTechnician, 1, 0, true, ct));
        await limited.ConfirmVisitAsync(pickup, 1, 0, true, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => limited.ConfirmVisitAsync(pickup, 1, 0, false, ct));
        var confirmed = (await limited.GetGroupAsync(group, ct)).Group;
        Assert.Equal((2, 1, "Confirmação parcial"), (confirmed.Visits, confirmed.Confirmed, confirmed.Status));
        var listed = Assert.Single((await limited.ListGroupsAsync(day, day, confirmed.Code, technician.User.Id, false, 1, ct)).Items);
        Assert.Equal(confirmed, listed);
        Assert.Equal(updatedTitle, listed.Title);
        Assert.Matches("^[A-Z]{2}[0-9]{3}$", listed.Code);

        admin = await SignIn(db, "admin", unit.CompanyId, unit.BranchId);
        agenda = Schedule(admin);
        await Assert.ThrowsAsync<InvalidData>(() => agenda.SaveAsync(pickup, first with { Version = 1, Day = day.AddDays(1), Time = new TimeOnly(14, 0) }, ct));
        await agenda.SaveAsync(pickup, first with { Version = 1, Time = new TimeOnly(11, 30) }, ct);
        var rescheduled = await agenda.GetAsync(pickup, ct);
        Assert.Null(rescheduled.ConfirmedAt);
        Assert.Equal(2, rescheduled.ConfirmationVersion);
        Assert.Equal(0, (await agenda.GetGroupAsync(group, ct)).Group.Confirmed);
        await agenda.ConfirmVisitAsync(pickup, 2, 2, true, ct);
        await agenda.SaveAsync(pickup, first with { Version = 2, Time = new TimeOnly(11, 30), Note = "Nova observação fictícia" }, ct);
        Assert.NotNull((await agenda.GetAsync(pickup, ct)).ConfirmedAt);
        await agenda.RemoveGroupVisitAsync(group, pickup, 3, ct);
        Assert.NotNull((await agenda.GetAsync(pickup, ct)).ConfirmedAt);
        await agenda.AddGroupVisitsAsync(group, 4, [pickup], ct);
        await agenda.CancelAsync(pickup, 3, ct);
        var active = await agenda.GetGroupAsync(group, ct);
        Assert.Equal(2, active.Visits.Count);
        Assert.Equal((1, 0), (active.Group.Visits, active.Group.Confirmed));
        await agenda.ConfirmVisitAsync(recharge, 1, 0, true, ct);
        db.WorkEvents.Add(new WorkEvent
        {
            Id = Guid.NewGuid(), CompanyId = unit.CompanyId, BranchId = unit.BranchId, OrderId = order,
            Stage = "recargas", ActorId = admin.User.Id, OperationId = Guid.NewGuid(), Created = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(ct);
        var complete = (await agenda.GetGroupAsync(group, ct)).Group;
        Assert.Equal((1, 1, 1, "Concluído"), (complete.Visits, complete.Confirmed, complete.Completed, complete.Status));
        await Assert.ThrowsAsync<InvalidData>(() => agenda.ConfirmVisitAsync(recharge, 1, 1, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => agenda.RemoveGroupVisitAsync(group, recharge, 5, ct));
        await agenda.ArchiveGroupAsync(group, 5, true, ct);
        Assert.Empty((await agenda.ListGroupsAsync(day, day, confirmed.Code, null, false, 1, ct)).Items);
        var archived = Assert.Single((await agenda.ListGroupsAsync(day, day, confirmed.Code, null, true, 1, ct)).Items);
        Assert.Equal((1, "Arquivado"), (archived.Confirmed, archived.Status));
        await agenda.ArchiveGroupAsync(group, 6, false, ct);
        Assert.Equal("Concluído", (await agenda.GetGroupAsync(group, ct)).Group.Status);
        await transaction.RollbackAsync(ct);

        ExtinguisherSchedule Schedule(Access actor) => new(db, actor, new(db, actor), new(db, actor, new(db, actor), product), product);
        Task<Guid> ClientAsync(Access actor) => new CompanyService(db, actor, new(db, actor))
            .AddClientAsync(new("Cliente fictício " + stamp, null, "Rua de teste", "", ""), ct);
    }
}
