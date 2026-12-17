using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WorkshopCarriersStayBranchScopedAndRoutesKeepTheDispatchedContact()
    {
        var product = Products.Find("extintores")!;
        var ct = CancellationToken.None;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de transportadoras", "Contagem", ct);
        var tech = await SignIn(db, "tecnico");
        db.Memberships.Add(new() { CompanyId = matrix.CompanyId, BranchId = branch, AccountId = tech.User.Id,
            Role = Roles.Technician, Permissions = [Permission.Operations], Active = true });
        await db.SaveChangesAsync(ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var carriers = new WorkshopCarriers(db, admin, audit, product);
        var work = new WorkService(db, admin, audit, product);
        var protection = new EphemeralDataProtectionProvider();
        var routes = new ExtinguisherRouting(db, product, admin, audit, new(db, admin, audit, product, protection), work);
        var contact = new WorkshopCarrierInput(Guid.NewGuid(), 0, "Transportadora fictícia", "Contagem", "Rua de teste, 36", "", "31 99900-0101");
        var carrier = await carriers.SaveAsync(null, contact, ct);
        Assert.Equal(carrier, await carriers.SaveAsync(null, contact, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => carriers.SaveAsync(null, contact with { City = "Belo Horizonte" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => carriers.SaveAsync(null, contact with { Operation = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => carriers.SaveAsync(null, contact with { Phone = "Fixo desconhecido" }, ct));
        var record = await carriers.GetAsync(carrier, ct);
        Assert.Matches("^TR[0-9]{3}$", record.Code);
        Assert.Equal(carrier, Assert.Single((await carriers.BrowseAsync("Contagem", "Ativas", 1, ct)).Rows).Id);
        Assert.Equal(carrier, Assert.Single((await carriers.BrowseAsync(record.Code, null, 1, ct)).Rows).Id);
        Assert.Equal(carrier, Assert.Single((await carriers.BrowseAsync("99900", null, 1, ct)).Rows).Id);

        var otherCarriers = new WorkshopCarriers(db, matrix, new(db, matrix), product);
        await Assert.ThrowsAsync<MissingRecord>(() => otherCarriers.GetAsync(carrier, ct));
        var other = await otherCarriers.SaveAsync(null, contact with { Operation = Guid.NewGuid() }, ct);
        var customer = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente fictício de rota", null, "Rua de teste, 36", "", ""), ct);
        var day = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var order = await work.CreateAsync(new("Coleta da transportadora", customer, tech.User.Id, day), ct);
        var number = (await work.GetAsync(order, false, ct)).Order.Number;
        var input = new ExtinguisherRouteInput(Guid.NewGuid(), day, tech.User.Id, "12", $"Coleta | {number} | 09:00-10:00 | ");
        await Assert.ThrowsAsync<InvalidData>(() => routes.SaveAsync(null, input with { Transport = new(other) }, ct));
        var route = await routes.SaveAsync(null, input, ct);
        Assert.Equal(route, await routes.SaveAsync(null, input, ct));
        Assert.Null((await routes.DetailAsync(route, ct)).Route.Carrier);
        await routes.SaveAsync(route, input with { Version = 1, Transport = new(carrier) }, ct);
        Assert.Equal(contact.AlternatePhone, (await routes.DetailAsync(route, ct)).Route.Carrier?.Phone);
        await routes.SaveAsync(route, input with { Version = 2, Distance = "13" }, ct);
        Assert.Equal(carrier, (await routes.DetailAsync(route, ct)).Route.Carrier?.Id);
        await routes.SaveAsync(route, input with { Version = 3, Transport = new(null) }, ct);
        Assert.Null((await routes.DetailAsync(route, ct)).Route.Carrier);
        Assert.Equal(route, await routes.SaveAsync(route, input with { Version = 4, Transport = new(carrier) }, ct));
        Assert.Equal(route, Assert.Single((await routes.ListAsync(day, null, "fictícia", 1, ct, carrier)).Items).Id);
        Assert.Empty((await routes.ListAsync(day, null, null, 1, ct, other)).Items);

        await carriers.SetActiveAsync(carrier, 1, false, ct);
        Assert.Empty(await carriers.OptionsAsync(ct));
        Assert.Equal(carrier, Assert.Single((await carriers.BrowseAsync(null, "Inativas", 1, ct)).Rows).Id);
        await Assert.ThrowsAsync<InvalidData>(() => routes.DispatchAsync(route, 5, ct));
        await carriers.SetActiveAsync(carrier, 2, true, ct);
        var updated = contact with { Version = 3, Name = "Transportadora fictícia atualizada", Phone = "31 99900-0202" };
        await carriers.SaveAsync(carrier, updated, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => carriers.SaveAsync(carrier, updated, ct));
        Assert.Equal(contact.Name, (await routes.DetailAsync(route, ct)).Route.Carrier?.Name);
        await routes.DispatchAsync(route, 5, ct);

        var expected = new WorkshopRouteCarrier(carrier, updated.Name!, updated.Phone);
        Assert.Equal(expected, (await routes.DetailAsync(route, ct)).Route.Carrier);
        await carriers.SaveAsync(carrier, updated with { Version = 4, Name = "Transportadora renomeada", Phone = "31 99900-0303" }, ct);
        await carriers.SetActiveAsync(carrier, 5, false, ct);
        Assert.Equal(expected, (await routes.DetailAsync(route, ct)).Route.Carrier);
        await Assert.ThrowsAsync<InvalidData>(() => routes.SaveAsync(route, input with { Version = 6, Transport = new(null) }, ct));

        tech = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var techAudit = new AccessService(db, tech);
        var techDirectory = new WorkshopCarriers(db, tech, techAudit, product);
        Assert.Equal(carrier, (await techDirectory.GetAsync(carrier, ct)).Id);
        await Assert.ThrowsAsync<AccessDenied>(() => techDirectory.SaveAsync(carrier, updated, ct));
        var field = new WorkService(db, tech, techAudit, product);
        Assert.Equal(expected, (await field.ExtinguisherRouteForStageAsync(order, "recebimentos", ct))?.Carrier);
    }
}
