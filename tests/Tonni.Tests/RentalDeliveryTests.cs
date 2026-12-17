using System.Data;
using System.Text;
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
    public async Task RentalDispatchListFindsLegacyAssetsAndIgnoresUnconfirmedFieldEvents()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var techId = (await SignIn(db, "tecnico")).User.Id;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var protection = new EphemeralDataProtectionProvider();
        var directory = new RentalDeliveries(db, admin, audit, product, work, new(db, admin, audit, product, protection));
        await work.ConfigureAsync(new([], product.CaseName), ct);
        var membership = await db.Memberships.SingleOrDefaultAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId
            && row.AccountId == techId, ct);
        if (membership is null)
        {
            db.Memberships.Add(new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = techId,
                Role = Roles.Technician, Permissions = [Permission.Operations] });
            await db.SaveChangesAsync(ct);
        }
        var marker = "SAI-TST-" + Guid.NewGuid().ToString("N")[..8];
        var document = string.Concat(Guid.NewGuid().ToString("N").Select(ch => (char)('0' + ch % 10)))[..14];
        var client = await company.AddClientAsync(new("Cliente " + marker, document, "Endereço de teste", "", ""), ct);
        var today = RentalAvailability.Today;
        var yesterday = today.AddDays(-1);
        var stage = Array.FindIndex(product.Stages, item => item.Key == RentalDeliveries.StageKey);
        var late = await PrepareAsync("Retirada antiga", stage, yesterday, techId);
        var complete = await PrepareAsync("Saída anterior", stage + 1, yesterday, null);
        var upcoming = await PrepareAsync("Retirada futura", stage, today.AddDays(1), null);
        await PrepareAsync("Contrato em preparação", stage - 1, yesterday, null);
        await new CatalogService(db, admin, audit, product).CreateAsync(new(marker + "-E", "Compactador " + marker, "Equipamento de teste", null, null), ct);
        Record(complete, held: false);
        Record(upcoming, held: true);
        await db.SaveChangesAsync(ct);

        var rows = await directory.ListDispatchesAsync(new(marker, null, null, null, null), ct);
        Assert.Equal(new(2, 1, 1), rows.Counts);
        Assert.Equal(late, rows.Rows[0].Order);
        Assert.Equal("Atrasada", rows.Rows[0].Status);
        Assert.Equal(yesterday, rows.Rows[0].PlannedDay);
        var mask = $"{document[..2]}.{document[2..5]}.{document[5..8]}/{document[8..12]}-{document[12..]}";
        Assert.Equal(late, Assert.Single((await directory.ListDispatchesAsync(new(mask, RentalDeliveries.LateDispatch, null, yesterday, yesterday), ct)).Rows).Order);
        var byName = Assert.Single((await directory.ListDispatchesAsync(new("Compactador " + marker, RentalDeliveries.FinishedDispatch,
            RentalDeliveries.PickupFilter, today, today), ct)).Rows);
        Assert.Equal(complete, byName.Order);
        Assert.Equal(today, byName.DispatchedOn);
        Assert.Equal(marker + "-E", Assert.Single(byName.Assets).Code);
        await Assert.ThrowsAsync<InvalidData>(() => directory.ListDispatchesAsync(new(marker, null, "desconhecido", null, null), ct));
        var tech = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var techAudit = new AccessService(db, tech);
        var techDirectory = new RentalDeliveries(db, tech, techAudit, product, new(db, tech, techAudit, product), new(db, tech, techAudit, product, protection));
        var assigned = await techDirectory.ListDispatchesAsync(new(marker, null, null, null, null), ct);
        Assert.Equal(new(1, 0, 1), assigned.Counts);
        Assert.Equal(late, Assert.Single(assigned.Rows).Order);

        async Task<Guid> PrepareAsync(string title, int step, DateOnly firstDay, Guid? assignedTo)
        {
            var id = await work.CreateAsync(new(title, client, assignedTo, today.AddDays(1)), ct);
            var order = await db.Orders.SingleAsync(row => row.Id == id, ct);
            order.Step = step;
            db.Reservations.Add(new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = id,
                Asset = marker + "-E", Starts = firstDay, Ends = firstDay.AddDays(2), Active = step == stage });
            await db.SaveChangesAsync(ct);
            return id;
        }

        void Record(Guid order, bool held)
        {
            db.WorkEvents.Add(new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = order, ActorId = admin.User.Id,
                OperationId = Guid.NewGuid(), Stage = RentalDeliveries.StageKey, Held = held, Created = DateTimeOffset.UtcNow,
                ResultVersion = 1, Values = System.Text.Json.JsonSerializer.Serialize(new { data = today.ToString("yyyy-MM-dd") }) });
        }
    }

    [Fact]
    public async Task RentalDeliveryScheduleBindsCustodyAndProofToTheReservation()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var verifier = new FileVerification(null, 0, false);
        var work = new WorkService(db, admin, audit, product, verifier);
        var company = new CompanyService(db, admin, audit);
        var pricing = new RentalPricing(db, admin, audit, product);
        var quotes = new RentalQuotes(db, admin, audit, work, company, pricing);
        var bookings = new RentalBookings(db, admin, audit, product, work, company, quotes, pricing);
        var protection = new EphemeralDataProtectionProvider();
        var deliveries = new RentalDeliveries(db, admin, audit, product, work, new(db, admin, audit, product, protection));
        var catalog = new CatalogService(db, admin, audit, product);
        await work.ConfigureAsync(new([], product.CaseName), ct);
        var today = RentalAvailability.Today;
        var day = today.AddDays(4);
        var end = day.AddDays(6);
        var client = (await company.OperationClientsAsync(ct)).First().LocalId;
        var marker = "ENT-TST-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var asset = await catalog.CreateAsync(new(marker, "Gerador fictício " + marker, "Equipamento de teste", null, null), ct);
        var secondAsset = await catalog.CreateAsync(new(marker + "-B", "Plataforma fictícia", "Equipamento de teste", null, null), ct);
        var firstBooking = await bookings.SaveAsync(null, new(Guid.NewGuid(), client, null, [asset], day, end, null, "150"), ct);
        var secondBooking = await bookings.SaveAsync(null, new(Guid.NewGuid(), client, null, [secondAsset], day, end, null, "180"), ct);
        var first = await bookings.ConfirmAsync(firstBooking, 1, ct);
        var second = await bookings.ConfirmAsync(secondBooking, 1, ct);
        var input = new RentalDeliveryInput(Guid.NewGuid(), first.Order, "Rua Fictícia, 20", day, new TimeOnly(9, 30), admin.User.Id);
        await Assert.ThrowsAsync<InvalidData>(() => deliveries.SaveAsync(null, input, ct));
        await RegisterAsync(work, first.Order, "contratos");
        await RegisterAsync(work, second.Order, "contratos");
        var pickup = Assert.Single((await deliveries.ListDispatchesAsync(new(first.Code, RentalDeliveries.PendingDispatch,
            RentalDeliveries.PickupFilter, day, day), ct)).Rows);
        Assert.Equal(first.Order, pickup.Order);
        Assert.Equal(marker, Assert.Single(pickup.Assets).Code);
        var unscheduled = await work.GetAsync(first.Order, false, ct);
        Assert.Equal(RentalDeliveries.StorePickup, unscheduled.RentalHandoff?.Type);
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(first.Order, new(Guid.NewGuid(), unscheduled.Order.Version, "saidas",
            new() { ["data"] = day.ToString("yyyy-MM-dd"), ["tipo"] = RentalDeliveries.SiteDelivery, ["recebedor"] = "Pessoa fictícia" }), false, ct));
        Assert.Contains(await deliveries.ContractOptionsAsync(null, ct), option => option.Order == first.Order);
        await Assert.ThrowsAsync<InvalidData>(() => deliveries.SaveAsync(null, input with { Day = end }, ct));
        var delivery = await deliveries.SaveAsync(null, input, ct);
        Assert.Equal(delivery, await deliveries.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => deliveries.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct));
        var otherInput = input with { Operation = Guid.NewGuid(), Order = second.Order };
        await Assert.ThrowsAsync<ConcurrentEdit>(() => deliveries.SaveAsync(null, otherInput, ct));
        var otherDelivery = await deliveries.SaveAsync(null, otherInput with { Time = new TimeOnly(15, 0) }, ct);
        await deliveries.SaveAsync(delivery, input with { Time = new TimeOnly(10, 30), Version = 1 }, ct);
        var view = await deliveries.ReadAsync(delivery, ct);
        Assert.Equal(new TimeOnly(10, 30), ClimateAgenda.LocalTime(view.ScheduledAt));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => deliveries.SaveAsync(delivery, input with { Version = 1 }, ct));
        await deliveries.CancelAsync(delivery, 2, "Horário fictício mudou.", ct);
        Assert.Equal(RentalDeliveries.Cancelled, (await deliveries.ReadAsync(delivery, ct)).Status);
        Assert.Equal(RentalBookings.Confirmed, (await bookings.ReadAsync(firstBooking, ct)).Summary.Status);
        Assert.Empty((await deliveries.ListDispatchesAsync(new(first.Code, null, RentalDeliveries.DeliveryFilter, null, null), ct)).Rows);
        await deliveries.SaveAsync(delivery, input with { Time = new TimeOnly(11, 30), Version = 3 }, ct);
        var planned = Assert.Single((await deliveries.ListDispatchesAsync(new("Gerador fictício " + marker, RentalDeliveries.PendingDispatch,
            RentalDeliveries.DeliveryFilter, day, day), ct)).Rows);
        Assert.Equal(delivery, planned.Delivery);
        Assert.Equal(new TimeOnly(11, 30), ClimateAgenda.LocalTime(planned.Appointment!.Value));
        var draft = await work.GetAsync(first.Order, false, ct);
        Assert.Equal(delivery, draft.RentalHandoff?.Delivery);
        Assert.Equal(marker, draft.RentalHandoff?.Equipment);
        Assert.Equal(1, draft.RentalHandoff?.Quantity);
        await Assert.ThrowsAsync<InvalidData>(() => work.EditAsync(first.Order,
            new(draft.Order.Title, client, null, day, draft.Order.Version), ct));
        var fields = new Dictionary<string, string?> { ["data"] = day.ToString("yyyy-MM-dd"), ["recebedor"] = "Pessoa fictícia de teste",
            ["tipo"] = RentalDeliveries.SiteDelivery };
        var preview = await work.PreviewRentalHandoffAsync(first.Order, draft.Order.Version,
            new(fields) { ["foto_retirada"] = "", ["comprovante_entrega"] = "" }, ct);
        Assert.Equal(day, preview.Day);
        Assert.Equal(marker, preview.Source.Equipment);
        Assert.DoesNotContain((await work.GetAsync(first.Order, false, ct)).History, row => row.Stage == "saidas");
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(first.Order, new(Guid.NewGuid(), draft.Order.Version, "saidas",
            new(fields) { ["equipamentos"] = marker + "-B" }), false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(first.Order, new(Guid.NewGuid(), draft.Order.Version, "saidas",
            new(fields) { ["data"] = day.AddDays(-1).ToString("yyyy-MM-dd") }), false, ct));
        var bytes = Encoding.ASCII.GetBytes("%PDF-1.4\n% Comprovante ficticio de locacao\n%%EOF\n");
        var actualDay = day.AddDays(1);
        var action = new WorkAction(Guid.NewGuid(), draft.Order.Version, "saidas", new(fields) { ["data"] = actualDay.ToString("yyyy-MM-dd") }, Files: new()
        {
            ["comprovante_entrega"] = new("comprovante-teste.pdf", Convert.ToBase64String(bytes))
        }, FieldReport: new(FieldReportInput.Completed, "Entrega fictícia sincronizada.", new(true, true, true, null)));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => work.AdvanceAsync(first.Order, action with { Version = draft.Order.Version - 1 }, true, ct));
        var deliveryResult = await work.AdvanceAsync(first.Order, action, true, ct);
        Assert.True((await work.AdvanceAsync(first.Order, action, true, ct)).Repeated);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => work.AdvanceAsync(first.Order, action with { Values = new(action.Values) { ["recebedor"] = "Outra pessoa" } }, true, ct));
        var confirmed = await deliveries.ReadAsync(delivery, ct);
        Assert.Equal(RentalDeliveries.Completed, confirmed.Status);
        Assert.Equal(delivery, Assert.Single((await deliveries.ListAsync(new(day, day, first.Order, first.Code, RentalDeliveries.Completed), ct)).Rows).Id);
        var completedDispatch = await deliveries.ListDispatchesAsync(new(first.Code, RentalDeliveries.FinishedDispatch,
            RentalDeliveries.DeliveryFilter, actualDay, actualDay), ct);
        Assert.Equal(new(0, 1, 0), completedDispatch.Counts);
        var dispatched = Assert.Single(completedDispatch.Rows);
        Assert.Equal(day, dispatched.PlannedDay);
        Assert.Equal(actualDay, dispatched.DispatchedOn);
        Assert.Empty((await deliveries.ListDispatchesAsync(new(first.Code, null, null, day, day), ct)).Rows);
        var current = await work.GetAsync(first.Order, false, ct);
        Assert.Equal("devolucoes", current.Next?.Key);
        var entry = Assert.Single(current.History, row => row.Stage == "saidas");
        Assert.Equal(confirmed.Event, entry.Id);
        Assert.Equal(deliveryResult.Version, entry.ResultVersion);
        Assert.Equal(marker, WorkService.Parse(entry.Values)["equipamentos"]);
        Assert.Equal(input.Address, WorkService.Parse(entry.Values)["endereco_entrega"]);
        var proof = await work.DownloadStageFileAsync(first.Order, entry.Id, "comprovante_entrega", ct);
        Assert.Equal(bytes, proof.Content);
        var documents = new StageDocuments(db, work, new(db, admin, audit, product), admin, audit, product);
        var document = new StageDocumentInput("comprovante-saida-locacao", entry.Id);
        var issued = await documents.IssueAsync(first.Order, document, ct);
        Assert.True((await documents.IssueAsync(first.Order, document, ct)).Repeated);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString((await documents.DownloadAsync(first.Order, issued.Id, ct)).Content));
        await Assert.ThrowsAsync<InvalidData>(() => RegisterAsync(work, first.Order, "devolucoes", day.AddDays(-1)));
        await RegisterAsync(work, first.Order, "devolucoes", day.AddDays(2));
        Assert.Equal("vistorias", (await work.GetAsync(first.Order, false, ct)).Next?.Key);

        var amendments = new RentalAmendments(db, admin, audit, product, bookings);
        var cancellation = await amendments.SaveAsync(null, new(Guid.NewGuid(), second.Order, RentalAmendments.Cancellation,
            null, "Cancelamento fictício com entrega agendada.", null), ct);
        await amendments.ApplyAsync(cancellation, 1, ct);
        Assert.Equal(RentalDeliveries.Cancelled, (await deliveries.ReadAsync(otherDelivery, ct)).Status);
        Assert.Equal(RentalBookings.Cancelled, (await bookings.ReadAsync(secondBooking, ct)).Summary.Status);

        var other = admin.Units.First(unit => unit.BranchId != admin.BranchId);
        var outside = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var outsideAudit = new AccessService(db, outside);
        var outsideWork = new WorkService(db, outside, outsideAudit, product, verifier);
        var outsideDeliveries = new RentalDeliveries(db, outside, outsideAudit, product, outsideWork, new(db, outside, outsideAudit, product, protection));
        await Assert.ThrowsAsync<MissingRecord>(() => outsideDeliveries.ReadAsync(delivery, ct));
        Assert.Empty((await outsideDeliveries.ListDispatchesAsync(new(first.Code, null, null, null, null), ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideWork.DownloadStageFileAsync(first.Order, entry.Id, "comprovante_entrega", ct));

        async Task RegisterAsync(WorkService service, Guid id, string stage, DateOnly? date = null)
        {
            var order = await service.GetAsync(id, false, ct);
            Assert.Equal(stage, order.Next?.Key);
            var inputValues = Values(product.Slug, order.Next!);
            if (date.HasValue) inputValues["data"] = date.Value.ToString("yyyy-MM-dd");
            await service.AdvanceAsync(id, new(Guid.NewGuid(), order.Order.Version, stage, inputValues), false, ct);
        }
    }
}
