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
    public async Task RentalInspectionReleasesOnlyTheReturnedUnitAndCarriesItsOutcomeToSettlement()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var techId = (await SignIn(db, "tecnico")).User.Id;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var verification = new FileVerification(null, 0, false);
        var work = new WorkService(db, admin, audit, product, verification);
        var company = new CompanyService(db, admin, audit);
        var pricing = new RentalPricing(db, admin, audit, product);
        var quotes = new RentalQuotes(db, admin, audit, work, company, pricing);
        var bookings = new RentalBookings(db, admin, audit, product, work, company, quotes, pricing);
        var availability = new RentalAvailability(db, admin, product);
        var catalog = new CatalogService(db, admin, audit, product);
        var inventory = new RentalAssets(db, admin, audit, product, catalog, verification);
        var rule = new ApprovalRule(Guid.NewGuid(), "Conferência de liberação", "vistorias", ApprovalPolicies.BranchAdministrator,
            ApprovalPolicies.EqualsValue, "estado", "Adequada", null);
        await work.ConfigureAsync(new(new() { ["vistorias"] = new(null, [], false, [rule]) }, product.CaseName), ct);
        if (!await db.Memberships.AnyAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId && row.AccountId == techId, ct))
        {
            db.Memberships.Add(new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = techId, Role = Roles.Technician,
                Permissions = [Permission.Operations] });
            await db.SaveChangesAsync(ct);
        }
        var marker = "QA-VT-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var first = marker + "-A";
        var second = marker + "-B";
        var last = marker + "-C";
        var inputA = new RentalAssetInput(first, "Gerador fictício A", "Equipamentos fictícios", "Teste", 1, Fees: new(150m, 12.5m));
        var inputB = new RentalAssetInput(second, "Gerador fictício B", "Equipamentos fictícios", "Teste", 1, Fees: new(40m, 15m));
        var assetA = Assert.Single(await inventory.SaveAsync(null, inputA, null, ct));
        var assetB = Assert.Single(await inventory.SaveAsync(null, inputB, null, ct));
        var assetC = await catalog.CreateAsync(new(last, "Gerador fictício C", "Teste", null, null), ct);
        var start = RentalAvailability.Today.AddDays(4);
        var due = start.AddDays(4);
        var client = (await company.OperationClientsAsync(ct)).First().LocalId;
        var order = await CreateRentalAsync([assetA, assetB], start, due);
        await inventory.SaveAsync(assetA, inputA with { Version = 1, Fees = new(200m, 120m) }, null, ct);
        await inventory.SaveAsync(assetB, inputB with { Version = 1, Fees = new(400m, 500m) }, null, ct);
        Assert.Equal(120m, (await inventory.GetAsync(assetA, ct)).Fees!.Cleaning);
        await Assert.ThrowsAsync<InvalidData>(() => inventory.SaveAsync(assetA, inputA with { Version = 2, Fees = new(-1m, 12.5m) }, null, ct));
        Assert.Equal(RentalAssets.Rented, (await inventory.GetAsync(assetA, ct)).Situation);
        var initial = await work.GetAsync(order, false, ct);
        await work.EditAsync(order, new(initial.Order.Title, client, techId, start, initial.Order.Version), ct);
        var view = await work.GetAsync(order, false, ct);
        var firstReturn = new Dictionary<string, string?> { ["data"] = Iso(due.AddDays(-2)), ["equipamentos_devolvidos"] = first };
        var preview = await work.PreviewRentalIntakeAsync(order, view.Order.Version, firstReturn, ct);
        Assert.Equal("Parcial", preview.Type);
        Assert.Equal(1, preview.Remaining);
        Assert.Equal(2, preview.Early);
        Assert.Equal(0, (await availability.ReadAsync(new(null, first, start, due), ct)).Available);
        await AdvanceAsync(work, order, "devolucoes", firstReturn);
        Assert.Equal(RentalAssets.Returned, (await inventory.GetAsync(assetA, ct)).Situation);
        Assert.Contains((await inventory.DetailAsync(assetA, ct)).History, entry => entry.Action == "Equipamento devolvido" && entry.Order == order);
        view = await work.GetAsync(order, false, ct);
        Assert.True(view.RentalCustody!.CanInspect);
        Assert.Equal(first, Assert.Single(view.RentalCustody.InspectionOptions).Code);
        Assert.Contains(await work.StageOrdersAsync(product.StageOf("vistorias")!, false, view.Order.Number, 0, 50, ct), row => row.Id == order);
        Assert.Equal(0, (await availability.ReadAsync(new(null, first, start, due), ct)).Available);
        await Assert.ThrowsAsync<InvalidData>(() => AdvanceAsync(work, order, "devolucoes", firstReturn));

        var inspection = new Dictionary<string, string?> { ["equipamento"] = first, ["estado"] = "Adequada", ["destino"] = WorkService.AvailableStock };
        await Assert.ThrowsAsync<InvalidData>(() => work.PreviewRentalInspectionAsync(order, view.Order.Version,
            new(inspection) { ["equipamento"] = second }, ct));
        inspection[RentalIndemnities.CleaningRequired] = "true";
        await Assert.ThrowsAsync<InvalidData>(() => work.PreviewRentalInspectionAsync(order, view.Order.Version, inspection, ct));
        inspection["observacoes"] = "Limpeza extra da carcaça na devolução fictícia.";
        var good = await work.PreviewRentalInspectionAsync(order, view.Order.Version, inspection, ct);
        Assert.Equal(2, good.Unit.Early);
        Assert.True(good.CleaningRequired);
        var tech = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var technicianWork = new WorkService(db, tech, new(db, tech), product, verification);
        var techAudit = new AccessService(db, tech);
        var techInventory = new RentalAssets(db, tech, techAudit, product, new(db, tech, techAudit, product), verification);
        await Assert.ThrowsAsync<AccessDenied>(() => techInventory.SaveAsync(assetA, inputA with { Version = 2 }, null, ct));
        if (!tech.Unit.Can(Permission.Finance)) Assert.Null((await techInventory.GetAsync(assetA, ct)).Fees);
        var queued = await technicianWork.AdvanceAsync(order, new(Guid.NewGuid(), view.Order.Version, "vistorias", inspection,
            FieldReport: new(FieldReportInput.Completed, "Vistoria fictícia")), true, ct);
        Assert.True(queued.AwaitingApproval);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        Assert.Equal(0, (await availability.ReadAsync(new(null, first, start, due), ct)).Available);
        var approval = Assert.Single((await work.GetAsync(order, false, ct)).Approvals!, row => row.Pending);
        Assert.True(approval.CanDecide);
        await work.DecideApprovalAsync(order, approval.Id, new(queued.Version, true, "Vistoria fictícia conferida"), ct);
        Assert.Equal(1, (await availability.ReadAsync(new(null, first, start, due), ct)).Available);
        Assert.Equal(0, (await availability.ReadAsync(new(null, second, start, due), ct)).Available);
        Assert.Equal("devolucoes", (await work.GetAsync(order, false, ct)).Next!.Key);

        await AdvanceAsync(work, order, "devolucoes", new() { ["data"] = Iso(due.AddDays(2)), ["equipamentos_devolvidos"] = second });
        var damaged = new Dictionary<string, string?> { ["equipamento"] = second, ["estado"] = WorkService.DamagedUnit,
            ["destino"] = WorkService.MaintenanceStock, ["observacoes"] = "Cabo avariado no cenário fictício." };
        view = await work.GetAsync(order, false, ct);
        await Assert.ThrowsAsync<InvalidData>(() => work.PreviewRentalInspectionAsync(order, view.Order.Version,
            new(damaged) { ["destino"] = WorkService.AvailableStock }, ct));
        Assert.Equal(2, (await work.PreviewRentalInspectionAsync(order, view.Order.Version, damaged, ct)).Unit.Late);
        const string png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jP1sAAAAASUVORK5CYII=";
        var action = new WorkAction(Guid.NewGuid(), view.Order.Version, "vistorias", damaged, Files: new()
            { ["foto_vistoria"] = new("avaria-ficticia.png", png) });
        await work.AdvanceAsync(order, action, false, ct);
        Assert.True((await work.AdvanceAsync(order, action, false, ct)).Repeated);
        var settled = await work.GetAsync(order, false, ct);
        Assert.Equal("receber", settled.Next!.Key);
        Assert.Equal(1, settled.RentalCustody!.Damaged);
        Assert.Equal(first, Assert.Single(settled.RentalCustody.Units, row => row.CleaningRequired).Code);
        Assert.Equal(1, settled.RentalCustody.LateUnits);
        Assert.Equal(1, settled.RentalCustody.EarlyUnits);
        var latest = Assert.Single(settled.History, row => row.Stage == "vistorias" && WorkService.Parse(row.Values).GetValueOrDefault("equipamento") == second);
        var maintenance = new RentalMaintenanceService(db, admin, audit, work, product);
        Assert.Equal(second, Assert.Single((await maintenance.ListAsync(assetB, null, null, 1, ct, latest.Id)).Rows).AssetCode);
        Assert.Equal(0, (await availability.ReadAsync(new(null, second, due.AddDays(3), due.AddDays(6)), ct)).Available);
        Assert.Equal(Convert.FromBase64String(png), (await work.DownloadStageFileAsync(order, latest.Id, "foto_vistoria", ct)).Content);
        var documents = new StageDocuments(db, work, new(db, admin, audit, product), admin, audit, product);
        var inspectionDocuments = await documents.ReadAsync(order, "vistorias", ct);
        Assert.Equal(new[] { second, first }, inspectionDocuments.Options.Select(option => option.SourceLabel));
        Assert.True(WorkService.RentalInspectionRoutedToMaintenance(latest));
        Assert.False(WorkService.RentalInspectionRoutedToMaintenance(settled.History.Single(row => row.Stage == "vistorias"
            && WorkService.Parse(row.Values).GetValueOrDefault("equipamento") == first)));
        var doc = await documents.IssueAsync(order, new("termo-vistoria-locacao", latest.Id), ct);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString((await documents.DownloadAsync(order, doc.Id, ct)).Content));
        var contractEvent = Assert.Single(settled.History, row => row.Stage == "contratos");
        var contractDocument = await documents.IssueAsync(order, new("contrato-locacao", contractEvent.Id), ct);
        var contractText = Encoding.Latin1.GetString((await documents.DownloadAsync(order, contractDocument.Id, ct)).Content);
        Assert.Contains("Valores de indenização por unidade", contractText);
        Assert.Contains("12,50", contractText);
        Assert.Contains("40,00", contractText);
        Assert.DoesNotContain("500,00", contractText);
        await Assert.ThrowsAsync<InvalidData>(() => AdvanceAsync(work, order, "receber", new() { ["ajuste_devolucao"] = "-25" }));
        var today = WorkshopPayables.Today;
        var accounts = new WorkshopReceivables(db, admin, audit, product);
        var terms = await new RentalLateCharges(db, admin, audit, product).SaveAsync(new(2m, 1m), ct);
        var reportBefore = Assert.Single(await company.ReportAsync(today, today, null, false, false, ct));
        var settlement = new Dictionary<string, string?> { ["ajuste_devolucao"] = "-25", ["motivo_ajuste"] = "Antecipação conferida.",
            ["vencimento"] = Iso(today.AddDays(8)), ["meio"] = "Pix" };
        var financialPreview = await work.PreviewRentalSettlementAsync(order, settled.Order.Version, settlement, ct);
        const decimal finalAmount = 227.50m;
        Assert.Equal(40m, financialPreview.Damage);
        Assert.Equal(12.50m, financialPreview.Cleaning);
        Assert.Equal(new[] { first, second }, financialPreview.Indemnities.Select(item => item.Code));
        Assert.Equal(finalAmount, financialPreview.Total);
        await Assert.ThrowsAsync<InvalidData>(() => AdvanceAsync(work, order, "receber", settlement));
        Assert.Null(await accounts.FindByOrderAsync(order, ct));
        settlement[RentalIndemnities.Confirmed] = "true";
        var finish = new WorkAction(Guid.NewGuid(), settled.Order.Version, "receber", settlement);
        var closed = await work.AdvanceAsync(order, finish, false, ct);
        Assert.True(closed.Completed);
        Assert.True((await work.AdvanceAsync(order, finish, false, ct)).Repeated);
        var finalOrder = await work.GetAsync(order, false, ct);
        Assert.Equal(finalAmount, finalOrder.Order.Amount);
        var bill = WorkService.Parse(Assert.Single(finalOrder.History, row => row.Stage == "receber").Values);
        Assert.Equal("40.00", bill["indenizacao_avaria"]);
        Assert.Equal("12.50", bill["indenizacao_limpeza"]);
        var charge = Assert.IsType<Guid>(await accounts.FindByOrderAsync(order, ct));
        Assert.Equal(charge, await accounts.RegisterLegacyOrderAsync(order, ct));
        var account = await accounts.GetAsync(charge, ct);
        Assert.Equal(terms, account.ChargeTerms);
        Assert.Equal(order, account.Header.OrderId);
        Assert.Equal($"Contrato fictício · {settled.Order.Number}", account.Header.Reference);
        Assert.Equal(0m, account.Header.Received);
        Assert.Equal(finalAmount, account.Header.Balance);
        Assert.Equal(financialPreview.DueOn, account.Header.DueOn);
        var schedule = new ReceivableScheduleInput(account.Header.Version, [new(today.AddDays(8), 100), new(today.AddDays(16), finalAmount - 100m)]);
        Assert.Equal(2, (await accounts.PreviewScheduleAsync(charge, schedule, ct)).Count);
        await accounts.SetScheduleAsync(charge, schedule, ct);
        account = await accounts.GetAsync(charge, ct);
        var payment = new ReceivablePaymentInput(Guid.NewGuid(), account.Header.Version, today, 30, "Pix", "Comprovante fictício", 1);
        Assert.Equal(70m, (await accounts.PreviewPaymentAsync(charge, payment, ct)).RemainingBalance);
        var entry = await accounts.ReceiveAsync(charge, payment, ct);
        Assert.True((await accounts.ReceiveAsync(charge, payment, ct)).Repeated);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => accounts.ReceiveAsync(charge, payment with { Operation = Guid.NewGuid() }, ct));
        var receipt = await accounts.ReceiptAsync(charge, entry.Id, ct);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(receipt.Content));
        Assert.False(receipt.Reversed);
        account = await accounts.GetAsync(charge, ct);
        Assert.Equal(finalAmount - 30m, account.Header.Balance);
        var reportPaid = Assert.Single(await company.ReportAsync(today, today, null, false, false, ct));
        Assert.Equal(finalAmount, reportPaid.Revenue - reportBefore.Revenue);
        Assert.Equal(30m, reportPaid.NetReceipts - reportBefore.NetReceipts);
        var reversal = new PayableReversalInput(Guid.NewGuid(), account.Header.Version, "Baixa fictícia em duplicidade");
        Assert.False((await accounts.ReverseAsync(charge, entry.Id, reversal, ct)).Repeated);
        Assert.True((await accounts.ReverseAsync(charge, entry.Id, reversal, ct)).Repeated);
        account = await accounts.GetAsync(charge, ct);
        Assert.Equal(finalAmount, account.Header.Balance);
        Assert.Equal(100m, account.Parts[0].Balance);
        Assert.True((await accounts.ReceiptAsync(charge, entry.Id, ct)).Reversed);
        Assert.Equal(reportBefore.NetReceipts, Assert.Single(await company.ReportAsync(today, today, null, false, false, ct)).NetReceipts);
        Assert.Equal(2, (await accounts.ListAsync(account.Header.Number, null, null, null, 1, 25, true, ct, byPart: true)).Count);

        var recorded = DateTimeOffset.UtcNow.AddDays(-10);
        var previousOrder = new WorkOrder { CompanyId = admin.CompanyId, BranchId = admin.BranchId, ClientUnitId = client,
            Title = "Locação fictícia encerrada antes da carteira", Created = recorded.AddDays(-5), Closed = recorded, Due = recorded,
            Step = product.Stages.Length, Version = 9, Amount = 135m };
        var previousBill = new WorkEvent { CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = previousOrder.Id,
            ActorId = admin.User.Id, OperationId = Guid.NewGuid(), ResultVersion = previousOrder.Version, ResultStep = previousOrder.Step,
            ResultCompleted = true, Stage = "receber", Values = "{\"valor\":\"140.00\",\"ajuste_devolucao\":\"-5\"}", Created = recorded };
        db.AddRange(previousOrder, previousBill);
        await db.SaveChangesAsync(ct);
        Assert.Null(await accounts.FindByOrderAsync(previousOrder.Id, ct));
        var legacyCharge = await accounts.RegisterLegacyOrderAsync(previousOrder.Id, ct);
        var legacyAccount = await accounts.GetAsync(legacyCharge, ct);
        Assert.Null(legacyAccount.ChargeTerms);
        Assert.Equal(135m, legacyAccount.Header.Amount);
        Assert.Equal(today.AddDays(-10), legacyAccount.Header.DueOn);
        Assert.Equal(legacyCharge, await accounts.RegisterLegacyOrderAsync(previousOrder.Id, ct));

        var historical = await CreateRentalAsync([assetA, assetC], due.AddDays(7), due.AddDays(10));
        await AdvanceAsync(work, historical, "devolucoes", new() { ["data"] = Iso(due.AddDays(8)), ["quantidade"] = "1" });
        var lot = Assert.Single((await work.GetAsync(historical, false, ct)).RentalCustody!.Returns);
        Assert.Equal(1, lot.Unidentified);
        await AdvanceAsync(work, historical, "devolucoes", new() { ["data"] = Iso(due.AddDays(9)), ["equipamentos_devolvidos"] = last });
        await AdvanceAsync(work, historical, "vistorias", new(damaged) { ["equipamento"] = first,
            [WorkService.RentalReturnOrigin] = lot.Id.ToString("D") });
        Assert.Contains((await work.GetAsync(historical, false, ct)).RentalCustody!.Units, unit => unit.Code == first && unit.ReturnEvent == lot.Id);

        var other = admin.Units.First(unit => unit.BranchId != admin.BranchId);
        var outside = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var outsideWork = new WorkService(db, outside, new(db, outside), product, verification);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideWork.DownloadStageFileAsync(order, latest.Id, "foto_vistoria", ct));
        var outsideAccounts = new WorkshopReceivables(db, outside, new(db, outside), product);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideAccounts.ReceiptAsync(charge, entry.Id, ct));
        await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var restrictedAccounts = new WorkshopReceivables(db, tech, new(db, tech), product);
        if (!tech.Unit.Can(Permission.Finance)) await Assert.ThrowsAsync<AccessDenied>(() => restrictedAccounts.GetAsync(charge, ct));

        async Task<Guid> CreateRentalAsync(Guid[] assets, DateOnly from, DateOnly end)
        {
            var booking = await bookings.SaveAsync(null, new(Guid.NewGuid(), client, null, assets, from, end, null, "200"), ct);
            var confirmed = await bookings.ConfirmAsync(booking, 1, ct);
            await AdvanceAsync(work, confirmed.Order, "contratos", new() { ["contrato"] = "Contrato fictício", ["responsavel"] = "Recepção fictícia" });
            await AdvanceAsync(work, confirmed.Order, "saidas", new() { ["data"] = Iso(from), ["recebedor"] = "Recepção fictícia" });
            return confirmed.Order;
        }

        async Task<WorkResult> AdvanceAsync(WorkService service, Guid id, string stage, Dictionary<string, string?> values)
        {
            var current = await service.GetAsync(id, false, ct);
            return await service.AdvanceAsync(id, new(Guid.NewGuid(), current.Order.Version, stage, values), false, ct);
        }
        static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd");
    }
}
