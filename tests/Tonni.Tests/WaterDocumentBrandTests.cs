using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WaterDocumentLogoPreservesIssuedQuotesReceiptsSalesAndMonthlyClosing()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var headquarters = await SignIn(db, "admin");
        var tag = Guid.NewGuid().ToString("N")[..8];
        var branch = await new CompanyService(db, headquarters, new(db, headquarters)).AddBranchAsync("Filial de marca " + tag, "Contagem", ct);
        var admin = await SignIn(db, "admin", headquarters.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var account = Account(admin);
        var baseline = await account.ReadAsync(ct);
        if (baseline.LogoUrl is not null)
        {
            await account.RemoveLogoAsync(baseline.LogoVersion, ct);
            baseline = await account.ReadAsync(ct);
        }

        var companies = new CompanyService(db, admin, audit);
        var inventory = new WaterInventory(db, admin, audit, product);
        var vessels = new WaterVessels(db, admin, audit, inventory);
        var contracts = new WaterSupplyContracts(db, admin, audit, inventory, vessels);
        var counter = new WaterCounterSales(db, admin, audit, inventory, vessels);
        var receipts = new WorkshopReceivables(db, admin, audit, product);
        var cash = new WorkshopCash(db, admin, audit, product);
        var today = WaterPricing.Today;
        var client = await companies.AddClientAsync(new("Cliente fictício " + tag, null, "Rua fictícia", "", ""), ct);
        var stock = await new CatalogService(db, admin, audit, product).CreateAsync(new(tag, "Galão fictício", null, 10, 18m), ct);
        var receiptFree = await SaleAsync();
        var legacy = await counter.ReceiptAsync(receiptFree, ct);
        Assert.DoesNotContain("/Subtype /Image", Encoding.Latin1.GetString(legacy.Content));

        using (var invalid = new MemoryStream(Encoding.UTF8.GetBytes(new string('x', 100))))
            await Assert.ThrowsAsync<InvalidData>(() => account.SaveLogoAsync(baseline.LogoVersion, new("marca.jpg", invalid, invalid.Length), ct));
        await SaveLogoAsync(account, baseline.LogoVersion, "marca.jpg", WaterLogoImage(SKColors.DarkCyan, SKEncodedImageFormat.Jpeg));
        var original = await account.ReadAsync(ct);
        Assert.Equal(baseline.LogoVersion + 1, original.LogoVersion);
        var originalLogo = await account.LogoAsync(admin.CompanyId, original.LogoVersion, ct);
        Assert.True(originalLogo.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71 }));
        await Assert.ThrowsAsync<MissingRecord>(() => account.LogoAsync(Guid.NewGuid(), original.LogoVersion, ct));

        var firstSale = await SaleAsync();
        var firstReceipt = (await counter.ReceiptAsync(firstSale, ct)).Content;
        var charge = await receipts.SaveAsync(null, new(client, "Recebimento de teste", null, "Pix", today, today, 30m, Operation: Guid.NewGuid()), ct);
        var payment = await receipts.ReceiveAsync(charge, new(Guid.NewGuid(), 1, today, 20m, "Pix", null), ct);
        var paymentPdf = (await receipts.ReceiptAsync(charge, payment.Id, ct)).Content;
        var contract = await contracts.SaveAsync(null, new(Guid.NewGuid(), client, stock, null, 1, "18", "0", "18",
            WaterSupplyContracts.Monthly, today, today, today.AddMonths(3), "Termos fictícios"), ct);
        var draft = (await contracts.QuotesAsync(contract, 1, ct)).Draft!;
        var quote = await contracts.IssueQuoteAsync(contract, new(Guid.NewGuid(), draft.ContractVersion, draft.SettingsVersion, draft.SuggestedThrough), ct);
        var quotePdf = (await contracts.QuoteDocumentAsync(contract, quote, ct)).Content;
        await contracts.PublishAsync(contract, draft.ContractVersion, ct);
        var contractPdf = (await contracts.DocumentAsync(contract, ct)).Content;
        foreach (var file in new[] { firstReceipt, paymentPdf, quotePdf, contractPdf })
            Assert.Contains("/Subtype /Image", Encoding.Latin1.GetString(file));

        var month = WorkshopCash.ThisMonth.AddMonths(-1);
        var preview = await cash.PreviewAsync(month, ct);
        var closingId = await cash.CloseAsync(month, Guid.NewGuid(), preview.Fingerprint, ct);
        var closing = await cash.ClosingAsync(closingId, false, ct);
        Assert.Equal(original.LogoVersion, closing.Info.WaterBrandVersion);
        var originalClosing = PdfReport.Create("Fechamento fictício", ["Dados preservados"], brand: await cash.ClosingBrandAsync(closing.Info, ct));

        await Assert.ThrowsAsync<ConcurrentEdit>(() => SaveLogoAsync(account, baseline.LogoVersion, "marca.png", WaterLogoImage(SKColors.Orange, SKEncodedImageFormat.Png)));
        await SaveLogoAsync(account, original.LogoVersion, "marca.png", WaterLogoImage(SKColors.Orange, SKEncodedImageFormat.Png));
        var changed = await account.ReadAsync(ct);
        Assert.Equal(original.LogoVersion + 1, changed.LogoVersion);
        var changedLogo = await account.LogoAsync(admin.CompanyId, changed.LogoVersion, ct);
        Assert.False(originalLogo.SequenceEqual(changedLogo));
        await Assert.ThrowsAsync<MissingRecord>(() => account.LogoAsync(admin.CompanyId, original.LogoVersion, ct));
        var laterSale = await SaleAsync();
        var laterPayment = await receipts.ReceiveAsync(charge, new(Guid.NewGuid(), 2, today, 10m, "Pix", null), ct);
        Assert.Equal(changed.LogoVersion, await db.WaterCounterSales.Where(row => row.Id == laterSale).Select(row => row.WaterBrandVersion).SingleAsync(ct));
        Assert.Equal(changed.LogoVersion, await db.WorkshopReceiptPayments.Where(row => row.Id == laterPayment.Id).Select(row => row.WaterBrandVersion).SingleAsync(ct));

        await account.RemoveLogoAsync(changed.LogoVersion, ct);
        Assert.Null((await account.ReadAsync(ct)).LogoUrl);
        var lastSale = await SaleAsync();
        Assert.DoesNotContain("/Subtype /Image", Encoding.Latin1.GetString((await counter.ReceiptAsync(lastSale, ct)).Content));
        Assert.Equal(legacy.Content, (await counter.ReceiptAsync(receiptFree, ct)).Content);
        Assert.Equal(firstReceipt, (await counter.ReceiptAsync(firstSale, ct)).Content);
        Assert.Equal(paymentPdf, (await receipts.ReceiptAsync(charge, payment.Id, ct)).Content);
        Assert.Equal(quotePdf, (await contracts.QuoteDocumentAsync(contract, quote, ct)).Content);
        Assert.Equal(contractPdf, (await contracts.DocumentAsync(contract, ct)).Content);
        Assert.Equal(originalClosing, PdfReport.Create("Fechamento fictício", ["Dados preservados"], brand: await cash.ClosingBrandAsync(closing.Info, ct)));

        var techScope = await SignIn(db, "tecnico");
        var tech = Account(techScope);
        Assert.False((await tech.ReadAsync(ct)).MayEditLogo);
        await Assert.ThrowsAsync<AccessDenied>(() => tech.RemoveLogoAsync(changed.LogoVersion, ct));
        await transaction.RollbackAsync(ct);

        WorkshopCompanyAccount Account(Access actor)
        {
            var log = new AccessService(db, actor);
            return new(db, actor, log, new(null, 0, false), product);
        }

        async Task<Guid> SaleAsync()
        {
            var input = new WaterCounterInput(Guid.NewGuid(), stock, client, 1, "18", "Pix", null);
            return await counter.ConfirmAsync(input with { Confirmation = (await counter.PreviewAsync(input, ct)).Signature }, ct);
        }
        async Task SaveLogoAsync(WorkshopCompanyAccount target, int version, string name, byte[] bytes)
        {
            using var stream = new MemoryStream(bytes);
            await target.SaveLogoAsync(version, new(name, stream, stream.Length), ct);
        }
    }

    private static byte[] WaterLogoImage(SKColor color, SKEncodedImageFormat format)
    {
        using var bitmap = new SKBitmap(70, 42);
        bitmap.Erase(color);
        using var data = bitmap.Encode(format, 90);
        return data.ToArray();
    }
}
