using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateQrRequestKeepsItsEquipmentScopeThroughSubmissionAndTriage()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var clients = new CompanyService(db, admin, audit);
        var identity = new ClimateCompanyIdentity(db, admin, audit, clients,
            new(db, admin, audit, product, new FileVerification(null, 0, requireScanner: false)));
        var startPolicy = (await identity.ReadAsync(ct)).Service;
        await identity.SaveServiceAsync(startPolicy with { AcceptQrServiceRequests = true }, ct);
        var assets = new ClimateAssets(db, admin, audit, product);
        var protection = new EphemeralDataProtectionProvider();
        var service = new ClimateQrRequests(db, admin, audit, product, work, protection);
        var visitor = new Access();
        var publicForm = new ClimateQrRequests(db, visitor, new(db, visitor), product, work, protection);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await clients.AddClientAsync(new("Cliente fictício " + stamp, null, "Rua fictícia", "", ""), ct);
        var another = await clients.AddClientAsync(new("Outro cliente fictício " + stamp, null, "Rua fictícia", "", ""), ct);
        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Local fictício", Address = "Rua fictícia, 1" }, ct);
        var room = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Sala fictícia", Kind = "Escritório" }, ct);
        var model = await assets.SaveAsync("modelos-equipamentos", null, new()
        {
            Name = "Modelo " + stamp, Manufacturer = "Fabricante fictício", Kind = "Split", Capacity = 12000
        }, ct);
        var equipment = await assets.SaveAsync("equipamentos", null, new()
        {
            ParentId = room, ModelId = model, Code = "QA" + stamp, Serial = "Série " + stamp, Capacity = 12000
        }, ct);
        Assert.False((await service.LabelAsync(equipment, ct)).Active);
        await service.SetLabelAsync(equipment, 0, true, ct);
        var label = await service.LabelAsync(equipment, ct);
        var request = new ClimateQrInput(Guid.NewGuid(), "Nome fictício", "clima@example.invalid", null, "Resumo fictício");
        await Assert.ThrowsAsync<InvalidData>(() => publicForm.SubmitAsync(label.Key, request with { Email = null }, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => publicForm.SubmitAsync(new string('a', 64), request, ct));
        var first = await publicForm.SubmitAsync(label.Key, request, ct);
        Assert.Matches("^[A-Z]{2}[0-9]{3}$", first);
        Assert.Equal(first, await publicForm.SubmitAsync(label.Key, request, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => publicForm.SubmitAsync(label.Key, request with { Description = "Dados alterados" }, ct));

        var row = Assert.Single((await service.ListAsync(first, null, 1, ct)).Rows);
        var detail = await service.DetailAsync(row.Id, ct);
        Assert.Equal(equipment, detail.EquipmentId);
        Assert.Equal(request.Description, detail.Description);
        Assert.Equal(request.Email, detail.Email);
        var enabled = (await identity.ReadAsync(ct)).Service;
        await identity.SaveServiceAsync(enabled with { AcceptQrServiceRequests = false }, ct);
        var paused = (await identity.ReadAsync(ct)).Service;
        Assert.False(paused.AcceptQrServiceRequests);
        var pausedLabel = await service.LabelAsync(equipment, ct);
        Assert.True(pausedLabel.Active);
        Assert.False(pausedLabel.CompanyAcceptsRequests);
        Assert.Null(pausedLabel.Key);
        Assert.Equal(label.Version, pausedLabel.Version);
        await Assert.ThrowsAsync<MissingRecord>(() => publicForm.SubmitAsync(label.Key, request with { Operation = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SetLabelAsync(equipment, label.Version, true, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => identity.SaveServiceAsync(enabled, ct));
        await identity.SaveServiceAsync(new(paused.PreventiveMode, paused.Version), ct);
        Assert.False((await identity.ReadAsync(ct)).Service.AcceptQrServiceRequests);
        var due = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(2);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.AcceptAsync(row.Id, detail.Version + 1, due, ct));
        var order = await service.AcceptAsync(row.Id, detail.Version, due, ct);
        Assert.Equal(order, await service.AcceptAsync(row.Id, detail.Version, due, ct));
        var created = await work.GetAsync(order, true, ct);
        Assert.Equal(first, created.ClimateQrRequest!.Code);
        Assert.Equal(equipment, created.ClimateEquipment!.EquipmentId);
        Assert.Equal(client, created.Order.ClientUnitId);
        Assert.Equal(row.Id, Assert.Single((await service.ListAsync(first, ClimateQrRequests.Converted, 1, ct)).Rows).Id);
        var agenda = new ClimateAgenda(db, admin, audit, work, new(db, admin, audit, work, product));
        var booking = await agenda.SaveAsync(null, new(Guid.NewGuid(), order, client, equipment, room,
            admin.User.Id, "Corretiva", due, new(8, 15), 30, null), ct);
        await agenda.CancelAsync(booking, 1, ct);
        var maintenance = new ClimateAftercare(db, admin, audit, product);
        var clientRequest = await maintenance.MaintenanceAsync(new(Client: client, Origin: ClimateAftercare.ClientSource), ct);
        Assert.Equal(order, Assert.Single(clientRequest.Rows).OrderId);

        var current = (await identity.ReadAsync(ct)).Service;
        await identity.SaveServiceAsync(current with { AcceptQrServiceRequests = true }, ct);
        Assert.Equal(label, await service.LabelAsync(equipment, ct));
        Assert.Equal(first, await publicForm.SubmitAsync(label.Key, request, ct));
        var resumedPolicy = (await identity.ReadAsync(ct)).Service;
        await identity.SaveServiceAsync(resumedPolicy with { AcceptQrServiceRequests = false }, ct);
        await service.SetLabelAsync(equipment, label.Version, false, ct);
        var pausedAgain = (await identity.ReadAsync(ct)).Service;
        await identity.SaveServiceAsync(pausedAgain with { AcceptQrServiceRequests = true }, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => publicForm.SubmitAsync(label.Key, request with { Operation = Guid.NewGuid() }, ct));
        await service.SetLabelAsync(equipment, label.Version + 1, true, ct);
        var renewed = await service.LabelAsync(equipment, ct);
        var second = await publicForm.SubmitAsync(renewed.Key, request with { Operation = Guid.NewGuid() }, ct);
        var pending = Assert.Single((await service.ListAsync(second, ClimateQrRequests.Pending, 1, ct)).Rows);
        var storedPlace = await db.ClimatePlaces.SingleAsync(item => item.Id == place, ct);
        storedPlace.ClientUnitId = another;
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<MissingRecord>(() => publicForm.SubmitAsync(renewed.Key, request with { Operation = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.AcceptAsync(pending.Id, 1, due, ct));
        await service.RejectAsync(pending.Id, 1, "Solicitação encaminhada à equipe responsável.", ct);
        Assert.Equal(ClimateQrRequests.Rejected, (await service.DetailAsync(pending.Id, ct)).Row.Status);
        Assert.True(await db.Audit.AsNoTracking().AnyAsync(item => item.EntityId == admin.CompanyId && item.ActorId == admin.User.Id
            && item.Action == "clima.atendimento_qr_configurar" && item.Detail == "Recebimento suspenso.", ct));
        var history = await db.Audit.AsNoTracking().Where(item => item.EntityId == row.Id).ToListAsync(ct);
        Assert.Equal(Guid.Empty, Assert.Single(history, item => item.Action == "clima.atendimento_qr_receber").ActorId);
        Assert.Contains(history, item => item.Action == "clima.atendimento_qr_converter" && item.ActorId == admin.User.Id);

        var alternate = await db.Memberships.AsNoTracking()
            .FirstAsync(item => item.AccountId == admin.User.Id && item.BranchId != admin.BranchId && item.Active, ct);
        var outside = await SignIn(db, "admin", alternate.CompanyId, alternate.BranchId);
        var outsider = new ClimateQrRequests(db, outside, new(db, outside), product, work, protection);
        await Assert.ThrowsAsync<MissingRecord>(() => outsider.DetailAsync(row.Id, ct));
        var tech = await SignIn(db, "tecnico");
        var technician = new ClimateQrRequests(db, tech, new(db, tech), product, work, protection);
        await Assert.ThrowsAsync<AccessDenied>(() => technician.ListAsync(null, null, 1, ct));
        await tx.RollbackAsync(ct);
    }
}
