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
    public async Task WaterOrderAttachmentsKeepDispatchedDeliveryAndOrderScope()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var store = new ArchiveTestStore();
        var service = Attachments(admin);
        using var http = new HttpClient();
        var routes = new WaterDeliveryRouting(db, product, admin, audit, work,
            new(db, admin, audit, product, new EphemeralDataProtectionProvider()), new(http, admin, product, null));
        var day = WaterPricing.Today;
        var label = "QA-ANEXO-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        await new CatalogService(db, admin, audit, product).CreateAsync(new(label, "Galão fictício " + label, null, 8, 18m), ct);
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new(label, null, "Rua fictícia, 18 · Belo Horizonte/MG", "", ""), ct);
        var order = await work.CreateAsync(new(label, client, technician.User.Id, day), ct);
        var other = await work.CreateAsync(new("Pedido fora da atribuição " + label, client, admin.User.Id, day), ct);
        await AdvanceAsync("produtos", new() { ["produto"] = label, ["preco"] = "0", ["disponivel"] = "0" });
        await AdvanceAsync("pedidos", new() { ["quantidade"] = "2", ["taxa"] = "5" });
        await AdvanceAsync("separacao", new() { ["quantidade"] = "2", ["separador"] = "Pessoa fictícia" });
        var number = (await work.GetAsync(order, false, ct)).Order.Number;
        var route = await routes.SaveAsync(null, new(Guid.NewGuid(), day, technician.User.Id, label, number + " | 10:00-11:00", "12,5"), ct);
        var stop = await db.WaterDeliveryStops.Where(row => row.RouteId == route).Select(row => row.Id).SingleAsync(ct);
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jUw4AAAAASUVORK5CYII=");
        var input = new WorkshopAttachmentInput(Guid.NewGuid(), order, null, "Foto de teste", stop);

        Assert.Empty((await service.SourcesAsync(order, ct)).Deliveries!);
        await Assert.ThrowsAsync<InvalidData>(() => SaveAsync(service, input, "foto.png", png));
        Assert.Empty(store.Files);
        var dispatch = await routes.PreviewDispatchAsync(route, 1, ct);
        await routes.DispatchAsync(route, 1, dispatch.Token, ct);
        Assert.Equal(stop, Assert.Single((await service.SourcesAsync(order, ct)).Deliveries!).Id);
        await Assert.ThrowsAsync<InvalidData>(() => SaveAsync(service, input with { Order = other }, "foto.png", png));
        await Assert.ThrowsAsync<InvalidData>(() => SaveAsync(service, input with { Appointment = Guid.NewGuid() }, "foto.png", png));
        await Assert.ThrowsAsync<InvalidData>(() => SaveAsync(service, input, "foto.png", "conteúdo inválido"u8.ToArray()));
        Assert.Empty(store.Files);

        var id = await SaveAsync(service, input, "foto.png", png);
        Assert.Equal(id, await SaveAsync(service, input, "foto.png", png));
        Assert.Single(store.Files);
        var saved = await service.ReadAsync(id, ct);
        Assert.Equal("Parada da rota", saved.Origin);
        Assert.Equal(route, saved.DeliveryRoute);
        Assert.Equal(stop, saved.DeliveryStop);
        Assert.Equal("image/png", saved.MediaType);
        Assert.Equal(id, Assert.Single((await service.BrowseAsync(number, "entrega", order, false, 1, ct)).Rows).Id);
        Assert.Empty((await service.BrowseAsync(number, "pedido", order, false, 1, ct)).Rows);
        Assert.Equal(png, (await service.DownloadAsync(id, true, ct)).Data);
        var otherFile = await SaveAsync(service, new(Guid.NewGuid(), other, null, "Documento particular"), "documento.txt", "arquivo de teste"u8.ToArray());

        var tech = Attachments(await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId));
        Assert.Equal(png, (await tech.DownloadAsync(id, false, ct)).Data);
        await Assert.ThrowsAsync<MissingRecord>(() => tech.DownloadAsync(otherFile, false, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => tech.EditAsync(id, new("Sem autorização para editar", 1, false), ct));
        Assert.DoesNotContain((await tech.BrowseAsync(null, null, null, false, 1, ct)).Rows, row => row.Id == otherFile);
        var outsideUnit = admin.Units.First(row => row.Administrator && row.BranchId != admin.BranchId);
        var outside = Attachments(await SignIn(db, "admin", outsideUnit.CompanyId, outsideUnit.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReadAsync(id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.DownloadAsync(id, false, ct));

        service = Attachments(await SignIn(db, "admin", admin.CompanyId, admin.BranchId));
        await service.EditAsync(id, new("Arquivado durante o teste", 1, true), ct);
        await Assert.ThrowsAsync<MissingRecord>(() => service.DownloadAsync(id, false, ct));
        var archived = Assert.Single((await service.BrowseAsync(saved.Code, "entrega", order, true, 1, ct)).Rows);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.EditAsync(id, new("Versão antiga", 1, false), ct));
        await service.EditAsync(id, new("Restaurado", archived.Version, false), ct);
        Assert.Equal(png, (await service.DownloadAsync(id, false, ct)).Data);
        await transaction.RollbackAsync(ct);

        OrderAttachments Attachments(Access actor) =>
            new(db, actor, new(db, actor), new(db, actor, new(db, actor), product), product, store, new(null, 3310, false));

        async Task<Guid> SaveAsync(OrderAttachments target, WorkshopAttachmentInput data, string name, byte[] bytes)
        {
            await using var stream = new MemoryStream(bytes);
            return await target.CreateAsync(data, new(name, stream, bytes.Length), ct);
        }

        async Task AdvanceAsync(string stage, Dictionary<string, string?> fields)
        {
            var current = await work.GetAsync(order, false, ct);
            Assert.Equal(stage, current.Next?.Key);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), current.Order.Version, stage, fields), false, ct);
        }
    }
}
