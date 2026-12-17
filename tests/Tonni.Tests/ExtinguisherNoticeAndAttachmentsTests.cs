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
    public async Task ExtinguisherReadyNoticeRevalidatesTheOrderContactAndPermissionsBeforePreparingWhatsApp()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var unit = admin.Unit;
        var sibling = admin.Units.First(item => item.CompanyId == unit.CompanyId && item.BranchId != unit.BranchId && item.Administrator);
        var audit = new AccessService(db, admin);
        var directory = new ClientDirectory(db, admin, audit);
        var customers = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var service = Notice(admin);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await customers.AddClientAsync(new("Cliente fictício " + stamp, null, "Rua de teste", "", ""), ct);
        var unrelated = await customers.AddClientAsync(new("Outro cliente fictício " + stamp, null, "Rua de teste", "", ""), ct);
        var input = new ContactInput(client, "Contato fictício", null, null, "(31) 99999-0000", ClientDirectory.WhatsApp);
        var selected = await directory.SaveContactAsync(null, input, ct);
        var wrong = await directory.SaveContactAsync(null, input with { ClientId = unrelated, Name = "Outra ficha" }, ct);
        await directory.SaveContactAsync(null, input with { Name = "Telefone somente", PreferredChannel = "Telefone" }, ct);
        var inactive = await directory.SaveContactAsync(null, input with { Name = "Contato arquivado" }, ct);
        var inactiveRow = await db.ClientContacts.SingleAsync(row => row.Id == inactive, ct);
        inactiveRow.Active = false;
        var order = await work.CreateAsync(new("Ordem fictícia " + stamp, client, technician.User.Id, ExtinguisherBoard.Today,
            WorkshopOpening: new(null, null, ContactId: selected)), ct);
        await Assert.ThrowsAsync<MissingRecord>(() => service.PreviewAsync(order, ct));
        var stage = new WorkEvent { CompanyId = unit.CompanyId, BranchId = unit.BranchId, OrderId = order, ActorId = admin.User.Id,
            OperationId = Guid.NewGuid(), Stage = "selos", Created = DateTimeOffset.UtcNow, Held = true };
        db.WorkEvents.Add(stage);
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<MissingRecord>(() => service.PreviewAsync(order, ct));
        db.WorkEvents.Add(new WorkEvent { CompanyId = unit.CompanyId, BranchId = unit.BranchId, OrderId = order, ActorId = admin.User.Id,
            OperationId = Guid.NewGuid(), Stage = "selos", Created = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);

        var preview = await service.PreviewAsync(order, ct);
        Assert.Contains(preview.Number, preview.Message);
        Assert.DoesNotContain(input.Name!, preview.Message);
        var recipient = Assert.Single(preview.Contacts);
        Assert.Equal(selected, recipient.Id);
        Assert.Equal(selected, preview.PreferredContactId);
        Assert.Equal("+5531999990000", recipient.Phone);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.PrepareLinkAsync(order, new(wrong, 1), ct));
        var prepared = await service.PrepareLinkAsync(order, new(selected, recipient.Version), ct);
        var link = new Uri(prepared.Url);
        Assert.Equal("wa.me", link.Host);
        Assert.Equal("/5531999990000", link.AbsolutePath);
        Assert.Equal("?text=" + preview.Message, Uri.UnescapeDataString(link.Query));
        Assert.Contains(await db.Audit.AsNoTracking().Where(row => row.EntityId == order).ToArrayAsync(ct),
            row => row.Action == "oficina.aviso_pronto_link" && row.Detail is null && row.ActorId == admin.User.Id);
        await directory.SaveContactAsync(selected, input with { Phone = "31999990001", Version = recipient.Version }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.PrepareLinkAsync(order, new(selected, recipient.Version), ct));
        var technicalMembership = await db.Memberships.SingleAsync(row => row.CompanyId == unit.CompanyId && row.BranchId == unit.BranchId
            && row.AccountId == technician.User.Id, ct);
        technicalMembership.Permissions = technicalMembership.Permissions.Where(item => item != Permission.Clients).ToArray();
        await db.SaveChangesAsync(ct);
        var noPermission = await SignIn(db, "tecnico", unit.CompanyId, unit.BranchId);
        await Assert.ThrowsAsync<AccessDenied>(() => Notice(noPermission).PreviewAsync(order, ct));
        var foreign = Notice(await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => foreign.PreviewAsync(order, ct));
        admin = await SignIn(db, "admin", unit.CompanyId, unit.BranchId);
        service = Notice(admin);
        db.WorkEvents.Add(new WorkEvent { CompanyId = unit.CompanyId, BranchId = unit.BranchId, OrderId = order, ActorId = admin.User.Id,
            OperationId = Guid.NewGuid(), Stage = "expedicao", Created = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<MissingRecord>(() => service.PrepareLinkAsync(order, new(selected, recipient.Version + 1), ct));
        Assert.Empty(db.IdentityMails.Local);
        await tx.RollbackAsync(ct);

        ExtinguisherReadyNotices Notice(Access actor) => new(db, actor, new(db, actor),
            new(db, actor, new(db, actor), new(db, actor, new(db, actor), product), product));
    }

    [Fact]
    public async Task WorkshopAttachmentsStoreVerifiedBytesAndKeepOrderScopeAcrossEditsArchiveAndRestoration()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var unit = admin.Unit;
        var sibling = admin.Units.First(item => item.CompanyId == unit.CompanyId && item.BranchId != unit.BranchId && item.Administrator);
        var audit = new AccessService(db, admin);
        var customers = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var schedule = new ExtinguisherSchedule(db, admin, audit, work, product);
        var store = new ArchiveTestStore();
        var service = Attachments(admin);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await customers.AddClientAsync(new("Cliente fictício " + stamp, null, "Rua da filial", "", ""), ct);
        var due = ExtinguisherBoard.Today.AddDays(2);
        var order = await work.CreateAsync(new("Ordem anexo " + stamp, client, technician.User.Id, due), ct);
        var other = await work.CreateAsync(new("Outra ordem " + stamp, client, admin.User.Id, due), ct);
        var scheduleId = await schedule.SaveAsync(null, new(Guid.NewGuid(), "Coleta", client, order, null, null, null,
            technician.User.Id, due, new TimeOnly(9, 0), 15, null), ct);
        var input = new WorkshopAttachmentInput(Guid.NewGuid(), order, scheduleId, "Evidência " + stamp);
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jUw4AAAAASUVORK5CYII=");
        await Assert.ThrowsAsync<InvalidData>(() => Save(service, input with { Order = other }, "foto.png", png));
        await Assert.ThrowsAsync<InvalidData>(() => Save(service, input, "foto.png", "arquivo inválido"u8.ToArray()));
        Assert.Empty(store.Files);
        var id = await Save(service, input, "foto.png", png);
        Assert.Equal(id, await Save(service, input, "foto.png", png));
        Assert.Single(store.Files);
        var found = await service.ReadAsync(id, ct);
        Assert.Equal(scheduleId, found.Appointment);
        Assert.True(found.Image);
        Assert.Equal(order, found.Order);
        Assert.Equal(id, Assert.Single((await service.BrowseAsync(found.Code, "agenda", order, false, 1, ct)).Rows).Id);
        Assert.Empty((await service.BrowseAsync(found.Code, "ordem", order, false, 1, ct)).Rows);
        Assert.Equal(png, (await service.DownloadAsync(id, true, ct)).Data);

        var text = Encoding.UTF8.GetBytes("Texto de teste.");
        var textId = await Save(service, input with { Operation = Guid.NewGuid(), Appointment = null }, "nota.txt", text);
        Assert.Equal(text, (await service.DownloadAsync(textId, false, ct)).Data);
        await Assert.ThrowsAsync<MissingRecord>(() => service.DownloadAsync(textId, true, ct));
        var foreign = Attachments(await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => foreign.DownloadAsync(id, false, ct));
        var technicianScope = await SignIn(db, "tecnico", unit.CompanyId, unit.BranchId);
        var mine = Attachments(technicianScope);
        Assert.Equal(png, (await mine.DownloadAsync(id, true, ct)).Data);
        await Assert.ThrowsAsync<AccessDenied>(() => mine.EditAsync(id, new("Mudança", 1, false), ct));
        await Assert.ThrowsAsync<MissingRecord>(() => Save(mine, input with { Operation = Guid.NewGuid(), Order = other }, "foto.png", png));

        service = Attachments(await SignIn(db, "admin", unit.CompanyId, unit.BranchId));
        await service.EditAsync(id, new("Foto arquivada", found.Version, true), ct);
        await Assert.ThrowsAsync<MissingRecord>(() => service.DownloadAsync(id, false, ct));
        var archived = Assert.Single((await service.BrowseAsync(found.Code, null, null, true, 1, ct)).Rows);
        Assert.Equal("Foto arquivada", archived.Description);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.EditAsync(id, new("Revisão antiga", found.Version, false), ct));
        await service.EditAsync(id, new("Foto restaurada", archived.Version, false), ct);
        Assert.Equal(png, (await service.DownloadAsync(id, false, ct)).Data);
        await tx.RollbackAsync(ct);

        OrderAttachments Attachments(Access actor) => new(db, actor, new(db, actor), new(db, actor, new(db, actor), product),
            product, store, new(null, 3310, false));
        async Task<Guid> Save(OrderAttachments target, WorkshopAttachmentInput data, string name, byte[] content)
        {
            await using var stream = new MemoryStream(content);
            return await target.CreateAsync(data, new(name, stream, content.Length), ct);
        }
    }
}
