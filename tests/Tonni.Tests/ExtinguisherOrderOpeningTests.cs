using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ExtinguisherOrderOpeningSharesTheSnapshotAndEstimateOnlyWithAuthorizedSteps()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var sibling = admin.Units.First(item => item.CompanyId == admin.CompanyId && item.BranchId != admin.BranchId && item.Administrator);
        var audit = new AccessService(db, admin);
        var directory = new ClientDirectory(db, admin, audit);
        var company = new CompanyService(db, admin, audit);
        var work = Service(admin);
        var day = ExtinguisherBoard.Today;
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var title = "Abertura fictícia " + stamp;
        var client = await company.AddClientAsync(new("Cliente fictício " + stamp, null, "Rua da matriz fictícia", "", ""), ct);
        var other = await company.AddClientAsync(new("Outro cliente fictício " + stamp, null, "Rua de outro cliente", "", ""), ct);
        var addressInput = new AddressInput(client, "Galpão", "30123-000", "Rua da oficina de teste", "8", "Centro", "Belo Horizonte", "MG");
        var address = await directory.SaveAddressAsync(null, addressInput, ct);
        var wrongAddress = await directory.SaveAddressAsync(null, addressInput with { ClientId = other }, ct);
        var phone = new ContactInput(client, "Contato fictício", null, null, "(31) 99999-0000", ClientDirectory.WhatsApp);
        var contact = await directory.SaveContactAsync(null, phone, ct);
        await directory.SaveContactAsync(null, phone with { Name = "Contato de telefone", PreferredChannel = "Telefone" }, ct);

        var choices = await work.ExtinguisherOrderOptionsAsync(client, ct);
        var location = Assert.Single(choices.Addresses);
        Assert.Equal(address, location.Id);
        Assert.Equal(contact, Assert.Single(choices.Contacts).Id);
        Assert.DoesNotContain("outro cliente", choices.Address);
        var opening = new ExtinguisherOrderInput("Coletar no galpão", new TimeOnly(15, 30), address, contact, 175.40m);
        var input = new NewWork(title, client, technician.User.Id, day, WorkshopOpening: opening);
        await Assert.ThrowsAsync<InvalidData>(() => work.CreateAsync(input with { WorkshopOpening = opening with { AddressId = wrongAddress } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => work.CreateAsync(input with { WorkshopOpening = opening with { EstimatedAmount = -1 } }, ct));
        var order = await work.CreateAsync(input, ct);
        var detail = await work.GetAsync(order, false, ct);
        Assert.Equal(new ExtinguisherOrderSummary("Coletar no galpão", new TimeOnly(15, 30), address, contact, location.Address, 175.40m), detail.WorkshopOpening);
        Assert.Equal(0m, detail.Order.Amount);

        var route = new ExtinguisherRouting(db, product, admin, audit, new(db, admin, audit, product, new EphemeralDataProtectionProvider()), work);
        Assert.Equal(location.Address, (await route.ChoicesAsync(null, ct)).Single(item => item.OrderId == order).Address);
        var board = new ExtinguisherBoard(db, admin, audit, work, product);
        var card = Assert.Single((await board.ReadAsync(new(null, title, null, day, day), ct)).Columns.SelectMany(column => column.Cards));
        Assert.Equal(930, card.PromisedMinute);
        Assert.Equal(175.40m, card.EstimatedAmount);

        var legacy = await work.CreateAsync(new("Ordem antiga " + stamp, client, technician.User.Id, day), ct);
        var legacyRow = (await work.GetAsync(legacy, false, ct)).Order;
        await route.SaveAsync(null, new(Guid.NewGuid(), day, technician.User.Id, null,
            $"Coleta | {legacyRow.Number} | | Endereço de parada já programada"), ct);
        await work.EditAsync(legacy, new(legacyRow.Title, client, technician.User.Id, day, legacyRow.Version,
            WorkshopOpening: new("Detalhes acrescentados", null, UpdateLinks: true)), ct);
        var legacyView = await work.GetAsync(legacy, false, ct);
        Assert.Equal("Endereço de parada já programada", legacyView.WorkshopOpening!.Address);
        await Assert.ThrowsAsync<InvalidData>(() => work.EditAsync(legacy,
            new(legacyView.Order.Title, client, technician.User.Id, day, legacyView.Order.Version, WorkshopOpening: opening), ct));

        var schedule = new ExtinguisherSchedule(db, admin, audit, work, product);
        var appointment = await schedule.SaveAsync(null, new(Guid.NewGuid(), "Coleta", client, order, null, null, null,
            technician.User.Id, day, new TimeOnly(9, 0), 15, null), ct);
        var document = new ExtinguisherAgendaDocuments(db, admin, audit, product, new EphemeralDataProtectionProvider());
        var pdfText = Encoding.Latin1.GetString((await document.PdfAsync(appointment, ct)).Content);
        Assert.Contains("Rua da oficina de teste, 8", pdfText);
        Assert.DoesNotContain("Rua da matriz", pdfText);

        await directory.SaveAddressAsync(address, addressInput with { Street = "Rua alterada", Version = 1 }, ct);
        var version = (await work.GetAsync(order, false, ct)).Order.Version;
        await work.EditAsync(order, new(title, client, technician.User.Id, day, version), ct);
        Assert.Equal(location.Address, (await work.GetAsync(order, false, ct)).WorkshopOpening!.Address);
        var outside = Service(await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ExtinguisherOrderOptionsAsync(client, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.GetAsync(order, false, ct));

        var member = await db.Memberships.SingleAsync(row => row.BranchId == admin.BranchId && row.AccountId == technician.User.Id, ct);
        member.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var limited = Service(technician);
        var technicalView = (await limited.GetAsync(order, false, ct)).WorkshopOpening!;
        Assert.Equal(location.Address, technicalView.Address);
        Assert.Null(technicalView.EstimatedAmount);
        Assert.Null(technicalView.ContactId);
        await Assert.ThrowsAsync<AccessDenied>(() => limited.ExtinguisherOrderOptionsAsync(client, ct));
        var edit = new EditWork(title, client, technician.User.Id, day, version + 1);
        await Assert.ThrowsAsync<AccessDenied>(() => limited.EditAsync(order, edit with
        {
            WorkshopOpening = new(null, null, EstimatedAmount: 10m)
        }, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => limited.EditAsync(order, edit with
        {
            WorkshopOpening = new(null, null, ContactId: contact)
        }, ct));

        var serial = "QA-OPEN-" + stamp;
        var asset = await new ExtinguisherAssets(db, admin, audit, new(db, admin, audit, product), product).SaveAsync(null,
            new(serial, client, "Galpão", "Pó ABC", "6 kg", "Fabricante fictício", day.AddDays(5), null, null, 0), ct);
        await Advance("recebimentos", new()
        {
            ["ponto"] = "Galpão", ["data"] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["origem"] = "Balcão", ["responsavel_entrada"] = "Recepção", ["equipamentos"] = serial
        });
        await Advance("lotes", []);
        await Advance("inspecoes", new()
        {
            [$"inspecao_{asset:N}_lacre"] = "Sim", [$"inspecao_{asset:N}_visual"] = "Adequada",
            [$"inspecao_{asset:N}_manometro"] = "Não se aplica", [$"inspecao_{asset:N}_resultado"] = "Aprovado",
            [$"inspecao_{asset:N}_revisao"] = day.AddDays(30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        });
        var quote = new WorkshopQuotes(db, admin, audit, product, work);
        Assert.Equal(175.40m, (await quote.SourceAsync(order, ct)).SuggestedPrice);
        Assert.False(await db.WorkshopReceivables.AnyAsync(row => row.OrderId == order, ct));
        await transaction.RollbackAsync(ct);

        WorkService Service(Access actor) => new(db, actor, new(db, actor), product);
        async Task Advance(string stage, Dictionary<string, string?> values)
        {
            var current = await work.GetAsync(order, false, ct);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), current.Order.Version, stage, values), false, ct);
        }
    }
}
