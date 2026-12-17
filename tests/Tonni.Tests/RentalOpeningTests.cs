using System.Data;
using System.Globalization;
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
    public async Task RentalOpeningResumesReportedDeliveryAfterApprovalAndRequiredProof()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var reviewerId = (await SignIn(db, "tecnico")).User.Id;
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix))
            .AddBranchAsync("Retomada fictícia " + Guid.NewGuid().ToString("N")[..8], "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        db.Memberships.Add(new() { CompanyId = admin.CompanyId, BranchId = branch, AccountId = reviewerId,
            Role = Roles.Administrator, Permissions = Permission.Standard });
        await db.SaveChangesAsync(ct);
        var reviewer = await SignIn(db, "tecnico", admin.CompanyId, branch);
        var reviewWork = new WorkService(db, reviewer, new(db, reviewer), product);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product, new FileVerification(null, 0, false));
        var quotes = new RentalQuotes(db, admin, audit, work, company, new(db, admin, audit, product));
        var deliveries = new RentalDeliveries(db, admin, audit, product, work, new(db, admin, audit, product, new EphemeralDataProtectionProvider()));
        var opening = new RentalOpening(db, admin, audit, quotes, deliveries, work);
        var contractReview = new ApprovalRule(Guid.NewGuid(), "Conferir contrato", "contratos", ApprovalPolicies.BranchAdministrator,
            ApprovalPolicies.Always, null, null, null);
        var deliveryReview = contractReview with { Id = Guid.NewGuid(), Name = "Conferir entrega", Stage = RentalDeliveries.StageKey };
        await work.ConfigureAsync(new(new()
        {
            ["contratos"] = new(null, [], false, [contractReview]),
            [RentalDeliveries.StageKey] = new(null, ["comprovante_entrega"], false, [deliveryReview])
        }, product.CaseName), ct);

        var client = await company.AddClientAsync(new("Cliente fictício da retomada", null, "Rua fictícia", "", ""), ct);
        var asset = await new CatalogService(db, admin, audit, product).CreateAsync(new("BT-018", "Equipamento fictício", null, null, null), ct);
        var today = RentalAvailability.Today;
        var occurred = today.AddDays(-4);
        var hour = new TimeOnly(15, 20);
        var receiver = "Recebedora fictícia";
        var quote = new RentalQuoteInput(Guid.NewGuid(), client, null, "Entrega histórica", "Obra fictícia", today.AddDays(-6),
            today.AddDays(-2), [asset], "0", RentalQuotes.FixedDiscount, null, false, null);
        var intake = new RentalOpeningInput(quote, "230", today.AddDays(-2), "Cliente fictício", "CT-FICTÍCIO", RentalOpening.Delivered,
            occurred, hour, admin.User.Id, receiver);
        var preview = await opening.PreviewAsync(intake, ct);
        var command = intake with { Proof = preview.Proof, Confirmed = true };
        var submitted = await opening.CreateAsync(command, ct);
        Assert.True(submitted.PendingApproval);
        Assert.Null(submitted.Delivery);
        var contract = await work.GetAsync(submitted.Order, false, ct);
        var requested = Assert.Single(contract.Approvals!, row => row.Pending);
        await Assert.ThrowsAsync<AccessDenied>(() => work.DecideApprovalAsync(submitted.Order, requested.Id, new(contract.Order.Version, true, null), ct));
        await reviewWork.DecideApprovalAsync(submitted.Order, requested.Id, new(contract.Order.Version, true, null), ct);

        var ready = await work.GetAsync(submitted.Order, false, ct);
        var handoff = Assert.IsType<RentalHandoffContext>(ready.RentalHandoff);
        Assert.Equal(RentalDeliveries.SiteDelivery, handoff.Type);
        Assert.Equal(occurred, handoff.ReportedDay);
        Assert.Equal(receiver, handoff.ReportedReceiver);
        Assert.Equal("Obra fictícia", handoff.Address);
        Assert.Contains("15:20", handoff.Scheduled);
        Assert.Null(await deliveries.FindForOrderAsync(submitted.Order, ct));
        Assert.DoesNotContain(await deliveries.ContractOptionsAsync(null, ct), row => row.Order == submitted.Order);
        await Assert.ThrowsAsync<InvalidData>(() => deliveries.SaveAsync(null,
            new(Guid.NewGuid(), submitted.Order, "Outro endereço", occurred, hour, admin.User.Id), ct));
        var pendingFilter = new RentalDispatchFilter(ready.Order.Number, RentalDeliveries.PendingDispatch, RentalDeliveries.DeliveryFilter, occurred, occurred);
        var pendingRow = Assert.Single((await deliveries.ListDispatchesAsync(pendingFilter, ct)).Rows);
        Assert.Equal(submitted.Order, pendingRow.Order);
        Assert.Equal(occurred, pendingRow.PlannedDay);
        Assert.Empty((await deliveries.ListDispatchesAsync(pendingFilter with { Type = RentalDeliveries.PickupFilter }, ct)).Rows);

        var action = new WorkAction(Guid.NewGuid(), ready.Order.Version, RentalDeliveries.StageKey, []);
        var check = await work.PreviewRentalHandoffAsync(submitted.Order, ready.Order.Version, [], ct);
        Assert.Equal(occurred, check.Day);
        Assert.Equal(receiver, check.Receiver);
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(submitted.Order, action, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(submitted.Order, action with
        { Values = new() { ["data"] = today.AddDays(-3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) } }, false, ct));
        var proof = System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n% Comprovante ficticio\n%%EOF\n");
        action = action with { Files = new() { ["comprovante_entrega"] = new("entrega-ficticia.pdf", Convert.ToBase64String(proof)) } };
        var awaiting = await work.AdvanceAsync(submitted.Order, action, false, ct);
        Assert.True(awaiting.AwaitingApproval);
        Assert.Null(await deliveries.FindForOrderAsync(submitted.Order, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => work.AdvanceAsync(submitted.Order, action with
        { Values = new() { ["recebedor"] = "Outra pessoa" } }, false, ct));

        var reviewing = await work.GetAsync(submitted.Order, false, ct);
        var release = Assert.Single(reviewing.Approvals!, row => row.Pending);
        await reviewWork.DecideApprovalAsync(submitted.Order, release.Id, new(reviewing.Order.Version, true, null), ct);
        var result = await opening.CreateAsync(command, ct);
        Assert.True(result.Delivered);
        Assert.Equal("devolucoes", result.NextStage);
        Assert.Equal(submitted.Order, result.Order);
        var delivery = await deliveries.ReadAsync(result.Delivery!.Value, ct);
        Assert.Equal(ClimateAgenda.At(occurred, hour), delivery.ScheduledAt);
        Assert.Equal(admin.User.Id, delivery.ResponsibleId);
        Assert.Equal(RentalDeliveries.Completed, delivery.Status);
        var finished = await work.GetAsync(submitted.Order, false, ct);
        var entry = Assert.Single(finished.History, row => row.Stage == RentalDeliveries.StageKey);
        Assert.Equal(entry.Id, delivery.Event);
        Assert.Equal(receiver, WorkService.Parse(entry.Values)["recebedor"]);
        Assert.Equal(proof, (await work.DownloadStageFileAsync(submitted.Order, entry.Id, "comprovante_entrega", ct)).Content);
        Assert.Equal(submitted.Order, Assert.Single((await deliveries.ListDispatchesAsync(
            pendingFilter with { Status = RentalDeliveries.FinishedDispatch }, ct)).Rows).Order);
        Assert.True((await work.AdvanceAsync(submitted.Order, action, false, ct)).Repeated);
        Assert.Equal(1, await db.RentalDeliveries.CountAsync(row => row.OrderId == submitted.Order, ct));
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task RentalOpeningKeepsAcceptedTermsAndRegistersReservationContractAndDeliveryWithoutDuplicates()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix))
            .AddBranchAsync("Abertura fictícia " + Guid.NewGuid().ToString("N")[..8], "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var pricing = new RentalPricing(db, admin, audit, product);
        var quotes = new RentalQuotes(db, admin, audit, work, company, pricing);
        var deliveries = new RentalDeliveries(db, admin, audit, product, work, new(db, admin, audit, product, new EphemeralDataProtectionProvider()));
        var opening = new RentalOpening(db, admin, audit, quotes, deliveries, work);
        var catalog = new CatalogService(db, admin, audit, product);
        await work.ConfigureAsync(new([], product.CaseName), ct);
        var client = await company.AddClientAsync(new("Cliente fictício da abertura", null, "Rua fictícia", "", ""), ct);
        var asset = await catalog.CreateAsync(new("BE-010", "Betoneira fictícia", null, null, null), ct);
        var secondAsset = await catalog.CreateAsync(new("BE-011", "Compactador fictício", null, null, null), ct);
        var today = RentalAvailability.Today;
        var deliveredOn = today.AddDays(-1);
        var end = today.AddDays(2);
        var quote = new RentalQuoteInput(Guid.NewGuid(), client, null, "Locação por abertura", "Endereço de entrega fictício",
            deliveredOn, end, [asset], "20", RentalQuotes.PercentDiscount, "10", true, "Dados fictícios");
        var intake = new RentalOpeningInput(quote, "250", deliveredOn, "Cliente fictício", "CT-FICTÍCIO", RentalOpening.Delivered,
            deliveredOn, new(16, 0), admin.User.Id, "Recebedor fictício");
        var preview = await opening.PreviewAsync(intake, ct);
        Assert.Empty(preview.Conflicts);
        Assert.Equal(245m, preview.Price.Total);
        Assert.Equal(250m, Assert.Single(preview.Price.Lines).Price.Subtotal);
        await Assert.ThrowsAsync<InvalidData>(() => opening.CreateAsync(intake with { Proof = preview.Proof }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => opening.CreateAsync(intake with
        { Confirmed = true, Proof = preview.Proof, DueOn = today }, ct));
        Assert.False(await db.RentalQuotes.AnyAsync(row => row.Id == quote.Operation, ct));

        var confirmed = intake with { Confirmed = true, Proof = preview.Proof };
        var result = await opening.CreateAsync(confirmed, ct);
        Assert.True(result.Delivered);
        Assert.False(result.PendingApproval);
        Assert.Equal("devolucoes", result.NextStage);
        Assert.Equal(result, await opening.CreateAsync(confirmed, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => opening.CreateAsync(confirmed with { AgreedSubtotal = "251" }, ct));
        var saved = await quotes.ReadAsync(result.Quote, ct);
        Assert.Equal(RentalQuotes.Approved, saved.Record.State);
        Assert.Equal(result.Order, saved.Record.OrderId);
        Assert.Equal(deliveredOn, saved.Scope.Opening!.DueOn);
        Assert.True(saved.Record.Invoice);
        Assert.Equal(result.Order, (await deliveries.ReadAsync(result.Delivery!.Value, ct)).Order);
        Assert.Equal(RentalDeliveries.Completed, (await deliveries.ReadAsync(result.Delivery.Value, ct)).Status);
        var order = await work.GetAsync(result.Order, false, ct);
        Assert.Equal(["acervo", "orcamentos", "reservas", "contratos", "saidas"], order.History.OrderBy(row => row.ResultVersion).Select(row => row.Stage).ToArray());
        Assert.Equal("CT-FICTÍCIO", WorkService.Parse(Assert.Single(order.History, row => row.Stage == "contratos").Values)["contrato"]);
        var due = deliveredOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Assert.Equal(due, (await work.RentalStageAsync(result.Order, "receber", ct))!.Fields["vencimento"]);
        await work.AdvanceAsync(result.Order, new(Guid.NewGuid(), order.Order.Version, "devolucoes", new()
        { ["data"] = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["quantidade"] = "1" }), false, ct);
        await RegisterDefaultAsync("vistorias");
        var ready = await work.GetAsync(result.Order, true, ct);
        var settlement = await work.PreviewRentalSettlementAsync(result.Order, ready.Order.Version, [], ct);
        Assert.Equal(deliveredOn, settlement.DueOn);
        Assert.Equal(245m, settlement.Total);
        await work.AdvanceAsync(result.Order, new(Guid.NewGuid(), ready.Order.Version, "receber", []), false, ct);
        var receivable = await db.WorkshopReceivables.SingleAsync(row => row.OrderId == result.Order, ct);
        Assert.Equal(deliveredOn, receivable.DueOn);
        Assert.Equal(245m, receivable.Amount);

        var scheduledQuote = quote with { Operation = Guid.NewGuid(), From = today.AddDays(5), Until = today.AddDays(7), Assets = [asset, secondAsset], Invoice = false };
        var schedule = intake with { Quote = scheduledQuote, AgreedSubtotal = "310,01", Delivery = RentalOpening.Scheduled,
            DeliveryDay = today.AddDays(5), DueOn = today.AddDays(5), Receiver = null };
        var available = await opening.PreviewAsync(schedule, ct);
        Assert.Equal(310.01m, available.Price.Lines.Sum(row => row.Price.Subtotal));
        var planned = await opening.CreateAsync(schedule with { Confirmed = true, Proof = available.Proof }, ct);
        Assert.Equal(RentalDeliveries.Planned, (await deliveries.ReadAsync(planned.Delivery!.Value, ct)).Status);
        Assert.Equal(RentalDeliveries.StageKey, planned.NextStage);
        Assert.False(planned.Delivered);
        var competitor = schedule with { Quote = schedule.Quote with { Operation = Guid.NewGuid() } };
        var unavailable = await opening.PreviewAsync(competitor, ct);
        Assert.NotEmpty(unavailable.Conflicts);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => opening.CreateAsync(competitor with { Proof = unavailable.Proof, Confirmed = true }, ct));
        Assert.False(await db.RentalQuotes.AnyAsync(row => row.Id == competitor.Quote.Operation, ct));

        var rule = new ApprovalRule(Guid.NewGuid(), "Aprovar contrato", "contratos", ApprovalPolicies.BranchAdministrator, ApprovalPolicies.Always, null, null, null);
        await work.ConfigureAsync(new(new() { ["contratos"] = new(null, [], false, [rule]) }, product.CaseName), ct);
        var requiresApproval = schedule with { Quote = schedule.Quote with { Operation = Guid.NewGuid(), From = today.AddDays(14), Until = today.AddDays(18) },
            DeliveryDay = today.AddDays(14), DueOn = today.AddDays(18) };
        var requiresApprovalPreview = await opening.PreviewAsync(requiresApproval, ct);
        var pending = await opening.CreateAsync(requiresApproval with { Proof = requiresApprovalPreview.Proof, Confirmed = true }, ct);
        Assert.True(pending.PendingApproval);
        Assert.Equal("contratos", pending.NextStage);
        Assert.Null(pending.Delivery);
        Assert.Equal(today.AddDays(14), (await quotes.ReadAsync(pending.Quote, ct)).Scope.Opening!.DeliveryDay);
        await tx.RollbackAsync(ct);

        async Task RegisterDefaultAsync(string stage)
        {
            var current = await work.GetAsync(result.Order, true, ct);
            Assert.Equal(stage, current.Next?.Key);
            await work.AdvanceAsync(result.Order, new(Guid.NewGuid(), current.Order.Version, stage, Values(product.Slug, current.Next!)), false, ct);
        }
    }
}
