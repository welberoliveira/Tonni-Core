using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateOrderBoardProjectsFiveStatesFromAgendaArrivalPartsAndConclusion()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var plans = new ClimatePlans(db, admin, audit, work, product);
        var agenda = new ClimateAgenda(db, admin, audit, work, plans);
        var verifier = new FileVerification(null, 0, requireScanner: false);
        var visits = new ClimateServiceVisits(db, admin, audit, product, work, plans, agenda,
            new(db, admin, audit, product, work, verifier), verifier);
        var parts = new ClimateOrderParts(db, admin, audit, work, product, new(db, admin, audit, product));
        var board = new ClimateOrderBoard(db, admin, work, product);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var scheduledDay = today.AddDays(1);
        var activeDay = today.AddDays(2);

        var open = await Create("Aberta", today, null);
        var scheduled = await Create("Agendada", scheduledDay, technician.User.Id);
        var active = await Create("Atendimento", activeDay, technician.User.Id);
        var waiting = await Create("Peça", today, technician.User.Id);
        var archived = await Create("Arquivada", today, null);
        await work.SetArchivedAsync(archived, true, 1, ct);
        var closed = await PrepareClimateClosingOrderAsync(work, fixture.Client, admin.User.Id, "Concluída " + fixture.Unique, today, ct);
        var financial = await work.GetAsync(closed, false, ct);
        await work.AdvanceAsync(closed, new(Guid.NewGuid(), financial.Order.Version, "recebimentos",
            new() { ["valor"] = "100", ["vencimento"] = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }), false, ct);

        var slot = await agenda.SaveAsync(null, new(Guid.NewGuid(), scheduled, fixture.Client, fixture.Assets[0], null,
            technician.User.Id, "Preventiva", scheduledDay, new(9, 0), 30, null), ct);
        var visit = await visits.SaveAsync(null, new(Guid.NewGuid(), fixture.Client, fixture.Place, technician.User.Id,
            activeDay, null, 60, [active], [], null), ct);
        await visits.ArriveAsync(visit, (await visits.DetailAsync(visit, ct)).Visit.Version, ct);
        await parts.OpenAsync(waiting, new(Guid.NewGuid(), null, "Correia de demonstração", 1, "un", "Aguardando reposição."), ct);

        var view = await board.ReadAsync(new(fixture.Unique, null, null, null), ct);
        Assert.Equal(5, view.Total);
        Assert.Equal(open, Card(view, ClimateOrderBoard.Open).Id);
        Assert.Equal(slot, Card(view, ClimateOrderBoard.Scheduled).AppointmentId);
        Assert.Equal(visit, Card(view, ClimateOrderBoard.Active).AppointmentId);
        Assert.Equal(1, Card(view, ClimateOrderBoard.Parts).PartsWaiting);
        Assert.Equal(closed, Card(view, ClimateOrderBoard.Closed).Id);
        var limited = await board.ReadAsync(new(fixture.Unique, technician.User.Id, scheduledDay, scheduledDay), ct);
        Assert.Equal(scheduled, Card(limited, ClimateOrderBoard.Scheduled).Id);
        var byCode = await board.ReadAsync(new(Card(view, ClimateOrderBoard.Active).Code, null, null, null), ct);
        Assert.Equal(active, Card(byCode, ClimateOrderBoard.Active).Id);
        await agenda.CancelAsync(slot, 1, ct);
        var cancelled = await board.ReadAsync(new(fixture.Unique, null, null, null), ct);
        Assert.Contains(cancelled.Columns.Single(column => column.State.Id == ClimateOrderBoard.Open).Orders, row => row.Id == scheduled);

        for (var i = 0; i < ClimateOrderBoard.PageSize; i++) await Create("Fila " + i, today, null);
        var page = await board.ReadAsync(new(fixture.Unique, null, null, null, OpenPage: 2), ct);
        var opens = page.Columns.Single(column => column.State.Id == ClimateOrderBoard.Open);
        Assert.Equal(14, opens.Count);
        Assert.Equal(2, opens.Orders.Count);
        Assert.Equal(2, opens.Page);
        Assert.Equal(waiting, Card(page, ClimateOrderBoard.Parts).Id);

        await SignIn(db, "tecnico", technician.CompanyId, technician.BranchId);
        var techAudit = new AccessService(db, technician);
        var techWork = new WorkService(db, technician, techAudit, product);
        var restricted = new ClimateOrderBoard(db, technician, techWork, product);
        var assignment = await restricted.ReadAsync(new(fixture.Unique, null, null, null), ct);
        Assert.Equal(3, assignment.Total);
        Assert.All(assignment.Columns.SelectMany(column => column.Orders), row => Assert.Equal(technician.User.Id, row.TechnicianId));
        var inaccessible = new ClimateOrderParts(db, technician, techAudit, techWork, product, new(db, technician, techAudit, product));
        await Assert.ThrowsAsync<MissingRecord>(() => inaccessible.OpenAsync(open, new(Guid.NewGuid(), null, "Peça", 1, "un", "Fictício"), ct));
        var alternate = admin.Units.First(unit => unit.BranchId != admin.BranchId && unit.Administrator);
        var other = await SignIn(db, "admin", alternate.CompanyId, alternate.BranchId);
        var otherAudit = new AccessService(db, other);
        var otherWork = new WorkService(db, other, otherAudit, product);
        Assert.Equal(0, (await new ClimateOrderBoard(db, other, otherWork, product).ReadAsync(new(fixture.Unique, null, null, null), ct)).Total);
        await Assert.ThrowsAsync<MissingRecord>(() => new ClimateOrderParts(db, other, otherAudit, otherWork, product, new(db, other, otherAudit, product))
            .ReadAsync(waiting, 1, ct));
        await transaction.RollbackAsync(ct);

        Task<Guid> Create(string stage, DateOnly day, Guid? assigned) =>
            work.CreateAsync(new(stage + " " + fixture.Unique, fixture.Client, assigned, day, fixture.Assets[0]), ct);
    }

    [Fact]
    public async Task ClimateOrderPartWaitRequiresStockOrCancellationAndPreservesHistoryWithoutConsumingIt()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var inventory = new ClimateInventory(db, admin, audit, product);
        var service = new ClimateOrderParts(db, admin, audit, work, product, inventory);
        var board = new ClimateOrderBoard(db, admin, work, product);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var date = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var order = await work.CreateAsync(new("Execução com peça " + fixture.Unique, fixture.Client, technician.User.Id, today, fixture.Assets[0]), ct);
        var part = await inventory.SaveAsync(null, new(Guid.NewGuid(), "Filtro " + fixture.Unique, "Almoxarifado", "un", null, null, null, null), ct);
        Assert.Contains(await service.OptionsAsync(order, fixture.Unique, 1, ct), row => row.Id == part && row.Balance == 0);
        var needed = new ClimateOrderPartInput(Guid.NewGuid(), part, null, 2, null, "Peça em falta.");
        var first = await service.OpenAsync(order, needed, ct);
        Assert.Equal(first, await service.OpenAsync(order, needed, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.OpenAsync(order, needed with { Operation = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.OpenAsync(order, new(Guid.NewGuid(), null, "Peça fracionada", 0.25m, "un", "Fictícia"), ct));
        var second = await service.OpenAsync(order, new(Guid.NewGuid(), null, "Capacitor a obter", 1, "un", "Sem cadastro no estoque."), ct);
        Assert.Equal(2, (await service.ReadAsync(order, 1, ct)).Waiting);
        foreach (var (key, values) in new (string, Dictionary<string, string?>)[]
        {
            ("locais", []), ("equipamentos", []), ("contratos", new() { ["contrato"] = "Avulso", ["frequencia"] = "30" }),
            ("pmoc", new() { ["responsavel"] = "Técnico fictício", ["atividade"] = "Inspeção", ["revisao"] = date }),
            ("agenda", new() { ["visita"] = date, ["janela"] = "Manhã" })
        })
        {
            var detail = await work.GetAsync(order, false, ct);
            Assert.Equal(key, detail.Next!.Key);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), detail.Order.Version, key, values), false, ct);
        }

        var blocked = await work.GetAsync(order, false, ct);
        Assert.Equal(2, blocked.ClimatePartsWaiting);
        Assert.False(blocked.CanAdvance);
        var action = new WorkAction(Guid.NewGuid(), blocked.Order.Version, "ordens",
            new() { ["servico"] = "Inspeção concluída", ["temperatura"] = "21" });
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(order, action, false, ct));
        var release = new ClimateOrderPartDecision(Guid.NewGuid(), 1, ClimateOrderParts.Received, "Entrada confirmada no estoque.");
        await Assert.ThrowsAsync<InvalidData>(() => service.CloseAsync(order, first, release, ct));
        var stock = await inventory.GetAsync(part, ct);
        await inventory.MoveAsync(part, new(Guid.NewGuid(), "Entrada", 2, "Reposição fictícia", stock.Version), ct);
        await service.CloseAsync(order, first, release, ct);
        await service.CloseAsync(order, first, release, ct);
        Assert.Equal(2m, (await inventory.GetAsync(part, ct)).Balance);
        Assert.Equal(order, Card(await board.ReadAsync(new(fixture.Unique, null, null, null), ct), ClimateOrderBoard.Parts).Id);
        await service.CloseAsync(order, second, new(Guid.NewGuid(), 1, ClimateOrderParts.Cancelled, "A inspeção dispensou a segunda peça."), ct);
        var history = await service.ReadAsync(order, 1, ct);
        Assert.Equal(0, history.Waiting);
        Assert.Contains(history.Rows, row => row.Id == first && row.Outcome == ClimateOrderParts.Received && row.ClosedBy == admin.User.Name);
        Assert.Contains(history.Rows, row => row.Id == second && row.Outcome == ClimateOrderParts.Cancelled);
        Assert.True((await work.GetAsync(order, false, ct)).CanAdvance);
        await work.AdvanceAsync(order, action, false, ct);
        Assert.Equal(order, Card(await board.ReadAsync(new(fixture.Unique, null, null, null), ct), ClimateOrderBoard.Active).Id);
        Assert.Equal(2m, (await inventory.GetAsync(part, ct)).Balance);
        await transaction.RollbackAsync(ct);
    }

    private static ClimateOrderBoardItem Card(ClimateOrderBoardView board, int state) =>
        Assert.Single(board.Columns.Single(column => column.State.Id == state).Orders);
}
