using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalRatesAndQuotePreserveTheirPriceThroughReservationAndBilling()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var work = new WorkService(db, access, audit, product);
        var catalog = new CatalogService(db, access, audit, product);
        var company = new CompanyService(db, access, audit);
        var pricing = new RentalPricing(db, access, audit, product);
        var quotes = new RentalQuotes(db, access, audit, work, company, pricing);
        var maintenance = new RentalMaintenanceService(db, access, audit, work, product);
        var calendar = new RentalAvailability(db, access, product);
        await work.ConfigureAsync(new([], product.CaseName), ct);
        var basis = RentalAvailability.Today;
        var start = basis.AddDays(5);
        var end = start.AddDays(8);
        var marker = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var code = "EQ-" + marker;
        var asset = await catalog.CreateAsync(new(code, "Gerador " + marker, "Gerador fictício", null, null), ct);
        var second = await catalog.CreateAsync(new("FR-" + marker, "Furadeira " + marker, "Equipamento fictício", null, null), ct);
        var client = (await company.OperationClientsAsync(ct)).First().LocalId;
        var firstRate = new RentalRateInput(Guid.NewGuid(), asset, basis, "80", "360", "610", "1100", "35");
        Assert.Equal(610, (await pricing.PreviewAsync(firstRate, 15, ct)).Subtotal);
        Assert.Equal(1180, (await pricing.PreviewAsync(firstRate, 31, ct)).Subtotal);
        Assert.Equal(440, (await pricing.PreviewAsync(firstRate, 8, ct)).Subtotal);
        Assert.Equal(7, (await pricing.PreviewAsync(firstRate with { Daily = null }, 1, ct)).ChargedDays);
        await Assert.ThrowsAsync<InvalidData>(() => pricing.PreviewAsync(firstRate with { Daily = "-80" }, 1, ct));
        var firstRateId = await pricing.SaveAsync(null, firstRate, ct);
        Assert.Equal(firstRateId, await pricing.SaveAsync(null, firstRate, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => pricing.SaveAsync(null, firstRate with { Operation = Guid.NewGuid() }, ct));
        await pricing.SaveAsync(null, firstRate with { Operation = Guid.NewGuid(), StartsOn = start.AddDays(1), Daily = "150", Weekly = null,
            Fortnightly = null, Monthly = null }, ct);
        await pricing.SaveAsync(null, new(Guid.NewGuid(), second, basis, "125", "480", "800", "1450", "15"), ct);

        var input = new RentalQuoteInput(Guid.NewGuid(), client, null, "Obra fictícia " + marker, "Rua de exemplo, 10", start, end,
            [asset, second], null, RentalQuotes.PercentDiscount, "10", true, "Solicitado no teste.");
        var preview = await quotes.PreviewAsync(null, input, ct);
        Assert.Equal(1045, preview.Snapshot.Subtotal);
        Assert.Equal(35, preview.Snapshot.Freight);
        Assert.Equal(104.50m, preview.Snapshot.Discount);
        Assert.Equal(975.50m, preview.Snapshot.Total);
        Assert.Equal(firstRateId, Assert.Single(preview.Snapshot.Lines, row => row.Asset == asset).Rate);
        await Assert.ThrowsAsync<InvalidData>(() => quotes.PreviewAsync(null, input with { Discount = "101" }, ct));
        var quotation = await quotes.SaveAsync(null, input with { PricingProof = preview.PricingProof }, ct);
        Assert.Equal(quotation, await quotes.SaveAsync(null, input, ct));
        var freightEdited = await quotes.PreviewAsync(quotation, input with { Version = 1, Freight = "20" }, ct);
        Assert.Equal(960.50m, freightEdited.Snapshot.Total);
        await quotes.SaveAsync(quotation, input with { Version = 1, Freight = "20", PricingProof = freightEdited.PricingProof }, ct);
        await quotes.ChangeAsync(quotation, new(2, "apresentar"), ct);
        await quotes.ChangeAsync(quotation, new(3, "aprovar", "Responsável de demonstração"), ct);
        await Assert.ThrowsAsync<InvalidData>(() => quotes.SaveAsync(quotation, input with { Version = 4 }, ct));
        await pricing.SaveAsync(firstRateId, firstRate with { Version = 1, Weekly = "380" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => quotes.SaveAsync(null, input with { Operation = Guid.NewGuid(), PricingProof = preview.PricingProof }, ct));
        var current = await quotes.ReadAsync(quotation, ct);
        Assert.Equal(960.50m, current.Scope.Total);
        Assert.Equal(1, Assert.Single(current.Scope.Lines, row => row.Asset == asset).RateVersion);
        var pdf = Encoding.Latin1.GetString(await quotes.PdfAsync(quotation, ct));
        Assert.Contains("960,50", pdf);
        Assert.Contains("Nota fiscal solicitada", pdf);
        Assert.Contains("Rua de exemplo, 10", pdf);

        var block = await maintenance.SaveAsync(null, new(Guid.NewGuid(), asset, null, "Revisão planejada", start, null, access.User.Id, null), ct);
        Assert.NotEmpty(await quotes.PreviewConversionAsync(quotation, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => quotes.ConvertAsync(quotation, current.Record.Version, ct));
        Assert.Null((await quotes.ReadAsync(quotation, ct)).Record.OrderId);
        await maintenance.ChangeAsync(block, 1, "cancelar", "Demanda desmarcada.", ct);
        Assert.Empty(await quotes.PreviewConversionAsync(quotation, ct));
        var converted = await quotes.ConvertAsync(quotation, current.Record.Version, ct);
        Assert.True(converted.Reserved);
        Assert.Equal("contratos", converted.NextStage);
        Assert.Equal(converted.Order, (await quotes.ConvertAsync(quotation, current.Record.Version, ct)).Order);
        Assert.Equal("Reservado", (await quotes.ReadAsync(quotation, ct)).Status);
        Assert.Equal(quotation, Assert.Single((await quotes.ListAsync(marker, "Reservado", 1, ct)).Rows).Record.Id);
        var records = await db.Reservations.Where(row => row.OrderId == converted.Order).OrderBy(row => row.Asset).ToListAsync(ct);
        Assert.Equal(2, records.Count);
        Assert.All(records, row => { Assert.Equal(start, row.Starts); Assert.Equal(end, row.Ends); });
        Assert.Equal(0, (await calendar.ReadAsync(new(null, marker, start, end, 2), ct)).Available);
        var order = await work.GetAsync(converted.Order, false, ct);
        Assert.Equal("960.50", WorkService.Parse(Assert.Single(order.History, row => row.Stage == "orcamentos").Values)["valor"]);
        Assert.Equal("960.50", (await work.RentalStageAsync(converted.Order, "receber", ct))!.Fields["valor"]);
        foreach (var stageKey in new[] { "contratos", "saidas", "devolucoes", "vistorias", "receber" })
        {
            var next = await work.GetAsync(converted.Order, false, ct);
            Assert.Equal(stageKey, next.Next?.Key);
            var values = Values(product.Slug, next.Next!);
            if (stageKey == "saidas") values["data"] = start.ToString("yyyy-MM-dd");
            if (stageKey == "devolucoes") { values["quantidade"] = "2"; values["data"] = end.ToString("yyyy-MM-dd"); }
            if (stageKey == "receber")
            {
                await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(converted.Order, new(Guid.NewGuid(), next.Order.Version, stageKey, values), false, ct));
                values.Remove("valor");
            }
            await work.AdvanceAsync(converted.Order, new(Guid.NewGuid(), next.Order.Version, stageKey, values), false, ct);
        }
        Assert.Equal(960.50m, (await work.GetAsync(converted.Order, false, ct)).Order.Amount);

        var attachedOrder = await work.CreateAsync(new("Proposta na operação " + marker, client, access.User.Id, end.AddDays(10)), ct);
        var attachedView = await work.GetAsync(attachedOrder, false, ct);
        await work.AdvanceAsync(attachedOrder, new(Guid.NewGuid(), attachedView.Order.Version, "acervo", new()
        { ["equipamento"] = code, ["condicao"] = "Conferir na retirada" }), false, ct);
        var source = await quotes.OriginAsync(attachedOrder, ct);
        var attached = input with { Operation = Guid.NewGuid(), Order = attachedOrder, Assets = [asset], From = end.AddDays(1), Until = end.AddDays(3) };
        Assert.Equal(asset, Assert.Single(source.Assets));
        var attachedId = await quotes.SaveAsync(null, attached, ct);
        var stage = await work.GetAsync(attachedOrder, false, ct);
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(attachedOrder, new(Guid.NewGuid(), stage.Order.Version, "orcamentos",
            new() { ["valor"] = "2", ["aceito"] = "true" }), false, ct));
        await quotes.ChangeAsync(attachedId, new(1, "aprovar", "Cliente de teste"), ct);
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(attachedOrder, new(Guid.NewGuid(), stage.Order.Version, "orcamentos",
            new() { ["valor"] = "2", ["aceito"] = "true" }), false, ct));
        await work.AdvanceAsync(attachedOrder, new(Guid.NewGuid(), stage.Order.Version, "orcamentos", []), false, ct);
        var ready = await work.GetAsync(attachedOrder, false, ct);
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(attachedOrder, new(Guid.NewGuid(), ready.Order.Version, "reservas",
            new() { ["quantidade"] = "2" }), false, ct));
        Assert.True((await quotes.ConvertAsync(attachedId, 2, ct)).Reserved);

        var review = new ApprovalRule(Guid.NewGuid(), "Conferir reserva", "reservas", ApprovalPolicies.BranchAdministrator, ApprovalPolicies.Always, null, null, null);
        await work.ConfigureAsync(new(new() { ["reservas"] = new(null, [], false, [review]) }, product.CaseName), ct);
        var needsApproval = await quotes.SaveAsync(null, input with { Operation = Guid.NewGuid(), Assets = [second], From = end.AddDays(10), Until = end.AddDays(11) }, ct);
        await quotes.ChangeAsync(needsApproval, new(1, "aprovar", "Cliente fictício"), ct);
        var pending = await quotes.ConvertAsync(needsApproval, 2, ct);
        Assert.True(pending.Pending);
        Assert.False(pending.Reserved);
        Assert.Equal(pending.Order, (await quotes.ConvertAsync(needsApproval, 2, ct)).Order);
        Assert.False(await db.Reservations.AnyAsync(row => row.OrderId == pending.Order, ct));

        var different = access.Units.First(unit => unit.Active && unit.BranchId != access.BranchId);
        var outsider = await SignIn(db, "admin", different.CompanyId, different.BranchId);
        var outsiderAudit = new AccessService(db, outsider);
        var outsidePrices = new RentalPricing(db, outsider, outsiderAudit, product);
        await Assert.ThrowsAsync<MissingRecord>(() => outsidePrices.ReadAsync(firstRateId, ct));
        var outsideQuotes = new RentalQuotes(db, outsider, outsiderAudit, new WorkService(db, outsider, outsiderAudit, product),
            new CompanyService(db, outsider, outsiderAudit), outsidePrices);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideQuotes.ReadAsync(quotation, ct));
    }
}
