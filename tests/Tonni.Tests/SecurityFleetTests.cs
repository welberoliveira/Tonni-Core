using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [RentalPlanBillingFact]
    public async Task SecurityFleetRecordsDailyMileageLinkedToTheOrderAndProtectsTheHistory()
    {
        await using var db = OpenSecurityPlanAdministration();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var (admin, technicianId, membershipId) = await FleetCompanyAsync(db);
        var audit = new AccessService(db, admin);
        var fleet = new SecurityFleet(db, admin, audit);
        var state = await fleet.StateAsync(ct);
        var today = SecuritySubscriptionRules.Today;
        Assert.False(state.Available);
        await fleet.SetEnabledAsync(new(true, state.Version), ct);
        state = await fleet.StateAsync(ct);
        Assert.True(state.Enabled);
        Assert.False(state.Subscribed);
        var input = new SecurityFleetVehicleInput(Guid.NewGuid(), 0, "abc-1d23", "Veículo fictício", "Utilitário", "Teste", 100);
        await Assert.ThrowsAsync<InvalidData>(() => fleet.SaveVehicleAsync(null, input, ct));

        var subscription = await ActivateFleetSubscriptionAsync(db, admin, today);
        Assert.True((await fleet.StateAsync(ct)).Available);
        var vehicle = await fleet.SaveVehicleAsync(null, input, ct);
        Assert.Equal(vehicle, await fleet.SaveVehicleAsync(null, input, ct));
        Assert.Equal("ABC1D23", (await fleet.VehicleAsync(vehicle, ct)).Plate);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => fleet.SaveVehicleAsync(null, input with { Name = "Outra descrição" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => fleet.SaveVehicleAsync(null, input with { OperationId = Guid.NewGuid() }, ct));
        await fleet.SaveVehicleAsync(vehicle, input with { Version = 1, Name = "Utilitário de atendimento" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => fleet.SaveVehicleAsync(vehicle, input with { Version = 1 }, ct));
        Assert.Equal("Utilitário de atendimento", Assert.Single((await fleet.DirectoryAsync("abc-1d23", false, 1, ct)).Rows).Name);

        var company = new CompanyService(db, admin, audit);
        var client = await company.AddClientAsync(new("Cliente da frota fictícia", null, "Rua fictícia", "", ""), ct);
        var work = new WorkService(db, admin, audit, Products.Find("seguranca")!);
        var ownOrder = await work.CreateAsync(new("Atendimento com veículo", client, technicianId, today.AddDays(1)), ct);
        var otherOrder = await work.CreateAsync(new("Atendimento de outro responsável", client, admin.User.Id, today.AddDays(1)), ct);
        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var driver = new SecurityFleet(db, technician, new(db, technician));
        Assert.Equal(technicianId, (await driver.UseChoicesAsync(ownOrder, ct)).CurrentDriver);
        await Assert.ThrowsAsync<MissingRecord>(() => driver.UseChoicesAsync(otherOrder, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => driver.SaveVehicleAsync(null, input, ct));
        var start = new SecurityFleetUseInput(Guid.NewGuid(), 0, vehicle, technicianId, ownOrder, today, 105, "Saída fictícia");
        await Assert.ThrowsAsync<AccessDenied>(() => driver.SaveUseAsync(null, start with { DriverId = admin.User.Id }, ct));
        var use = await driver.SaveUseAsync(null, start, ct);
        Assert.Equal(use, await driver.SaveUseAsync(null, start, ct));
        await Assert.ThrowsAsync<InvalidData>(() => driver.SaveUseAsync(null, start with { OperationId = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => driver.CloseUseAsync(use, new(1, today, 104), ct));
        await driver.SaveUseAsync(use, start with { Version = 1, Note = "Destino confirmado" }, ct);

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var activeVehicle = await fleet.VehicleAsync(vehicle, ct);
        await Assert.ThrowsAsync<InvalidData>(() => fleet.SetActiveAsync(vehicle, false, activeVehicle.Version, ct));
        var fuelInput = new SecurityFleetServiceInput(Guid.NewGuid(), 0, vehicle, SecurityFleet.Fuel, today, 110, "Abastecimento fictício", 15.5m, 99.9m);
        var fuel = await fleet.SaveServiceAsync(null, fuelInput, ct);
        Assert.Equal(fuel, await fleet.SaveServiceAsync(null, fuelInput, ct));
        Assert.Equal(0m, (await fleet.HistoryAsync(vehicle, today.AddDays(-2), today.AddDays(-1), 1, ct)).TotalCost);

        subscription.StartsOn = today.AddMonths(-1).AddDays(-1);
        subscription.EndsOn = today.AddDays(-1);
        await db.SaveChangesAsync(ct);
        Assert.False((await fleet.StateAsync(ct)).Available);
        await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        await Assert.ThrowsAsync<InvalidData>(() => driver.CloseUseAsync(use, new(2, today, 109), ct));
        var closure = new SecurityFleetUseClose(2, today, 140);
        await driver.CloseUseAsync(use, closure, ct);
        await driver.CloseUseAsync(use, closure, ct);
        var order = await driver.OrderAsync(ownOrder, ct);
        Assert.Equal(35, order.TotalKm);
        Assert.Equal(35, Assert.Single(order.Uses).Distance);
        await Assert.ThrowsAsync<AccessDenied>(() => driver.ServiceAsync(fuel, ct));
        Assert.Null((await driver.HistoryAsync(vehicle, null, null, 1, ct)).TotalCost);

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var history = await fleet.HistoryAsync(vehicle, today, today, 1, ct);
        Assert.Equal(140, history.Vehicle.Odometer);
        Assert.Equal(15.5m, history.TotalLiters);
        Assert.Equal(99.9m, history.TotalCost);
        Assert.False(history.State.Available);
        await Assert.ThrowsAsync<InvalidData>(() => fleet.SaveVehicleAsync(null, input with { OperationId = Guid.NewGuid(), Plate = "QWE1234" }, ct));
        var member = await db.Memberships.SingleAsync(row => row.Id == membershipId, ct);
        member.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        var noFinance = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var restricted = new SecurityFleet(db, noFinance, new(db, noFinance));
        Assert.Null((await restricted.ServiceAsync(fuel, ct)).Cost);
        Assert.Null((await restricted.HistoryAsync(vehicle, today, today, 1, ct)).TotalCost);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.CancelServiceAsync(fuel, new(1, "Correção fictícia"), ct));
        await tx.RollbackAsync(ct);
    }

    [RentalPlanBillingFact]
    public async Task SecurityFleetCompletesScheduledReviewsAndKeepsCancelledReadingsOutOfTheTotals()
    {
        await using var db = OpenSecurityPlanAdministration();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var (admin, _, _) = await FleetCompanyAsync(db);
        var fleet = new SecurityFleet(db, admin, new(db, admin));
        var today = SecuritySubscriptionRules.Today;
        var state = await fleet.StateAsync(ct);
        await fleet.SetEnabledAsync(new(true, state.Version), ct);
        await ActivateFleetSubscriptionAsync(db, admin, today);
        var vehicle = await fleet.SaveVehicleAsync(null, new(Guid.NewGuid(), 0, "DEF1234", "Furgão fictício", null, null, 100), ct);
        var review = await fleet.SaveServiceAsync(null,
            new(Guid.NewGuid(), 0, vehicle, SecurityFleet.Review, today.AddDays(30), 125, "Revisão fictícia", null, null), ct);
        var planned = await fleet.ServiceAsync(review, ct);
        Assert.False(planned.Due);
        var maintenance = await fleet.SaveServiceAsync(null,
            new(Guid.NewGuid(), 0, vehicle, SecurityFleet.Maintenance, today, 126, "Troca de acessório", null, 70), ct);
        Assert.True((await fleet.ServiceAsync(review, ct)).Due);
        var vehicleNow = await fleet.VehicleAsync(vehicle, ct);
        await Assert.ThrowsAsync<InvalidData>(() => fleet.SetActiveAsync(vehicle, false, vehicleNow.Version, ct));
        var finish = new SecurityFleetReviewClose(planned.Version, today, 130, "Revisão realizada", 199.5m);
        await fleet.CompleteReviewAsync(review, finish, ct);
        await fleet.CompleteReviewAsync(review, finish, ct);
        Assert.Equal(today.AddDays(30), (await fleet.ServiceAsync(review, ct)).Day);
        Assert.Equal(269.5m, (await fleet.HistoryAsync(vehicle, today, today, 1, ct)).TotalCost);
        await fleet.CancelServiceAsync(review, new(2, "Correção fictícia"), ct);
        var history = await fleet.HistoryAsync(vehicle, today, today, 1, ct);
        Assert.Equal(126, history.Vehicle.Odometer);
        Assert.Equal(70m, history.TotalCost);
        Assert.True(Assert.Single(history.Services, row => row.Id == review).Cancelled);
        await fleet.CancelServiceAsync(maintenance, new(1, "Ordem de manutenção duplicada"), ct);
        vehicleNow = await fleet.VehicleAsync(vehicle, ct);
        Assert.Equal(100, vehicleNow.Odometer);
        await fleet.SetActiveAsync(vehicle, false, vehicleNow.Version, ct);
        Assert.False((await fleet.VehicleAsync(vehicle, ct)).Active);
        await fleet.SetActiveAsync(vehicle, true, vehicleNow.Version + 1, ct);
        var branch = await new CompanyService(db, admin, new(db, admin)).AddBranchAsync("Filial fictícia sem frota", "Contagem", ct);
        var outside = await SignIn(db, "admin", admin.CompanyId, branch);
        var otherBranch = new SecurityFleet(db, outside, new(db, outside));
        await Assert.ThrowsAsync<MissingRecord>(() => otherBranch.VehicleAsync(vehicle, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => otherBranch.ServiceAsync(maintenance, ct));
        Assert.Empty((await otherBranch.DirectoryAsync(null, false, 1, ct)).Rows);
        await tx.RollbackAsync(ct);
    }

    private static async Task<(Access Admin, Guid TechnicianId, Guid MembershipId)> FleetCompanyAsync(TonniDb db)
    {
        var tech = await SignIn(db, "tecnico");
        var admin = await SubscriptionCompanyAsync(db);
        var member = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id && row.BranchId == admin.BranchId);
        member.Permissions = [Permission.Operations, Permission.Finance, Permission.Clients];
        db.Memberships.Add(new Membership { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = tech.User.Id,
            Role = Roles.Technician, Permissions = [Permission.Operations] });
        await db.SaveChangesAsync();
        return (await SignIn(db, "admin", admin.CompanyId, admin.BranchId), tech.User.Id, member.Id);
    }

    private static async Task<SecuritySubscriptionRequest> ActivateFleetSubscriptionAsync(TonniDb db, Access admin, DateOnly day)
    {
        var ct = CancellationToken.None;
        var commercial = new SecuritySubscriptionAdministration(db);
        await commercial.ConfigureAsync(admin.CompanyId,
            new(null, null, new("Assinatura fictícia", 2, 0, 100, 0, 1000, 0), 0), "Operador fictício", ct);
        var portal = new SecuritySubscriptionPortal(db, admin, new(db, admin));
        var request = await portal.RequestAsync(new(SecuritySubscriptionRules.Monthly, 0, 1, Guid.NewGuid()), ct);
        await commercial.ReviewAsync(admin.CompanyId, request.Id, new("aprovar", 1, day, "Teste local"), "Operador fictício", ct);
        return await db.SecuritySubscriptionRequests.SingleAsync(row => row.Id == request.Id, ct);
    }
}
