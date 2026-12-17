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
    public async Task ClimateClosingBillsDeferredOrdersOnceAndUsesTheExistingFiscalAndSettlementFlow()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var clients = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var billing = new ClimateBilling(db, admin, audit, product);
        var costs = new ClimateCosts(db, admin, audit, product);
        var fiscal = new FiscalDocuments(db, admin, audit, product);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var client = await clients.AddClientAsync(new("Tomador agrupado " + suffix, "13333000000100", "Rua fictícia, 1", "", ""), ct);
        var otherClient = await clients.AddClientAsync(new("Outro tomador " + suffix, null, "Rua fictícia, 2", "", ""), ct);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var iso = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await costs.SaveCommissionRuleAsync(null, new(Guid.NewGuid(), technician.User.Id, ClimateCosts.CommissionPercent, 10, true), ct);

        var first = await PrepareClimateClosingOrderAsync(work, client, technician.User.Id, "Limpeza " + suffix, today, ct);
        var second = await PrepareClimateClosingOrderAsync(work, client, technician.User.Id, "Revisão " + suffix, today, ct);
        var individual = await PrepareClimateClosingOrderAsync(work, client, technician.User.Id, "Cobrança individual " + suffix, today, ct);
        var other = await PrepareClimateClosingOrderAsync(work, otherClient, technician.User.Id, "Outra empresa atendida " + suffix, today, ct);
        await Assert.ThrowsAsync<InvalidData>(() => RegisterChargeAsync(first, "0", true));
        await Assert.ThrowsAsync<InvalidData>(() => RegisterChargeAsync(individual, "75.00", false, due: false));
        await RegisterChargeAsync(first, "150.00", true);
        await RegisterChargeAsync(second, "235.00", true);
        await RegisterChargeAsync(individual, "75.00", false);
        await RegisterChargeAsync(other, "40.00", true);

        var eligible = await billing.ClosingOptionsAsync(client, today, today, ct);
        Assert.Equal(new[] { first, second }.Order(), eligible.Orders.Select(row => row.Id).Order());
        Assert.DoesNotContain(eligible.Orders, row => row.Id == individual || row.Id == other);
        Assert.Empty((await billing.ClosingOptionsAsync(client, today.AddDays(1), today.AddDays(1), ct)).Orders);
        Assert.Null(await billing.ByOrderAsync(first, ct));
        Assert.NotNull(await billing.ByOrderAsync(individual, ct));
        await Assert.ThrowsAsync<InvalidData>(() => billing.RegisterOrderAsync(first, ct));

        var input = new ClimateClosingInput(Guid.NewGuid(), client, today, today, [first, second], 360, today, "Fechamento fictício " + suffix);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => billing.CloseOrdersAsync(input with { Orders = [first, other] }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => billing.CloseOrdersAsync(input with { Orders = [first, individual] }, ct));
        var id = await billing.CloseOrdersAsync(input, ct);
        Assert.Equal(id, await billing.CloseOrdersAsync(input with { Orders = [second, first], Amount = 360.00m }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => billing.CloseOrdersAsync(input with { Amount = 361 }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => billing.CloseOrdersAsync(input with { Operation = Guid.NewGuid(), Orders = [second] }, ct));
        Assert.Equal(id, await billing.RegisterOrderAsync(first, ct));
        Assert.Equal(id, await billing.ByOrderAsync(second, ct));
        Assert.Empty((await billing.ClosingOptionsAsync(client, today, today, ct)).Orders);
        var view = await billing.GetAsync(id, ct);
        Assert.Equal(360, view.Bill.Amount);
        Assert.Equal(385, view.Closing!.OriginalTotal);
        Assert.False(view.Bill.Editable);
        Assert.Equal(id, Assert.Single(await billing.ListAsync(null, null, null, null, first, null, null, 1, true, ct)).Id);

        var issuer = await fiscal.IssuerAsync(ct);
        await fiscal.SaveIssuerAsync(new("Emitente de demonstração", "92123456000100", "12345", "3106200",
            "Rua fictícia, 100", "30000-000", issuer.Version), ct);
        var fiscalKey = $"{FiscalDocuments.ClimateClosingSource}:{id:D}";
        Assert.Contains(await fiscal.SourcesAsync(suffix, fiscalKey, ct), row => row.Key == fiscalKey);
        var fiscalInput = new FiscalInput(Guid.NewGuid(), FiscalDocuments.Services, fiscalKey, FiscalDocuments.Sandbox,
            ServiceCode: "140101", ServiceDescription: "Serviços de climatização fictícios");
        var preview = await fiscal.PreviewAsync(null, fiscalInput, ct);
        Assert.Equal(id, preview.Snapshot.Item.ClimateBillId);
        Assert.Equal(360, preview.Snapshot.Item.Total);
        var draft = await fiscal.SaveAsync(null, fiscalInput with { Fingerprint = preview.Fingerprint }, ct);
        await Assert.ThrowsAsync<InvalidData>(() => billing.CancelAsync(id, view.Bill.Version, true, "Cancelamento de teste", ct));
        await fiscal.SetArchivedAsync(draft, 1, true, "Arquivar preparação de teste", ct);
        await billing.CancelAsync(id, view.Bill.Version, true, "Cancelar cobrança de teste", ct);
        await Assert.ThrowsAsync<InvalidData>(() => fiscal.SetArchivedAsync(draft, 2, false, null, ct));
        await billing.CancelAsync(id, view.Bill.Version + 1, false, null, ct);
        await fiscal.SetArchivedAsync(draft, 2, false, null, ct);
        view = await billing.GetAsync(id, ct);

        var commission = Assert.Single(await costs.CommissionsAsync(today, today, technician.User.Id, client, 1, ct), row => row.Order == first);
        var commissionDetail = await costs.DetailAsync(commission.Id, ct);
        Assert.Equal(id, commissionDetail.Payment?.SourceBill);
        await Assert.ThrowsAsync<InvalidData>(() => costs.ReleaseCommissionAsync(commission.Id, commissionDetail.Version, today, ct));
        var payment = await billing.PayAsync(id, new(Guid.NewGuid(), view.Bill.Version, today, 360, "Pix", null), ct);
        Assert.Equal(payment, Assert.Single((await billing.GetAsync(id, ct)).Payments).Id);
        Assert.Equal("Quitado", (await billing.GetAsync(id, ct)).Bill.Status);
        Assert.Equal("Disponível para repasse", (await costs.DetailAsync(commission.Id, ct)).Payment?.Status);
        _ = await costs.ReleaseCommissionAsync(commission.Id, commissionDetail.Version, today, ct);
        await tx.RollbackAsync(ct);

        async Task RegisterChargeAsync(Guid order, string amount, bool defer, bool due = true)
        {
            var detail = await work.GetAsync(order, false, ct);
            var fields = new Dictionary<string, string?> { ["valor"] = amount };
            if (defer) fields[ClimateBillingMode.Field] = ClimateBillingMode.Deferred;
            else if (due) fields["vencimento"] = iso;
            var done = await work.AdvanceAsync(order, new(Guid.NewGuid(), detail.Order.Version, "recebimentos", fields), false, ct);
            Assert.True(done.Completed);
        }
    }

    [Fact]
    public async Task ClimateClosingReleasesCancelledOrdersAndRestrictsRestoreAndBranchAccess()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var billing = new ClimateBilling(db, admin, audit, product);
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente fictício " + Guid.NewGuid().ToString("N")[..8],
            null, "Rua fictícia, 1", "", ""), ct);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var order = await PrepareClimateClosingOrderAsync(work, client, technician.User.Id, "Revisão para fechamento", today, ct);
        var detail = await work.GetAsync(order, false, ct);
        var ord = await work.AdvanceAsync(order, new(Guid.NewGuid(), detail.Order.Version, "recebimentos",
            new() { ["valor"] = "100.00", [ClimateBillingMode.Field] = ClimateBillingMode.Deferred }), false, ct);
        Assert.True(ord.Completed);
        var input = new ClimateClosingInput(Guid.NewGuid(), client, null, null, [order], 100, today, null);
        var id = await billing.CloseOrdersAsync(input, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => billing.SaveAsync(null,
            new(Guid.NewGuid(), client, null, order, ClimateBilling.Income, "Cobrança paralela", today, 99), ct));
        await billing.CancelAsync(id, 1, true, "Cliente solicitou ajuste", ct);
        Assert.Null(await billing.ByOrderAsync(order, ct));
        Assert.Single((await billing.GetAsync(id, ct)).Closing!.Orders);
        Assert.Single((await billing.ClosingOptionsAsync(client, null, null, ct)).Orders);
        await billing.CancelAsync(id, 2, false, null, ct);
        Assert.Equal(id, await billing.ByOrderAsync(order, ct));
        await billing.CancelAsync(id, 3, true, "Corrigir valor", ct);
        var replacement = await billing.CloseOrdersAsync(input with { Operation = Guid.NewGuid(), Amount = 95 }, ct);
        Assert.Equal(replacement, await billing.ByOrderAsync(order, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => billing.CancelAsync(id, 4, false, null, ct));

        var outside = admin.Units.First(unit => unit.BranchId != admin.BranchId && unit.Administrator);
        var other = await SignIn(db, "admin", outside.CompanyId, outside.BranchId);
        var forbidden = new ClimateBilling(db, other, new(db, other), product);
        await Assert.ThrowsAsync<MissingRecord>(() => forbidden.GetAsync(replacement, ct));
        await Assert.ThrowsAsync<InvalidData>(() => forbidden.ClosingOptionsAsync(client, null, null, ct));

        await SignIn(db, "tecnico", technician.CompanyId, technician.BranchId);
        var technical = new ClimateBilling(db, technician, new(db, technician), product);
        await Assert.ThrowsAsync<AccessDenied>(() => technical.ClosingOptionsAsync(client, null, null, ct));
        await tx.RollbackAsync(ct);
    }

    private static async Task<Guid> PrepareClimateClosingOrderAsync(WorkService work, Guid client, Guid technician, string title,
        DateOnly day, CancellationToken ct, Guid? equipment = null)
    {
        var id = await work.CreateAsync(new(title, client, technician, day, equipment), ct);
        var iso = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        (string Stage, Dictionary<string, string?> Fields)[] stages =
        [
            ("locais", new() { ["local"] = "Local fictício", ["ambiente"] = "Sala" }),
            ("equipamentos", new() { ["equipamento"] = "AT001", ["capacidade"] = "12000" }),
            ("contratos", new() { ["contrato"] = "Avulso", ["frequencia"] = "30" }),
            ("pmoc", new() { ["responsavel"] = "Técnico fictício", ["atividade"] = "Limpeza", ["revisao"] = iso }),
            ("agenda", new() { ["visita"] = iso, ["janela"] = "Manhã" }),
            ("ordens", new() { ["servico"] = "Manutenção fictícia", ["temperatura"] = "21" }),
            ("historico", new() { ["conclusao"] = "Serviço conferido" })
        ];
        foreach (var (stage, fields) in stages)
        {
            var detail = await work.GetAsync(id, false, ct);
            Assert.Equal(stage, detail.Next!.Key);
            var values = equipment.HasValue && (stage is "locais" or "equipamentos") ? [] : fields;
            await work.AdvanceAsync(id, new(Guid.NewGuid(), detail.Order.Version, stage, values), false, ct);
        }
        return id;
    }
}
