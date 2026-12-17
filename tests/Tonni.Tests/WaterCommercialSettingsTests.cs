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
    public async Task WaterCommercialSettingsFreezeQuotesAndNewReceiptsInTheirBranch()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var settings = new WorkshopCommercialSettings(db, admin, audit, product);
        var inventory = new WaterInventory(db, admin, audit, product);
        var vessels = new WaterVessels(db, admin, audit, inventory);
        var contracts = new WaterSupplyContracts(db, admin, audit, inventory, vessels);
        var counter = new WaterCounterSales(db, admin, audit, inventory, vessels);
        var receivables = new WorkshopReceivables(db, admin, audit, product);
        var companies = new CompanyService(db, admin, audit);
        var today = WaterPricing.Today;
        var tag = Guid.NewGuid().ToString("N")[..9];
        const string firstFooter = "Obrigado pela compra de teste";
        const string secondFooter = "Novo rodape de teste";
        const string firstDeposit = "Banco ficticio A / agencia de teste";
        const string secondDeposit = "Banco ficticio B / conta de teste";
        const string firstEmail = "cotacao-original@example.invalid";
        const string secondEmail = "cotacao-nova@example.invalid";
        var baseline = await settings.GetAsync(ct);
        var first = baseline with { ValidityDays = 24, ReceiptFooter = firstFooter, Contacts = new(firstDeposit, "(31) 99999-0012", firstEmail) };
        await Assert.ThrowsAsync<InvalidData>(() => settings.SaveAsync(first with { ValidityDays = 0 }, ct));
        await settings.SaveAsync(first, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => settings.SaveAsync(first, ct));
        var saved = await settings.GetAsync(ct);
        Assert.Equal(new WorkshopCommercialContacts(firstDeposit, "5531999990012", firstEmail), saved.Contacts);

        var client = await companies.AddClientAsync(new("Cliente comercial fictício " + tag, null, "Rua fictícia, 18 · Belo Horizonte/MG", "", ""), ct);
        var item = await new CatalogService(db, admin, audit, product).CreateAsync(new(tag, "Galão fictício", null, 20, 18m), ct);
        var contractInput = new WaterSupplyInput(Guid.NewGuid(), client, item, null, 2, "18", "5", "40",
            WaterSupplyContracts.Monthly, today, today, today.AddMonths(2), "Condicoes comerciais iniciais");
        var contract = await contracts.SaveAsync(null, contractInput, ct);
        var draft = (await contracts.QuotesAsync(contract, 1, ct)).Draft!;
        Assert.Equal((today.AddDays(24), firstEmail), (draft.SuggestedThrough, draft.ReplyTo));
        var firstQuote = new WaterSupplyQuoteInput(Guid.NewGuid(), draft.ContractVersion, draft.SettingsVersion, draft.SuggestedThrough);
        await Assert.ThrowsAsync<InvalidData>(() => contracts.IssueQuoteAsync(contract, firstQuote with { ValidThrough = today.AddDays(-1) }, ct));
        var quote = await contracts.IssueQuoteAsync(contract, firstQuote, ct);
        Assert.Equal(quote, await contracts.IssueQuoteAsync(contract, firstQuote, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => contracts.IssueQuoteAsync(contract, firstQuote with { ValidThrough = today.AddDays(10) }, ct));
        var original = await contracts.QuoteDocumentAsync(contract, quote, ct);
        Assert.Contains(firstEmail, Text(original.Content));
        Assert.Contains("Condicoes comerciais iniciais", Text(original.Content));

        var counterInput = new WaterCounterInput(Guid.NewGuid(), item, client, 1, "18", "Pix", null);
        var preview = await counter.PreviewAsync(counterInput, ct);
        var sale = await counter.ConfirmAsync(counterInput with { Confirmation = preview.Signature }, ct);
        Assert.Contains(firstFooter, Text((await counter.ReceiptAsync(sale, ct)).Content));
        var charge = await receivables.SaveAsync(null, new(client, "Cobrança fictícia " + tag, null, "Pix", today, today.AddDays(4), 100m, Operation: Guid.NewGuid()), ct);
        var detail = await receivables.GetAsync(charge, ct);
        Assert.Equal(firstDeposit, detail.BankDeposit);
        var payment = new ReceivablePaymentInput(Guid.NewGuid(), detail.Header.Version, today, 25m, "Pix", null);
        var firstPayment = await receivables.ReceiveAsync(charge, payment, ct);
        var registered = await receivables.GetAsync(charge, ct);
        Assert.Equal(firstFooter, Assert.Single(registered.Payments).ReceiptFooter);
        Assert.Contains(firstFooter, Text((await receivables.ReceiptAsync(charge, firstPayment.Id, ct)).Content));

        await settings.SaveAsync(saved with { ValidityDays = 12, ReceiptFooter = secondFooter,
            Contacts = new(secondDeposit, "(31) 99999-0015", secondEmail) }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => contracts.IssueQuoteAsync(contract, firstQuote with { Operation = Guid.NewGuid() }, ct));
        var previousContractVersion = draft.ContractVersion;
        await contracts.SaveAsync(contract, contractInput with { Version = previousContractVersion, Terms = "Condicoes comerciais atualizadas" }, ct);
        draft = (await contracts.QuotesAsync(contract, 1, ct)).Draft!;
        Assert.Equal((today.AddDays(12), secondEmail), (draft.SuggestedThrough, draft.ReplyTo));
        var next = await contracts.IssueQuoteAsync(contract, new(Guid.NewGuid(), draft.ContractVersion, draft.SettingsVersion, today.AddDays(9)), ct);
        Assert.Equal(new[] { 2, 1 }, (await contracts.QuotesAsync(contract, 1, ct)).Rows.Select(row => row.Number));
        Assert.Equal(new[] { draft.ContractVersion, previousContractVersion }, (await contracts.QuotesAsync(contract, 1, ct)).Rows.Select(row => row.ContractVersion));
        var second = await contracts.QuoteDocumentAsync(contract, next, ct);
        Assert.Contains(secondEmail, Text(second.Content));
        Assert.Contains("Condicoes comerciais atualizadas", Text(second.Content));
        Assert.Equal(original.Content, (await contracts.QuoteDocumentAsync(contract, quote, ct)).Content);
        await contracts.PublishAsync(contract, draft.ContractVersion, ct);
        Assert.Null((await contracts.QuotesAsync(contract, 1, ct)).Draft);
        Assert.Equal(original.Content, (await contracts.QuoteDocumentAsync(contract, quote, ct)).Content);
        await Assert.ThrowsAsync<InvalidData>(() => contracts.IssueQuoteAsync(contract,
            new(Guid.NewGuid(), draft.ContractVersion + 1, draft.SettingsVersion, today.AddDays(9)), ct));

        var unpaid = await receivables.GetAsync(charge, ct);
        Assert.Equal(secondDeposit, unpaid.BankDeposit);
        var paid = await receivables.ReceiveAsync(charge, new(Guid.NewGuid(), unpaid.Header.Version, today, 75m, "Pix", null), ct);
        Assert.Null((await receivables.GetAsync(charge, ct)).BankDeposit);
        Assert.True((await receivables.ReceiveAsync(charge, payment, ct)).Repeated);
        Assert.Contains(firstFooter, Text((await receivables.ReceiptAsync(charge, firstPayment.Id, ct)).Content));
        Assert.Contains(secondFooter, Text((await receivables.ReceiptAsync(charge, paid.Id, ct)).Content));
        Assert.Contains(firstFooter, Text((await counter.ReceiptAsync(sale, ct)).Content));

        var owner = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId && row.Active
            && row.Administrator && row.Can(Permission.Finance) && row.Can(Permission.Operations));
        var outside = await SignIn(db, "admin", owner.CompanyId, owner.BranchId);
        var outsideAudit = new AccessService(db, outside);
        var outsideStock = new WaterInventory(db, outside, outsideAudit, product);
        var outsideContracts = new WaterSupplyContracts(db, outside, outsideAudit, outsideStock, new(db, outside, outsideAudit, outsideStock));
        Assert.NotEqual(secondDeposit, (await new WorkshopCommercialSettings(db, outside, outsideAudit, product).GetAsync(ct)).Contacts?.BankDeposit);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideContracts.QuoteDocumentAsync(contract, quote, ct));
        var field = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        await Assert.ThrowsAsync<AccessDenied>(() => new WorkshopCommercialSettings(db, field, new(db, field), product).GetAsync(ct));
        await tx.RollbackAsync(ct);

        static string Text(byte[] bytes) => Encoding.Latin1.GetString(bytes);
    }
}
