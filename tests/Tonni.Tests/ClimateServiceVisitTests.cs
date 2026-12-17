using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateJointVisitUsesOneArrivalAndSignedReportWhileKeepingPerOrderApproval()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var verification = new FileVerification(null, 0, requireScanner: false);
        var audits = new AccessService(db, admin);
        var work = new WorkService(db, admin, audits, product);
        var plans = new ClimatePlans(db, admin, audits, work, product);
        var agenda = new ClimateAgenda(db, admin, audits, work, plans);
        var visits = new ClimateServiceVisits(db, admin, audits, product, work, plans, agenda,
            new(db, admin, audits, product, work, verification), verification);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var day = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(5);
        var company = new ClimateCompanyIdentity(db, admin, audits, new(db, admin, audits), new(db, admin, audits, product, verification));
        var config = (await company.ReadAsync(ct)).Service;
        await company.SaveServiceAsync(config with { Deadlines = [new("Normal", 2, 12)] }, ct);
        var policies = new ApprovalPolicies(work, admin, product);
        await policies.SaveAsync(null, new("Conferência da execução", "ordens", ApprovalPolicies.BranchAdministrator, ApprovalPolicies.Always,
            null, null, null, (await policies.ReadAsync(ct)).Version), ct);
        var order = await work.CreateAsync(new("Limpeza existente", fixture.Client, technician.User.Id, day, fixture.Assets[0]), ct);
        var regularSlot = await agenda.SaveAsync(null, new(Guid.NewGuid(), null, fixture.Client, null, null, technician.User.Id,
            "Preventiva", day, new(9, 0), 60, null), ct);

        var draft = new ClimateServiceVisitInput(Guid.NewGuid(), fixture.Client, fixture.Place, technician.User.Id, day,
            new(9, 30), 60, [order], [fixture.Assets[1]], "Teste de duas ordens");
        await Assert.ThrowsAsync<ConcurrentEdit>(() => visits.SaveAsync(null, draft, ct));
        await agenda.CancelAsync(regularSlot, 1, ct);
        await Assert.ThrowsAsync<InvalidData>(() => visits.SaveAsync(null, draft with { Place = fixture.Elsewhere }, ct));

        var visitId = await visits.SaveAsync(null, draft, ct);
        Assert.Equal(visitId, await visits.SaveAsync(null, draft, ct));
        var detail = await visits.DetailAsync(visitId, ct);
        Assert.Equal("Agendada", detail.Visit.State);
        Assert.Equal(2, detail.Visit.EquipmentCount);
        Assert.Equal(2, detail.Members.Count);
        Assert.Equal(visitId, Assert.Single((await visits.ListAsync(new(Search: fixture.Unique), ct)).Rows).Id);
        Assert.Contains((await visits.OptionsAsync(visitId, ct)).Orders, row => row.Id == order);
        Assert.DoesNotContain((await visits.OptionsAsync(null, ct)).Orders, row => row.Id == order);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => agenda.SaveAsync(null, new(Guid.NewGuid(), null, fixture.Client, null, null, technician.User.Id,
            "Preventiva", day, new(9, 45), 60, null), ct));
        var summary = (await work.GetAsync(order, false, ct)).ClimateVisit!;
        Assert.Equal(ClimateServiceVisits.Path, summary.Route);
        var memberIds = detail.Members.Select(row => row.OrderId).ToArray();
        await visits.SaveAsync(visitId, draft with { Time = new(11, 0), Orders = memberIds, Equipment = null, Version = detail.Visit.Version }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => visits.ArriveAsync(visitId, detail.Visit.Version, ct));
        detail = await visits.DetailAsync(visitId, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => visits.DownloadAsync(visitId, ct));

        await SignIn(db, "tecnico", technician.CompanyId, technician.BranchId);
        var techAudit = new AccessService(db, technician);
        var techWork = new WorkService(db, technician, techAudit, product);
        var techPlans = new ClimatePlans(db, technician, techAudit, techWork, product);
        var techAgenda = new ClimateAgenda(db, technician, techAudit, techWork, techPlans);
        var techVisits = new ClimateServiceVisits(db, technician, techAudit, product, techWork, techPlans, techAgenda,
            new(db, technician, techAudit, product, techWork, verification), verification);

        foreach (var member in memberIds)
        {
            foreach (var stage in product.Stages.TakeWhile(row => row.Key != "ordens"))
            {
                var state = await techWork.GetAsync(member, false, ct);
                Assert.Equal(stage.Key, state.Next?.Key);
                Dictionary<string, string?> values = stage.Key switch
                {
                    "contratos" => new() { ["contrato"] = "Avulso", ["frequencia"] = "0" },
                    "pmoc" => new() { ["responsavel"] = "Técnico fictício", ["atividade"] = "Limpeza",
                        ["revisao"] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) },
                    _ => []
                };
                await techWork.AdvanceAsync(member, new(Guid.NewGuid(), state.Order.Version, stage.Key, values), false, ct);
            }
        }
        await Assert.ThrowsAsync<InvalidData>(() => ExecuteAsync(order));
        var beforeArrival = (await techWork.GetAsync(order, false, ct)).Order.Version;
        await Assert.ThrowsAsync<InvalidData>(() => techWork.RecordClimateArrivalAsync(order, beforeArrival, ct));
        await techVisits.ArriveAsync(visitId, detail.Visit.Version, ct);
        await techVisits.ArriveAsync(visitId, detail.Visit.Version, ct);
        var arrived = await techVisits.DetailAsync(visitId, ct);
        Assert.Equal("Em atendimento", arrived.Visit.State);
        Assert.Equal(beforeArrival + 1, (await techWork.GetAsync(order, false, ct)).Order.Version);
        foreach (var member in memberIds)
        {
            var timing = (await techWork.GetAsync(member, false, ct)).ClimateTiming!;
            Assert.Equal(arrived.Visit.Arrived, timing.ArrivedAt);
            Assert.Equal("Cumprido", timing.ArrivalStatus);
            Assert.Null(timing.ResolvedAt);
        }
        var finish = new ClimateServiceVisitFinish(arrived.Visit.Version, "Responsável fictícia", "Dois serviços conferidos",
            JointVisitSignature());
        await Assert.ThrowsAsync<InvalidData>(() => techVisits.FinishAsync(visitId, finish, ct));

        foreach (var member in memberIds)
        {
            Assert.True((await ExecuteAsync(member)).AwaitingApproval);
            Assert.False((await techVisits.DetailAsync(visitId, ct)).MayClose);
            await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
            var state = await work.GetAsync(member, false, ct);
            Assert.Null(state.ClimateTiming!.ResolvedAt);
            var request = Assert.Single(state.Approvals!, row => row.Pending);
            await work.DecideApprovalAsync(member, request.Id, new(state.Order.Version, true, "Execução aprovada"), ct);
            Assert.Equal("Cumprido", (await work.GetAsync(member, false, ct)).ClimateTiming!.ResolutionStatus);
            await SignIn(db, "tecnico", technician.CompanyId, technician.BranchId);
        }

        Assert.True((await techVisits.DetailAsync(visitId, ct)).MayClose);
        await techVisits.FinishAsync(visitId, finish, ct);
        var file = await techVisits.DownloadAsync(visitId, ct);
        await techVisits.FinishAsync(visitId, finish, ct);
        Assert.Equal(file.Content, (await techVisits.DownloadAsync(visitId, ct)).Content);
        Assert.StartsWith("%PDF", Encoding.Latin1.GetString(file.Content));
        Assert.Contains("/Subtype /Image", Encoding.Latin1.GetString(file.Content));
        Assert.Equal(1, Assert.Single((await techVisits.ListAsync(new(ClimateServiceVisits.ClosedState, fixture.Unique), ct)).Counters,
            row => row.Key == ClimateServiceVisits.ClosedState).Count);

        var outside = admin.Units.First(row => row.BranchId != admin.BranchId && row.Administrator);
        var outsider = await SignIn(db, "admin", outside.CompanyId, outside.BranchId);
        var otherAudit = new AccessService(db, outsider);
        var otherWork = new WorkService(db, outsider, otherAudit, product);
        var otherPlans = new ClimatePlans(db, outsider, otherAudit, otherWork, product);
        var otherVisits = new ClimateServiceVisits(db, outsider, otherAudit, product, otherWork, otherPlans,
            new(db, outsider, otherAudit, otherWork, otherPlans), new(db, outsider, otherAudit, product, otherWork, verification), verification);
        await Assert.ThrowsAsync<MissingRecord>(() => otherVisits.DownloadAsync(visitId, ct));
        Assert.Empty((await otherVisits.ListAsync(new(Search: fixture.Unique), ct)).Rows);
        await transaction.RollbackAsync(ct);

        async Task<WorkResult> ExecuteAsync(Guid id)
        {
            var state = await techWork.GetAsync(id, false, ct);
            return await techWork.AdvanceAsync(id, new(Guid.NewGuid(), state.Order.Version, "ordens",
                new() { ["servico"] = "Verificação de campo", ["temperatura"] = "21" }), false, ct);
        }
    }

    [Fact]
    public async Task ClimateAutomaticRoutinesGroupWithinSevenDaysAndReleaseOrdersOnCancel()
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
        var verification = new FileVerification(null, 0, requireScanner: false);
        var visits = new ClimateServiceVisits(db, admin, audit, product, work, plans, agenda,
            new(db, admin, audit, product, work, verification), verification);
        var automation = new ClimateAutomation(db, audit, plans, product);
        var day = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var first = await Schedule(fixture.Assets[0], day, technician.User.Id, "Primeira");
        var cleared = await Schedule(fixture.Assets[1], day, technician.User.Id, "Responsável sem permissão");
        var seventh = await Schedule(fixture.Assets[1], day.AddDays(7), technician.User.Id, "Sétimo dia");
        var eighth = await Schedule(fixture.Assets[1], day.AddDays(8), technician.User.Id, "Oitavo dia");
        var anotherPlace = await Schedule(fixture.Assets[2], day, technician.User.Id, "Outro local");
        var anotherTechnician = await Schedule(fixture.Assets[1], day, admin.User.Id, "Outro técnico");

        var unauthorized = await db.ClimateRoutines.SingleAsync(item => item.Id == cleared.Routine, ct);
        unauthorized.AutomationOwnerId = technician.User.Id;
        await db.SaveChangesAsync(ct);
        Assert.Null(await automation.ProcessAsync(seventh.Job, ct));
        var firstOrder = Assert.IsType<Guid>(await automation.ProcessAsync(first.Job, ct));
        var seventhRun = await db.ClimateRoutineRuns.AsNoTracking().SingleAsync(item => item.RoutineId == seventh.Routine, ct);
        Assert.Equal(day.AddDays(7), seventhRun.PlannedDay);
        Assert.Equal(seventhRun.OrderId, await automation.ProcessAsync(seventh.Job, ct));
        Assert.Equal(firstOrder, await automation.ProcessAsync(first.Job, ct));
        Assert.Null(await automation.ProcessAsync(eighth.Job, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => automation.ProcessAsync(cleared.Job, ct));
        Assert.False(await db.ClimateRoutineRuns.AsNoTracking().AnyAsync(item => item.RoutineId == cleared.Routine
            || item.RoutineId == eighth.Routine || item.RoutineId == anotherPlace.Routine || item.RoutineId == anotherTechnician.Routine, ct));
        var otherOrder = Assert.IsType<Guid>(await automation.ProcessAsync(anotherPlace.Job, ct));
        var techOrder = Assert.IsType<Guid>(await automation.ProcessAsync(anotherTechnician.Job, ct));

        var listing = await visits.ListAsync(new(ClimateServiceVisits.OpenState, fixture.Unique), ct);
        Assert.Equal(3, listing.Total);
        var together = Assert.Single(listing.Rows, row => row.PlaceId == fixture.Place && row.TechnicianId == technician.User.Id);
        Assert.True(together.Automatic);
        Assert.Null(together.Starts);
        Assert.Equal("Planejada", together.State);
        Assert.Equal(2, together.EquipmentCount);
        Assert.Equal(2, together.Version);
        var elsewhere = Assert.Single(listing.Rows, row => row.PlaceId == fixture.Elsewhere);
        Assert.Equal(1, elsewhere.EquipmentCount);
        Assert.Equal("Horário a combinar", (await work.GetAsync(firstOrder, false, ct)).ClimateVisit?.Window);
        var detail = await visits.DetailAsync(together.Id, ct);
        Assert.Equal(day, detail.Visit.Day);
        Assert.Contains(detail.Members, row => row.OrderId == firstOrder && row.Due == day);
        Assert.Contains(detail.Members, row => row.OrderId == seventhRun.OrderId && row.Due == day.AddDays(7));
        Assert.NotEqual(together.Id, (await work.GetAsync(techOrder, false, ct)).ClimateVisit?.Id);

        await visits.CancelAsync(together.Id, together.Version, ct);
        var cancelled = await visits.DetailAsync(together.Id, ct);
        Assert.Equal("Cancelada", cancelled.Visit.State);
        Assert.Equal(2, cancelled.Members.Count);
        Assert.Null((await work.GetAsync(firstOrder, false, ct)).ClimateVisit);
        Assert.True(await agenda.CanBookAsync((await work.GetAsync(firstOrder, false, ct)).Order, ct));
        Assert.Equal(elsewhere.Id, (await work.GetAsync(otherOrder, false, ct)).ClimateVisit?.Id);

        var secondSite = await PrepareJointVisitAsync(db, product, admin, ct);
        var earlier = await Schedule(secondSite.Assets[0], day.AddDays(-4), technician.User.Id, "Primeiro vencimento");
        var later = await Schedule(secondSite.Assets[1], day.AddDays(-2), technician.User.Id, "Tarefa processada primeiro");
        var laterOrder = Assert.IsType<Guid>(await automation.ProcessAsync(later.Job, ct));
        var earlierOrder = Assert.IsType<Guid>(await automation.ProcessAsync(earlier.Job, ct));
        var planned = Assert.IsType<ClimateVisitSummary>((await work.GetAsync(laterOrder, false, ct)).ClimateVisit);
        Assert.Equal(planned.Id, (await work.GetAsync(earlierOrder, false, ct)).ClimateVisit?.Id);
        Assert.Equal(day.AddDays(-4), (await visits.DetailAsync(planned.Id, ct)).Visit.Day);
        await transaction.RollbackAsync(ct);

        async Task<(Guid Routine, QueuedJob Job)> Schedule(Guid asset, DateOnly due, Guid assigned, string title)
        {
            var id = await plans.SaveRoutineAsync(null, new(Guid.NewGuid(), asset, null, assigned, title,
                "Limpar equipamento", due, 1, Automatic: true), ct);
            var routine = await db.ClimateRoutines.AsNoTracking().SingleAsync(row => row.Id == id, ct);
            var job = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == routine.AutomationJobId, ct);
            return (id, job);
        }
    }

    [Fact]
    public async Task ClimateAutomaticRoutinesRespectCompanyModeAndSiteOverride()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var plans = new ClimatePlans(db, admin, audit, work, product);
        var automation = new ClimateAutomation(db, audit, plans, product);
        var assets = new ClimateAssets(db, admin, audit, product);
        var verification = new FileVerification(null, 0, requireScanner: false);
        var appearance = new AppearanceService(db, admin, audit, product, verification);
        var identity = new ClimateCompanyIdentity(db, admin, audit, new CompanyService(db, admin, audit), appearance);
        var settings = (await identity.ReadAsync(ct)).Service;
        await identity.SaveServiceAsync(settings with { PreventiveMode = ClimatePreventiveModes.PerEquipment }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => identity.SaveServiceAsync(settings, ct));
        var overridden = await assets.GetAsync("locais", fixture.Elsewhere, ct);
        await assets.SaveAsync("locais", overridden.Id, overridden.Form with
        {
            Place = new() { PreventiveMode = ClimatePreventiveModes.Grouped }
        }, ct);
        var day = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(-1);
        async Task<Guid> Generate(Guid asset)
        {
            var id = await plans.SaveRoutineAsync(null, new(Guid.NewGuid(), asset, null, technician.User.Id, "Rotina fictícia",
                "Limpar equipamento", day, 1, Automatic: true), ct);
            var routine = await db.ClimateRoutines.AsNoTracking().SingleAsync(row => row.Id == id, ct);
            var job = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == routine.AutomationJobId, ct);
            var order = (await automation.ProcessAsync(job, ct))!.Value;
            Assert.Equal(order, await automation.ProcessAsync(job, ct));
            return order;
        }

        var individual = await Generate(fixture.Assets[0]);
        var grouped = await Generate(fixture.Assets[2]);
        Assert.Null((await work.GetAsync(individual, false, ct)).ClimateVisit);
        var visit = (await work.GetAsync(grouped, false, ct)).ClimateVisit;
        Assert.NotNull(visit);
        // The automation changes its own context to a worker grant. Use a new administrative context for the setting.
        var configAdmin = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var configAudit = new AccessService(db, configAdmin);
        var config = new ClimateCompanyIdentity(db, configAdmin, configAudit, new(db, configAdmin, configAudit),
            new(db, configAdmin, configAudit, product, verification));
        var current = (await config.ReadAsync(ct)).Service;
        await config.SaveServiceAsync(current with { PreventiveMode = ClimatePreventiveModes.Grouped }, ct);
        var newGrouped = await Generate(fixture.Assets[1]);
        Assert.NotNull((await work.GetAsync(newGrouped, false, ct)).ClimateVisit);
        Assert.Null((await work.GetAsync(individual, false, ct)).ClimateVisit);
        Assert.Equal(visit.Id, (await work.GetAsync(grouped, false, ct)).ClimateVisit?.Id);
        await tx.RollbackAsync(ct);
    }

    private static async Task<(string Unique, Guid Client, Guid Place, Guid Elsewhere, Guid[] Assets)> PrepareJointVisitAsync(
        TonniDb db, Product product, Access admin, CancellationToken ct)
    {
        var audit = new AccessService(db, admin);
        var assets = new ClimateAssets(db, admin, audit, product);
        var unique = Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente fictício " + unique, null, "Rua fictícia", "", ""), ct);
        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Local " + unique, Address = "Rua fictícia, 1" }, ct);
        var elsewhere = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Outro local " + unique, Address = "Rua fictícia, 2" }, ct);
        var primaryRoom = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Sala", Kind = "Escritório" }, ct);
        var otherRoom = await assets.SaveAsync("ambientes", null, new() { ParentId = elsewhere, Name = "Recepção", Kind = "Escritório" }, ct);
        var model = await assets.SaveAsync("modelos-equipamentos", null, new() { Name = "Modelo " + unique,
            Manufacturer = "Fabricante fictício", Kind = "Split", Capacity = 12000 }, ct);
        var equipment = new List<Guid>();
        foreach (var room in new[] { primaryRoom, primaryRoom, otherRoom })
            equipment.Add(await assets.SaveAsync("equipamentos", null, new() { ParentId = room, ModelId = model,
                Code = "Q" + unique + equipment.Count, Serial = "Série " + unique + equipment.Count }, ct));
        return (unique, client, place, elsewhere, equipment.ToArray());
    }

    private static string JointVisitSignature()
    {
        using var bitmap = new SKBitmap(520, 130);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        using var pen = new SKPaint { Color = SKColors.MidnightBlue, StrokeWidth = 3, IsAntialias = true };
        canvas.DrawLine(12, 98, 85, 24, pen);
        canvas.DrawLine(85, 24, 130, 101, pen);
        canvas.DrawLine(130, 101, 288, 42, pen);
        using var image = bitmap.Encode(SKEncodedImageFormat.Png, 90);
        return "data:image/png;base64," + Convert.ToBase64String(image.ToArray());
    }
}
