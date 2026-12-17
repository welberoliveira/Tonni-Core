using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateOrderIntakeKeepsLocationAndBookingTogetherAndRollsBackSchedulingConflicts()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var (work, intake, agenda, _) = ConfigureClimateOrderIntake(db, admin, product);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var day = today.AddDays(3);
        var input = new ClimateOrderIntakeInput(Guid.NewGuid(), "Instalação " + fixture.Unique, fixture.Client, technician.User.Id,
            day.AddDays(2), fixture.Place, null, fixture.Assets[0], null,
            new("Instalação", "Alta", "Instalar aparelho na sala", "Confirmar entrada"),
            day.ToDateTime(new TimeOnly(9, 0)), 30);
        var locationOptions = await intake.OptionsAsync(ct);
        Assert.Contains(locationOptions.Places, row => row.Id == fixture.Place && row.Client == fixture.Client);
        var asset = Assert.Single(locationOptions.Equipment, row => row.Id == fixture.Assets[0]);
        Assert.Contains(locationOptions.Rooms, row => row.Id == asset.RoomId && row.Place == fixture.Place);

        await Assert.ThrowsAsync<InvalidData>(() => intake.CreateAsync(input with { Place = fixture.Elsewhere }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => intake.CreateAsync(input with { Due = day.AddDays(-1) }, ct));
        var id = await intake.CreateAsync(input, ct);
        Assert.Equal(id, await intake.CreateAsync(input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => intake.CreateAsync(input with { Title = "Envio diferente" }, ct));
        var result = await work.GetAsync(id, false, ct);
        Assert.Equal(input.Due, WorkService.DueDay(result.Order.Due));
        var opening = Assert.IsType<ClimateOrderDescription>(result.ClimateOpening);
        Assert.Equal("Instalação", opening.Category);
        Assert.Equal(asset.RoomId, opening.Location.RoomId);
        Assert.Equal("Instalar aparelho na sala", opening.Problem);
        Assert.Equal(input.Operation, result.ClimateVisit!.Id);
        Assert.Equal("Instalação", (await agenda.GetAsync(input.Operation, ct)).Visit.Kind);

        var conflicting = input with { Operation = Guid.NewGuid(), Title = "Conflito " + fixture.Unique };
        await Assert.ThrowsAsync<ConcurrentEdit>(() => intake.CreateAsync(conflicting, ct));
        Assert.False(await db.Orders.AnyAsync(row => row.Title == conflicting.Title, ct));
        Assert.False(await db.ClimateOrderOpenings.AnyAsync(row => row.OperationId == conflicting.Operation, ct));

        var changed = new EditWork(input.Title + " revisada", input.Client, input.Assigned, input.Due!.Value, result.Order.Version,
            ClimateFields: input.Fields with { Priority = "Emergência", Problem = "Confirmar a potência antes de instalar" });
        await work.EditAsync(id, changed, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => work.EditAsync(id, changed, ct));
        var updated = await work.GetAsync(id, false, ct);
        Assert.Equal(result.Order.Number, updated.Order.Number);
        Assert.Equal("Emergência", updated.ClimateOpening!.Priority);
        Assert.Equal(opening.Location, updated.ClimateOpening.Location);
        Assert.Equal(input.Operation, updated.ClimateVisit!.Id);
        Assert.Equal("Confirmar a potência antes de instalar", updated.ClimateOpening.Problem);
        await Assert.ThrowsAsync<InvalidData>(() => work.EditAsync(id, changed with { Version = updated.Order.Version,
            ClimateFields = changed.ClimateFields! with { Category = "Vistoria" } }, ct));

        await SignIn(db, "tecnico", technician.CompanyId, technician.BranchId);
        var (technicianWork, technicianIntake, _, _) = ConfigureClimateOrderIntake(db, technician, product);
        await Assert.ThrowsAsync<InvalidData>(() => technicianIntake.CreateAsync(input with { Operation = Guid.NewGuid() }, ct));
        Assert.Equal(id, (await technicianWork.GetAsync(id, false, ct)).Order.Id);
        var future = await technicianIntake.CreateAsync(input with { Operation = Guid.NewGuid(), Assigned = null,
            ScheduledStart = null, ScheduledMinutes = null, Equipment = null, Room = asset.RoomId }, ct);
        var techOrder = await technicianWork.GetAsync(future, false, ct);
        Assert.Equal(technician.User.Id, techOrder.Order.AssignedId);
        Assert.Null(techOrder.ClimateEquipment);
        await Assert.ThrowsAsync<InvalidData>(() => technicianWork.AdvanceAsync(future,
            new(Guid.NewGuid(), techOrder.Order.Version, "locais", new() { ["local"] = "Local incorreto" }), false, ct));
        await technicianWork.AdvanceAsync(future, new(Guid.NewGuid(), techOrder.Order.Version, "locais", []), false, ct);
        var located = await technicianWork.GetAsync(future, false, ct);
        Assert.Equal("Sala", WorkService.Parse(Assert.Single(located.History).Values)["ambiente"]);

        var outside = admin.Units.First(row => row.BranchId != admin.BranchId && row.Administrator);
        var other = await SignIn(db, "admin", outside.CompanyId, outside.BranchId);
        var (otherWork, otherIntake, _, _) = ConfigureClimateOrderIntake(db, other, product);
        Assert.DoesNotContain((await otherIntake.OptionsAsync(ct)).Places, row => row.Id == fixture.Place);
        await Assert.ThrowsAsync<MissingRecord>(() => otherWork.GetAsync(id, false, ct));
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateOrderIntakeRecordsPreviousWorkWithoutEquipmentAndHonorsConfiguredApproval()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var (work, intake, _, visits) = ConfigureClimateOrderIntake(db, admin, product);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var input = new ClimateOrderIntakeInput(Guid.NewGuid(), "Vistoria realizada " + fixture.Unique, fixture.Client, technician.User.Id, null,
            fixture.Place, null, null, null, new("Vistoria", "Normal", "Vazão insuficiente", null),
            PerformedOn: today.AddDays(-2), PerformedAt: new TimeOnly(9, 15), Service: "Conferidas as grelhas e a vazão.");
        await Assert.ThrowsAsync<InvalidData>(() => intake.CreateAsync(input with { PerformedOn = today.AddDays(1) }, ct));
        var id = await intake.CreateAsync(input, ct);
        Assert.Equal(id, await intake.CreateAsync(input, ct));
        var result = await work.GetAsync(id, false, ct);
        Assert.Equal(input.Title, result.Order.Title);
        Assert.Equal(ClimateAgenda.At(input.PerformedOn!.Value, input.PerformedAt!.Value), result.Order.Closed);
        Assert.Equal(new[] { "ordens", "historico" }, result.History.Select(item => item.Stage));
        var detail = await visits.DetailAsync(id, ct);
        Assert.Null(detail.Equipment);
        Assert.False(detail.MayEdit);
        Assert.Equal(input.Service, detail.Visit.Service);
        Assert.Equal(fixture.Place, detail.Location!.PlaceId);
        var audit = new AccessService(db, admin);
        var aftercare = new ClimateAftercare(db, admin, audit, product);
        var ledger = await aftercare.MaintenanceAsync(new(Place: fixture.Place, Search: fixture.Unique), ct);
        Assert.Equal(id, Assert.Single(ledger.Rows).OrderId);
        var documents = new StageDocuments(db, work, new(db, admin, audit, product), admin, audit, product);
        var readiness = Assert.Single((await documents.ReadAsync(id, "historico", ct)).Options);
        Assert.True(readiness.CanIssue);
        var issued = await documents.IssueAsync(id, new("relatorio-manutencao", readiness.Source!.Value), ct);
        var pdf = Encoding.Latin1.GetString((await documents.DownloadAsync(id, issued.Id, ct)).Content);
        Assert.Contains("Vistoria", pdf);
        Assert.Contains("Conferidas as grelhas", pdf);
        Assert.Contains("Vaz", pdf);
        Assert.Contains("Local " + fixture.Unique, pdf);

        var approvals = new ApprovalPolicies(work, admin, product);
        await approvals.SaveAsync(null, new("Revisão de abertura " + fixture.Unique, "ordens", ApprovalPolicies.BranchAdministrator,
            ApprovalPolicies.Always, null, null, null, (await approvals.ReadAsync(ct)).Version), ct);
        var prepared = input with { Operation = Guid.NewGuid(), Fields = input.Fields with { Priority = "Alta" } };
        var pending = await intake.CreateAsync(prepared, ct);
        var waiting = await work.GetAsync(pending, false, ct);
        Assert.Null(waiting.Order.Closed);
        Assert.NotNull(waiting.Next);
        Assert.NotNull(waiting.ClimateRecord);
        Assert.Empty(waiting.History);
        Assert.True((await visits.DetailAsync(pending, ct)).MayEdit);
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateServiceDeadlinesKeepTheOpeningPolicyAndTrackActualMilestones()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var admin = await SignIn(db, "admin");
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var audit = new AccessService(db, admin);
        var identity = new ClimateCompanyIdentity(db, admin, audit, new(db, admin, audit),
            new(db, admin, audit, product, new FileVerification(null, 0, requireScanner: false)));
        var (work, intake, _, _) = ConfigureClimateOrderIntake(db, admin, product);
        var settings = (await identity.ReadAsync(ct)).Service;
        await Assert.ThrowsAsync<InvalidData>(() => identity.SaveServiceAsync(settings with { Deadlines = [new("Alta", 8, 4)] }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => identity.SaveServiceAsync(settings with { Deadlines = [new("Alta", 1, 2), new("Alta", 1, 3)] }, ct));
        await identity.SaveServiceAsync(settings with { Deadlines = [], RequireAttendancePhoto = false, RequireCustomerSignature = false }, ct);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var older = await work.CreateAsync(new("Cliente fictício sem meta " + fixture.Unique, fixture.Client, admin.User.Id, today), ct);
        var current = (await identity.ReadAsync(ct)).Service;
        await identity.SaveServiceAsync(current with { Deadlines = [new("Alta", 1, 4), new("Normal", 2, 8)] }, ct);
        var configured = (await identity.ReadAsync(ct)).Service;
        var input = new ClimateOrderIntakeInput(Guid.NewGuid(), "Prazo fictício " + fixture.Unique, fixture.Client, admin.User.Id,
            today.AddDays(1), fixture.Place, null, fixture.Assets[0], null, new("Corretiva", "Alta", "Conferir funcionamento", null));
        var id = await intake.CreateAsync(input, ct);
        var first = await work.GetAsync(id, false, ct);
        Assert.Equal(configured.Version, first.ClimateTiming!.Revision);
        Assert.Equal(first.Order.Created.AddHours(1), first.ClimateTiming.ArrivalDue);
        Assert.Equal(first.Order.Created.AddHours(4), first.ClimateTiming.ResolutionDue);
        Assert.Equal("Em aberto", first.ClimateTiming.ArrivalStatus);
        Assert.Null((await work.GetAsync(older, false, ct)).ClimateTiming);

        await identity.SaveServiceAsync(configured with { Deadlines = [new("Normal", 6, 15)] }, ct);
        var edit = new EditWork(input.Title, input.Client, input.Assigned, input.Due!.Value, first.Order.Version,
            ClimateFields: input.Fields with { Priority = "Normal" });
        await work.EditAsync(id, edit, ct);
        var revised = await work.GetAsync(id, false, ct);
        Assert.Equal(revised.Order.Created.AddHours(2), revised.ClimateTiming!.ArrivalDue);
        Assert.Equal(revised.Order.Created.AddHours(8), revised.ClimateTiming.ResolutionDue);
        Assert.Equal(input.Due, WorkService.DueDay(revised.Order.Due));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => work.RecordClimateArrivalAsync(id, first.Order.Version, ct));
        var created = await work.RecordClimateArrivalAsync(id, revised.Order.Version, ct);
        Assert.Equal(created, await work.RecordClimateArrivalAsync(id, revised.Order.Version, ct));
        var arrived = await work.GetAsync(id, false, ct);
        Assert.Equal("Cumprido", arrived.ClimateTiming!.ArrivalStatus);
        await work.EditAsync(id, edit with { Version = arrived.Order.Version, ClimateFields = input.Fields }, ct);
        Assert.Equal("Normal", (await work.GetAsync(id, false, ct)).ClimateTiming!.Priority);

        var field = await work.CreateAsync(new("Campo fictício " + fixture.Unique, fixture.Client, admin.User.Id, today), ct);
        var fieldState = await work.GetAsync(field, false, ct);
        Assert.Equal(fieldState.Order.Created.AddHours(6), fieldState.ClimateTiming!.ArrivalDue);
        Assert.Equal(fieldState.Order.Created.AddHours(15), fieldState.ClimateTiming.ResolutionDue);
        var fieldRow = await db.Orders.SingleAsync(row => row.Id == field, ct);
        fieldRow.Step = Array.FindIndex(product.Stages, stage => stage.Key == "ordens");
        fieldRow.ClimateArrivalDue = DateTimeOffset.UtcNow.AddHours(-2);
        fieldRow.ClimateResolutionDue = DateTimeOffset.UtcNow.AddHours(-1);
        await db.SaveChangesAsync(ct);
        var action = new WorkAction(Guid.NewGuid(), fieldRow.Version, "ordens", [], FieldReport: new(FieldReportInput.InProgress, "Visita iniciada"));
        var progress = await work.AdvanceAsync(field, action, true, ct);
        Assert.True((await work.AdvanceAsync(field, action, true, ct)).Repeated);
        var inService = await work.GetAsync(field, false, ct);
        Assert.Equal("Fora do prazo", inService.ClimateTiming!.ArrivalStatus);
        Assert.Equal("Em atraso", inService.ClimateTiming.ResolutionStatus);
        await work.AdvanceAsync(field, new(Guid.NewGuid(), progress.Version, "ordens",
            new() { ["servico"] = "Inspeção fictícia", ["temperatura"] = "21" }), true, ct);
        var resolved = await work.GetAsync(field, false, ct);
        Assert.Equal("Fora do prazo", resolved.ClimateTiming!.ResolutionStatus);
        Assert.Equal(inService.ClimateTiming.ArrivedAt, resolved.ClimateTiming.ArrivedAt);
        Assert.Null(resolved.Order.Closed);

        var directory = new ClimateOrderDirectory(db, admin, audit, work, new(db, admin, work, product), new(db, admin, audit, product), product);
        var late = await directory.ReadAsync(new(fixture.Unique, Client: fixture.Client, Timing: ClimateOrderDirectory.TimingLate), ct);
        Assert.Equal(field, Assert.Single(late.Rows).Order.Id);
        Assert.Equal("Fora do prazo", late.Rows[0].Order.Timing!.ResolutionStatus);
        var normal = await directory.ReadAsync(new(fixture.Unique, Client: fixture.Client, Timing: ClimateOrderDirectory.WithTargets), ct);
        Assert.Equal(new[] { id, field }.Order(), normal.Rows.Select(row => row.Order.Id).Order());

        var history = await intake.CreateAsync(input with
        {
            Operation = Guid.NewGuid(), Due = null, PerformedOn = today.AddDays(-1), Service = "Atendimento anterior"
        }, ct);
        Assert.Null((await work.GetAsync(history, false, ct)).ClimateTiming);
        var other = admin.Units.First(row => row.BranchId != admin.BranchId && row.Administrator);
        var outside = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var outsiderWork = new WorkService(db, outside, new(db, outside), product);
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderWork.RecordClimateArrivalAsync(id, arrived.Order.Version, ct));
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateAttendanceEvidenceIsFixedAtOpeningAndRequiredOnlineAndOffline()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var admin = await SignIn(db, "admin");
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var audit = new AccessService(db, admin);
        var identity = new ClimateCompanyIdentity(db, admin, audit, new(db, admin, audit),
            new(db, admin, audit, product, new FileVerification(null, 0, requireScanner: false)));
        var (work, intake, _, _) = ConfigureClimateOrderIntake(db, admin, product);
        var initial = (await identity.ReadAsync(ct)).Service;
        await identity.SaveServiceAsync(initial with { RequireAttendancePhoto = false, RequireCustomerSignature = false }, ct);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var input = new ClimateOrderIntakeInput(Guid.NewGuid(), "Ordem fictícia evidências " + fixture.Unique, fixture.Client,
            admin.User.Id, today, fixture.Place, null, fixture.Assets[0], null, new("Corretiva", "Normal", "Conferir operação", null));
        var legacy = await intake.CreateAsync(input, ct);
        var settings = (await identity.ReadAsync(ct)).Service;
        await identity.SaveServiceAsync(settings with { RequireAttendancePhoto = true, RequireCustomerSignature = true }, ct);
        var strict = (await identity.ReadAsync(ct)).Service;
        var online = await intake.CreateAsync(input with { Operation = Guid.NewGuid() }, ct);
        var offline = await intake.CreateAsync(input with { Operation = Guid.NewGuid() }, ct);
        var newerSettings = strict with { RequireAttendancePhoto = false, RequireCustomerSignature = false };
        await identity.SaveServiceAsync(newerSettings, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => identity.SaveServiceAsync(newerSettings, ct));
        var newer = await intake.CreateAsync(input with { Operation = Guid.NewGuid() }, ct);
        var execution = Array.FindIndex(product.Stages, stage => stage.Key == "ordens");
        foreach (var id in new[] { legacy, online, offline, newer })
            (await db.Orders.SingleAsync(row => row.Id == id, ct)).Step = execution;
        await db.SaveChangesAsync(ct);
        var oldView = await work.GetAsync(legacy, false, ct);
        var newView = await work.GetAsync(newer, false, ct);
        Assert.False(oldView.Next!.PhotoRequired);
        Assert.False(newView.Next!.SignatureRequired);
        var strictView = await work.GetAsync(online, false, ct);
        Assert.Equal(strict.Version, strictView.Order.ClimateEvidenceVersion);
        Assert.True(strictView.Next!.PhotoRequired);
        Assert.True(strictView.Next.SignatureSignerRequired);
        Assert.Contains(await work.FieldQueueAsync(ct), item => item.Order.Id == offline && item.Next!.SignatureSignerRequired);

        var fields = new Dictionary<string, string?> { ["servico"] = "Conferência fictícia", ["temperatura"] = "17" };
        var signature = JointVisitSignature();
        var evidence = new WorkAction(Guid.NewGuid(), strictView.Order.Version, "ordens", fields);
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(online, evidence, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(online, evidence with { Evidence = signature }, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(online, evidence with { Evidence = signature, Signature = signature }, false, ct));
        var signer = new FieldSignatureInput("Responsável fictício", "Cliente", true);
        var report = new FieldReportInput(FieldReportInput.Completed, null, Signer: signer);
        var complete = evidence with { Evidence = signature, Signature = signature, FieldReport = report };
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(online, complete with { Evidence = "data:image/png;base64,iVBORw0KGgoBAgM=" }, false, ct));
        await work.AdvanceAsync(online, complete, false, ct);
        Assert.True((await work.AdvanceAsync(online, complete, false, ct)).Repeated);
        var saved = Assert.Single((await work.GetAsync(online, false, ct)).History);
        Assert.Equal(signer, FieldReportInput.Read(saved.Evidence)!.Signer);

        var fieldStart = await work.GetAsync(offline, false, ct);
        var progress = await work.AdvanceAsync(offline, new(Guid.NewGuid(), fieldStart.Order.Version, "ordens",
            [], FieldReport: new(FieldReportInput.InProgress, "Em visita")), true, ct);
        Assert.True(progress.Held);
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(offline, complete with
        {
            Version = progress.Version, FieldReport = report with { Signer = null }
        }, true, ct));
        await work.AdvanceAsync(offline, complete with { Version = progress.Version }, true, ct);
        var fieldResult = await work.GetAsync(offline, false, ct);
        Assert.Equal("historico", fieldResult.Next?.Key);
        Assert.Equal(signer, FieldReportInput.Read(fieldResult.History.Last().Evidence)!.Signer);
        await work.AdvanceAsync(legacy, new(Guid.NewGuid(), oldView.Order.Version, "ordens", fields), false, ct);
        await work.AdvanceAsync(newer, new(Guid.NewGuid(), newView.Order.Version, "ordens", fields), false, ct);
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateAttendanceEvidencePreventsHistoricalCompletionUntilFilesAreAvailable()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var admin = await SignIn(db, "admin");
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var audit = new AccessService(db, admin);
        var identity = new ClimateCompanyIdentity(db, admin, audit, new(db, admin, audit),
            new(db, admin, audit, product, new FileVerification(null, 0, requireScanner: false)));
        var (work, intake, _, visits) = ConfigureClimateOrderIntake(db, admin, product);
        var settings = (await identity.ReadAsync(ct)).Service;
        await identity.SaveServiceAsync(settings with { RequireAttendancePhoto = true, RequireCustomerSignature = true }, ct);
        var day = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(-2);
        var order = await intake.CreateAsync(new(Guid.NewGuid(), "Visita fictícia " + fixture.Unique, fixture.Client, admin.User.Id, null,
            fixture.Place, null, fixture.Assets[0], null, new("Corretiva", "Normal", "Reparo em visita", null),
            PerformedOn: day, Service: "Reparada a ligação"), ct);
        var pending = await work.GetAsync(order, false, ct);
        Assert.Null(pending.Order.Closed);
        Assert.Empty(pending.History);
        Assert.True((await visits.DetailAsync(order, ct)).MayEdit);

        var input = new RecordedVisitInput(Guid.NewGuid(), fixture.Client, fixture.Assets[0], day, null, "Corretiva",
            admin.User.Id, null, "Reparada a ligação", null, null, null, "16", Repair: new(fixture.Place, "Fio solto", []));
        var signature = JointVisitSignature();
        var photo = Convert.FromBase64String(signature[(signature.IndexOf(',') + 1)..]);
        var repaired = await visits.SaveAsync(null, input, [new("foto-do-reparo.png", photo)], ct, signature);
        var completed = await work.GetAsync(repaired, false, ct);
        Assert.NotNull(completed.Order.Closed);
        Assert.Equal(new[] { "ordens", "historico" }, completed.History.Select(row => row.Stage));
        Assert.Equal(2, (await visits.DetailAsync(repaired, ct)).Files.Count);
        await transaction.RollbackAsync(ct);
    }

    private static (WorkService Work, ClimateOrderIntake Intake, ClimateAgenda Agenda, ClimateVisitRegistration Visits)
        ConfigureClimateOrderIntake(TonniDb db, Access access, Product product)
    {
        var audit = new AccessService(db, access);
        var work = new WorkService(db, access, audit, product);
        var plans = new ClimatePlans(db, access, audit, work, product);
        var agenda = new ClimateAgenda(db, access, audit, work, plans);
        var visits = new ClimateVisitRegistration(db, access, audit, product, work, new FileVerification(null, 0, requireScanner: false));
        return (work, new(db, access, product, work, agenda, visits), agenda, visits);
    }
}
