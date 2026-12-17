using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateCommercialConnectsOpportunityApprovalOrderBillingAndContract()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var company = new CompanyService(db, admin, audit);
        var plans = new ClimatePlans(db, admin, audit, work, product);
        var service = new ClimateCommercial(db, admin, audit, product, work, plans, company);
        var assets = new ClimateAssets(db, admin, audit, product);
        var marker = Guid.NewGuid().ToString("N")[..8];
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var scheduled = today.AddDays(3);
        var client = await company.AddClientAsync(new("Cliente comercial fictício " + marker, null, "Endereço de teste", "", ""), ct);
        var another = await company.AddClientAsync(new("Segundo cliente fictício " + marker, null, "Endereço de teste", "", ""), ct);
        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Local fictício", Address = "Rua fictícia, 10" }, ct);
        var room = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Sala de teste", Kind = "Escritório" }, ct);
        var model = await assets.SaveAsync("modelos-equipamentos", null, new() { Name = "Modelo comercial " + marker, Manufacturer = "Fabricante fictício",
            Kind = "Split", Capacity = 12000 }, ct);
        var asset = await assets.SaveAsync("equipamentos", null, new() { ParentId = room, ModelId = model, Code = "QA" + marker,
            Serial = "Série " + marker, Capacity = 12000 }, ct);

        var source = await work.CreateAsync(new("Visita de diagnóstico", client, admin.User.Id, scheduled, asset), ct);
        var opportunityInput = new ClimateOpportunityInput(Guid.NewGuid(), client, "Higienização " + marker, "Limpar os filtros do equipamento.",
            "Visita técnica", "Pessoa fictícia", "Alta", scheduled, 250, SourceOrderId: source);
        var opportunity = await service.SaveOpportunityAsync(null, opportunityInput, ct);
        Assert.Equal(opportunity, await service.SaveOpportunityAsync(null, opportunityInput, ct));
        await service.SaveOpportunityAsync(opportunity, opportunityInput with { Contact = "Contato atualizado", Version = 1 }, ct);
        Assert.Equal("Contato atualizado", (await service.OpportunityAsync(opportunity, ct)).Contact);
        Assert.Equal(opportunity, Assert.Single((await service.OpportunitiesAsync(new(marker, ClimateCommercial.Open, client), ct)).Rows).Id);
        Assert.Equal(250m, Assert.Single(await service.OpportunitySummaryAsync(new(marker, ClimateCommercial.Open, client), ct)).Estimate);
        Assert.Contains((await service.UnservedClientsAsync(marker, null, 1, ct)).Rows, row => row.LocalId == client);

        var quoteInput = new ClimateQuoteInput(Guid.NewGuid(), client, opportunity, asset, "Higienização " + marker, "Limpeza de filtros",
            [new("Serviço", "Higienização", 1, 200), new("Peça", "Filtro sintético", 2, 30)], 10, 5, today.AddDays(20), "Pix",
            "Atendimento em horário comercial", "Notas reservadas", "Garantia de demonstração", ClimateCommercial.WorkOrderDestination,
            scheduled, admin.User.Id, true);
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveQuoteAsync(null, quoteInput with { ClientId = another }, ct));
        var quote = await service.SaveQuoteAsync(null, quoteInput, ct);
        var draft = await service.QuoteAsync(quote, ct);
        Assert.Equal(255m, draft.Record.Total);
        Assert.Equal(ClimateCommercial.InProposal, (await service.OpportunityAsync(opportunity, ct)).Status);
        await Assert.ThrowsAsync<InvalidData>(() => service.SetOpportunityLostAsync(opportunity, 2, true, "Teste", ct));
        await service.SaveQuoteAsync(quote, quoteInput with { Terms = "Higienização em horário comercial", Version = draft.Record.Version }, ct);
        await service.DecideAsync(quote, new(2, ClimateCommercial.Presented, null), ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveQuoteAsync(quote, quoteInput with { Version = 3 }, ct));
        var accepted = await service.DecideAsync(quote, new(3, ClimateCommercial.Approved, "Aceite fictício por telefone"), ct);
        var orderId = Assert.IsType<Guid>(accepted.OrderId);
        var converted = await service.QuoteAsync(quote, ct);
        Assert.Equal(new[] { ClimateCommercial.Draft, ClimateCommercial.Draft, ClimateCommercial.Presented, ClimateCommercial.Approved, ClimateCommercial.Converted },
            converted.History.Select(row => row.Status));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.DecideAsync(quote, new(3, ClimateCommercial.Approved, "Reenvio"), ct));
        Assert.Equal(ClimateCommercial.Won, (await service.OpportunityAsync(opportunity, ct)).Status);
        var pdf = await service.QuotePdfAsync(quote, ct);
        Assert.Equal(converted.Code + ".pdf", pdf.Name);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf.Content, 0, 4));
        Assert.DoesNotContain("Notas reservadas", System.Text.Encoding.Latin1.GetString(pdf.Content));
        var linked = await work.GetAsync(orderId, false, ct);
        Assert.Equal(quote, linked.ClimateQuote!.Id);
        Assert.Equal(asset, linked.ClimateEquipment!.EquipmentId);
        Assert.Equal(admin.User.Id, linked.Order.AssignedId);
        Assert.Equal(255m, linked.ClimateQuote.Amount);
        Assert.Equal("Limpeza de filtros", linked.ClimateQuote.Scope);
        Assert.Contains(linked.ClimateQuote.PlannedItems!, item => item.Description == "Filtro sintético" && item.Quantity == 2);

        await Advance("locais", []);
        await Advance("equipamentos", []);
        await Advance("contratos", new() { ["contrato"] = "Atendimento avulso", ["frequencia"] = "30" });
        await Advance("pmoc", new() { ["responsavel"] = "Técnico fictício", ["atividade"] = "Limpeza", ["revisao"] = Iso(today) });
        await Advance("agenda", new() { ["visita"] = Iso(scheduled), ["janela"] = "Manhã" });
        await Advance("ordens", new() { ["servico"] = "Higienização", ["temperatura"] = "21" });
        Assert.DoesNotContain((await service.UnservedClientsAsync(marker, null, 1, ct)).Rows, row => row.LocalId == client);
        Assert.Contains((await service.UnservedClientsAsync(marker, today.AddDays(1), 1, ct)).Rows, row => row.LocalId == client);
        await Advance("historico", new() { ["conclusao"] = "Ordem de teste concluída." });
        await Assert.ThrowsAsync<InvalidData>(() => Advance("recebimentos", new() { ["valor"] = "1", ["vencimento"] = Iso(scheduled) }));
        await Advance("recebimentos", new() { ["vencimento"] = Iso(scheduled) });
        var bill = await db.ClimateBills.SingleAsync(row => row.OrderId == orderId && row.EventId != null, ct);
        Assert.Equal(255m, bill.Amount);

        var contractQuote = await service.SaveQuoteAsync(null, quoteInput with { Operation = Guid.NewGuid(), OpportunityId = null,
            Title = "Plano mensal " + marker, Destination = ClimateCommercial.ContractDestination, AutoOrder = false }, ct);
        await service.DecideAsync(contractQuote, new(1, ClimateCommercial.Presented, null), ct);
        await service.DecideAsync(contractQuote, new(2, ClimateCommercial.Approved, "Aceite fictício por escrito"), ct);
        var conversion = new ClimateQuoteConversion(Guid.NewGuid(), 3, scheduled, scheduled.AddMonths(12), 1, null);
        var contractResult = await service.ConvertAsync(contractQuote, conversion, ct);
        Assert.Equal(contractResult, await service.ConvertAsync(contractQuote, conversion, ct));
        var contract = await plans.ContractAsync(Assert.IsType<Guid>(contractResult.ContractId), ct);
        Assert.Equal(contractQuote, contract.QuoteOrigin!.Id);
        Assert.Equal(255m, contract.MonthlyValue);

        var sibling = await db.Memberships.AsNoTracking().FirstAsync(row => row.AccountId == admin.User.Id && row.BranchId != admin.BranchId && row.Active, ct);
        var outside = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var outsideAudit = new AccessService(db, outside);
        var outsideWork = new WorkService(db, outside, outsideAudit, product);
        var outsideService = new ClimateCommercial(db, outside, outsideAudit, product, outsideWork, new(db, outside, outsideAudit, outsideWork, product),
            new(db, outside, outsideAudit));
        await Assert.ThrowsAsync<MissingRecord>(() => outsideService.QuotePdfAsync(quote, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsideService.OpportunityAsync(opportunity, ct));
        var technician = await SignIn(db, "tecnico");
        var technicianAudit = new AccessService(db, technician);
        var technicianWork = new WorkService(db, technician, technicianAudit, product);
        var technicianService = new ClimateCommercial(db, technician, technicianAudit, product, technicianWork,
            new(db, technician, technicianAudit, technicianWork, product), new(db, technician, technicianAudit));
        var technicianClient = Assert.Single(await technicianService.ClientsAsync(ct), row => row.Name == "Edifício Alameda · Demonstração");
        var technicianInput = opportunityInput with { Operation = Guid.NewGuid(), ClientId = technicianClient.LocalId, SourceOrderId = null };
        await Assert.ThrowsAsync<AccessDenied>(() => technicianService.SaveOpportunityAsync(null, technicianInput, ct));
        var technicianOpportunity = await technicianService.SaveOpportunityAsync(null, technicianInput with { Estimate = null }, ct);
        Assert.Null((await technicianService.OpportunityAsync(technicianOpportunity, ct)).Estimate);
        await Assert.ThrowsAsync<AccessDenied>(() => technicianService.SaveQuoteAsync(null, quoteInput, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => technicianService.UnservedClientsAsync(null, null, 1, ct));
        await transaction.RollbackAsync(ct);

        async Task Advance(string stage, Dictionary<string, string?> values)
        {
            var order = await work.GetAsync(orderId, false, ct);
            Assert.Equal(stage, order.Next!.Key);
            await work.AdvanceAsync(orderId, new(Guid.NewGuid(), order.Order.Version, stage, values), false, ct);
        }
        static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    }
}
