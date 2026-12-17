using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ExtinguisherAssistancesPrioritizeOpenBookingsAndRespectBranchAndContactPermissions()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var tech = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", tech.CompanyId, tech.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var validity = new ExtinguisherValidity(db, admin, audit, product);
        var report = new ExtinguisherAssistanceReport(db, admin, audit, validity);
        var schedule = new ExtinguisherSchedule(db, admin, audit, work, product);
        var plans = new ExtinguisherRechargePlans(db, admin, audit, schedule, work);
        var assets = new ExtinguisherAssets(db, admin, audit, new(db, admin, audit, product), product);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var stamp = "QA-ASS-" + Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit)
            .AddClientAsync(new(stamp + " Cliente fictício", null, "Rua fictícia", "Recepção", ""), ct);
        db.ClientContacts.AddRange(
            new ClientContact { CompanyId = admin.CompanyId, BranchId = admin.BranchId, ClientUnitId = client, Name = "Contato A", Phone = "0000-0001" },
            new ClientContact { CompanyId = admin.CompanyId, BranchId = admin.BranchId, ClientUnitId = client, Name = "Contato B", Phone = "0000-0002" },
            new ClientContact { CompanyId = admin.CompanyId, BranchId = admin.BranchId, ClientUnitId = client, Name = "Contato inativo", Phone = "0000-0009", Active = false });
        db.ClientAddresses.Add(new ClientAddress { CompanyId = admin.CompanyId, BranchId = admin.BranchId, ClientUnitId = client,
            Name = "Endereço", Street = "Rua fictícia", Number = "1", City = "Município fictício", State = "MG" });
        await db.SaveChangesAsync(ct);
        var asset = await assets.SaveAsync(null, new(stamp, client, "Hall", "Pó ABC", "6 kg", "Fabricante fictício", today.AddDays(2),
            null, null, 0), ct);
        var filter = new AssistanceFilter(null, stamp, null, null, null);
        var initial = Assert.Single((await report.ReadAsync(filter, 1, false, ct)).Rows);
        Assert.Equal("Prazo de revisão", initial.Source);
        Assert.Equal(today.AddDays(2), initial.Day);
        Assert.Equal(new[] { "0000-0001", "0000-0002" }, initial.Phones);
        Assert.Equal("Município fictício", initial.City);

        var order = await work.CreateAsync(new("Ordem de inspeção fictícia", client, tech.User.Id, today), ct);
        await Advance("recebimentos", new() { ["ponto"] = "Hall", ["data"] = Iso(today), ["origem"] = "Balcão",
            ["responsavel_entrada"] = "Recepção", ["equipamentos"] = stamp });
        await Advance("lotes", []);
        await Advance("inspecoes", new()
        {
            [$"inspecao_{asset:N}_lacre"] = "Sim", [$"inspecao_{asset:N}_visual"] = "Adequada",
            [$"inspecao_{asset:N}_manometro"] = "Não se aplica", [$"inspecao_{asset:N}_resultado"] = "Aprovado",
            [$"inspecao_{asset:N}_revisao"] = Iso(today.AddDays(20))
        });
        var inspection = await db.ExtinguisherInspections.Where(row => row.OrderId == order).Select(row => row.EventId).SingleAsync(ct);
        var on = today.AddDays(8);
        var plan = await plans.SaveAsync(null, new(Guid.NewGuid(), order, asset, inspection, tech.User.Id, 1, on, null, null), ct);
        var planned = Assert.Single((await report.ReadAsync(filter, 1, false, ct)).Rows);
        Assert.Equal(plan, planned.PlanId);
        Assert.Equal(on, planned.Day);
        Assert.Equal("Plano de recarga", planned.Source);
        var appointment = await plans.GenerateAsync(plan, Guid.NewGuid(), 1, ct);

        var exact = filter with { From = on, To = on, Status = "a-vencer" };
        var booked = Assert.Single((await report.ReadAsync(exact, 1, false, ct)).Rows);
        Assert.Equal(appointment, booked.AppointmentId);
        Assert.Equal(on, booked.Day);
        Assert.Equal("Agenda de recarga", booked.Source);
        var dashboard = new ExtinguisherDashboard(db, admin, audit, new(db, admin, audit, work, product),
            new(db, admin, audit, product), new(db, admin, audit, product), TimeProvider.System, work, report);
        var allOnDay = await report.ReadAsync(exact with { Search = null }, 1, false, ct);
        Assert.Equal(allOnDay.Total, (await dashboard.ReadAsync(on, on, ct)).Period!.ScheduledAssistance);
        var export = Assert.Single((await report.ReadAsync(exact, 1, true, ct)).Rows);
        Assert.Equal(booked.AssetId, export.AssetId);
        Assert.Equal(booked.Phones, export.Phones);
        Assert.Empty((await report.ReadAsync(exact with { From = on.AddDays(-1), To = on.AddDays(-1) }, 1, false, ct)).Rows);
        await Assert.ThrowsAsync<InvalidData>(() => report.ReadAsync(exact with { To = today }, 1, false, ct));
        Assert.True(await db.Audit.AnyAsync(row => row.ActorId == admin.User.Id && row.BranchId == admin.BranchId
            && row.Action == "oficina.assistencias_exportar", ct));

        var other = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId && row.Active);
        Assert.Empty((await report.ReadAsync(filter with { Branch = other.BranchId }, 1, false, ct)).Rows);
        await Assert.ThrowsAsync<AccessDenied>(() => report.ReadAsync(filter with { Branch = Guid.NewGuid() }, 1, false, ct));

        var membership = await db.Memberships.SingleAsync(row => row.AccountId == tech.User.Id && row.BranchId == tech.BranchId, ct);
        membership.Permissions = [Permission.Operations, Permission.Reports];
        await db.SaveChangesAsync(ct);
        tech = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var techAudit = new AccessService(db, tech);
        var techReport = new ExtinguisherAssistanceReport(db, tech, techAudit, new(db, tech, techAudit, product));
        var forTech = await techReport.ReadAsync(exact, 1, true, ct);
        Assert.False(forTech.ShowContacts);
        var techRow = Assert.Single(forTech.Rows);
        Assert.Equal(appointment, techRow.AppointmentId);
        Assert.Empty(techRow.Phones);
        Assert.Null(techRow.City);
        await Assert.ThrowsAsync<AccessDenied>(() => techReport.ReadAsync(filter with { Branch = other.BranchId }, 1, false, ct));

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await schedule.CancelAsync(appointment, 1, ct);
        Assert.Empty((await report.ReadAsync(exact, 1, false, ct)).Rows);
        var futurePlan = Assert.Single((await report.ReadAsync(filter with { From = today }, 1, false, ct)).Rows);
        Assert.Equal(plan, futurePlan.PlanId);
        Assert.True(futurePlan.Day > on);
        await plans.SetActiveAsync(plan, false, 2, ct);
        var review = Assert.Single((await report.ReadAsync(filter, 1, false, ct)).Rows);
        Assert.Equal(today.AddDays(20), review.Day);
        Assert.Equal("Prazo de revisão", review.Source);
        await transaction.RollbackAsync(ct);

        static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        async Task Advance(string stage, Dictionary<string, string?> values)
        {
            var current = await work.GetAsync(order, false, ct);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), current.Order.Version, stage, values), false, ct);
        }
    }
}
