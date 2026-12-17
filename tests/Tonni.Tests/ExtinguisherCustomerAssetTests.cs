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
    public async Task ExtinguisherCustomerAssetsFollowTheCurrentClientAndLimitContactsAndReceiptsByPermission()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var tech = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", tech.CompanyId, tech.BranchId);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var assets = new ExtinguisherAssets(db, admin, audit, new(db, admin, audit, product), product);
        var report = new ExtinguisherCustomerAssets(db, admin, audit, new(db, admin, audit, product), assets);
        var stamp = "QA-AT-" + Guid.NewGuid().ToString("N")[..8];
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var client = await company.AddClientAsync(new(stamp + " Cliente fictício", null, "Endereço de referência", "", ""), ct);
        var otherClient = await company.AddClientAsync(new(stamp + " Outro cliente fictício", null, "Outra unidade", "", ""), ct);
        db.ClientContacts.Add(new ClientContact { CompanyId = admin.CompanyId, BranchId = admin.BranchId, ClientUnitId = client, Name = "Recepção", Phone = "0000-0024" });
        db.ClientAddresses.Add(new ClientAddress { CompanyId = admin.CompanyId, BranchId = admin.BranchId, ClientUnitId = client,
            Name = "Endereço", Street = "Rua da filial", Number = "15", District = "Centro", City = "Cidade fictícia", State = "MG" });
        await db.SaveChangesAsync(ct);

        var input = new ExtinguisherAssetInput(stamp, client, "Entrada lateral", "Pó ABC", "6 kg", "Fabricante fictício", null, null, null);
        var serial = input.Serial.ToUpperInvariant();
        var working = await assets.SaveAsync(null, input, ct);
        var archived = await assets.SaveAsync(null, input with { Serial = stamp + "-B" }, ct);
        await assets.SetActiveAsync(archived, false, 1, ct);
        var transfer = await assets.SaveAsync(null, input with { Serial = stamp + "-C" }, ct);
        var receiptOrder = await work.CreateAsync(new("Entrada fictícia", client, tech.User.Id, today), ct);
        await Receive(receiptOrder, serial);
        var reassignedOrder = await work.CreateAsync(new("Outra entrada fictícia", client, admin.User.Id, today), ct);
        await Receive(reassignedOrder, (stamp + "-C").ToUpperInvariant());

        var filter = new CustomerAssetFilter(null, client, stamp, null, null, null);
        var unfiltered = await report.ReadAsync(filter, 1, false, ct);
        Assert.Equal(3, unfiltered.Total);
        var current = Assert.Single(unfiltered.Rows, row => row.Asset == working);
        Assert.Equal(serial, current.Serial);
        Assert.Equal("Na oficina", current.Status);
        Assert.Equal("Rua da filial, 15, Centro", current.Address);
        Assert.Equal("Cidade fictícia", current.City);
        Assert.Equal("0000-0024", Assert.Single(current.Phones));
        Assert.Equal(today, current.LastIntake);
        var archivedRow = Assert.Single((await report.ReadAsync(filter with { Status = "arquivados" }, 1, false, ct)).Rows);
        Assert.Equal(archived, archivedRow.Asset);
        Assert.Null(archivedRow.LastIntake);
        Assert.Empty((await report.ReadAsync(filter with { From = today.AddDays(-1), To = today.AddDays(-1) }, 1, false, ct)).Rows);
        var exact = filter with { From = today, To = today, Status = "oficina" };
        Assert.Equal(new[] { working, transfer }, (await report.ReadAsync(exact, 1, false, ct)).Rows.Select(row => row.Asset));
        Assert.Empty((await report.ReadAsync(exact, 2, false, ct)).Rows);
        Assert.Equal(new[] { working, transfer }, (await report.ReadAsync(exact, 2, true, ct)).Rows.Select(row => row.Asset));
        await Assert.ThrowsAsync<InvalidData>(() => report.ReadAsync(exact with { To = today.AddDays(-1) }, 1, false, ct));
        Assert.True(await db.Audit.AnyAsync(row => row.Action == "oficina.ativos_cliente_exportar" && row.ActorId == admin.User.Id, ct));

        var receipt = await db.ExtinguisherReceipts.SingleAsync(row => row.OrderId == reassignedOrder, ct);
        receipt.ReleasedOn = today;
        await db.SaveChangesAsync(ct);
        await assets.SaveAsync(transfer, input with { Serial = stamp + "-C", ClientUnitId = otherClient, Version = 1 }, ct);
        Assert.DoesNotContain((await report.ReadAsync(filter, 1, false, ct)).Rows, row => row.Asset == transfer);
        var moved = Assert.Single((await report.ReadAsync(filter with { Customer = otherClient }, 1, false, ct)).Rows);
        Assert.Equal(transfer, moved.Asset);
        Assert.Equal("Outra unidade", moved.Address);
        Assert.Null(moved.LastIntake);
        Assert.Equal("Ativo", moved.Status);

        var other = admin.Units.First(row => row.Active && row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId);
        Assert.Empty((await report.ReadAsync(filter with { Branch = other.BranchId }, 1, true, ct)).Rows);
        await Assert.ThrowsAsync<AccessDenied>(() => report.ReadAsync(filter with { Branch = Guid.NewGuid() }, 1, false, ct));

        var membership = await db.Memberships.SingleAsync(row => row.AccountId == tech.User.Id && row.BranchId == tech.BranchId, ct);
        membership.Permissions = [Permission.Operations, Permission.Reports];
        await db.SaveChangesAsync(ct);
        tech = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var techAudit = new AccessService(db, tech);
        var techAssets = new ExtinguisherAssets(db, tech, techAudit, new(db, tech, techAudit, product), product);
        var techReport = new ExtinguisherCustomerAssets(db, tech, techAudit, new(db, tech, techAudit, product), techAssets);
        var limited = await techReport.ReadAsync(filter with { Customer = null }, 1, true, ct);
        Assert.False(limited.ShowContacts);
        var visible = Assert.Single(limited.Rows);
        Assert.Equal(working, visible.Asset);
        Assert.Null(visible.Customer);
        Assert.Null(visible.Address);
        Assert.Null(visible.City);
        Assert.Empty(visible.Phones);
        await Assert.ThrowsAsync<AccessDenied>(() => techReport.ReadAsync(filter with { Branch = other.BranchId }, 1, false, ct));
        await transaction.RollbackAsync(ct);

        async Task Receive(Guid id, string code)
        {
            var row = await work.GetAsync(id, false, ct);
            await work.AdvanceAsync(id, new(Guid.NewGuid(), row.Order.Version, "recebimentos", new()
            {
                ["ponto"] = "Entrada lateral", ["data"] = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["origem"] = "Balcão",
                ["responsavel_entrada"] = "Recepção", ["equipamentos"] = code
            }), false, ct);
        }
    }
}
