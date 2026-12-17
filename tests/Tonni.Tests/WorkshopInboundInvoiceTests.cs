using System.Data;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WorkshopInboundInvoicesPreserveTheOriginalAndLinkOnlyPurchasesInTheAuthorizedBranch()
    {
        var product = Products.Find("extintores")!;
        var ct = CancellationToken.None;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de NF-e recebidas", "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var fiscal = new FiscalDocuments(db, admin, audit, product);
        var inbound = new WorkshopInboundInvoices(db, admin, audit, product, fiscal);
        var stock = new WorkshopInventory(db, admin, audit, product);
        var purchases = new WorkshopPurchasing(db, admin, audit, stock);
        var suppliers = new WorkshopSuppliers(db, admin, audit, product);
        var today = WorkshopPayables.Today;
        const string code = "NFE-ENTRADA-TESTE";
        using var key = RSA.Create(2048);
        using var cert = new CertificateRequest("CN=NF-e ficticia recebida", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddDays(3));
        var original = SignedNfe(key, cert, today, code, 40, 0, 0, "1");
        var bytes = Processed(original, "1");
        await Assert.ThrowsAsync<InvalidData>(() => inbound.ImportAsync(bytes, ct));

        await fiscal.SaveIssuerAsync(new("Filial de destino fictícia", NfeRecipientTaxId, null, "3106200", "Rua fictícia, 18", "30110000"), ct);
        var lot = await stock.SaveAsync(null, new(code, "Peça fictícia", "Peça", "Lote de teste", "un.", "Oficina", null, 0), ct);
        var supplier = await suppliers.SaveAsync(null, new("Fornecedor fictício", NfeIssuerTaxId), ct);
        var otherSupplier = await suppliers.SaveAsync(null, new("Fornecedor sem CNPJ"), ct);
        var purchase = await purchases.SaveAsync(null, new(supplier, today, null, [new(code, 2)]), ct);
        var wrongPurchase = await purchases.SaveAsync(null, new(otherSupplier, today, null, [new(code, 2)]), ct);

        var unsigned = original.Bytes;
        await Assert.ThrowsAsync<InvalidData>(() => inbound.ImportAsync(unsigned, ct));
        var tampered = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace("Produto ficticio", "Produto alterado", StringComparison.Ordinal));
        await Assert.ThrowsAsync<InvalidData>(() => inbound.ImportAsync(tampered, ct));
        await Assert.ThrowsAsync<InvalidData>(() => inbound.ImportAsync(Processed(original, "2"), ct));
        var id = await inbound.ImportAsync(bytes, ct);
        Assert.Equal(id, await inbound.ImportAsync(bytes, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => inbound.ImportAsync(Processed(original, "1", "131260000000083"), ct));
        var row = await inbound.GetAsync(id, ct);
        Assert.Matches("^NI[0-9]{3}$", row.Note.Code);
        Assert.Equal("Em revisão", row.Note.Status);
        Assert.Equal((NfeIssuerTaxId, NfeRecipientTaxId, 40m), (row.Note.SenderCnpj, row.Note.RecipientCnpj, row.Note.Total));
        Assert.Equal((code, 2m), (Assert.Single(row.Items).Code, row.Items[0].Quantity));
        Assert.Equal(bytes, await inbound.DownloadAsync(id, ct));
        Assert.Equal(id, Assert.Single((await inbound.BrowseAsync(row.Note.Code, "Em revisão", "1", "Manual", today, today, 1, ct)).Rows).Id);
        Assert.Equal(purchase, Assert.Single(await inbound.PurchaseChoicesAsync(row.Note, null, ct)).Id);
        await Assert.ThrowsAsync<InvalidData>(() => inbound.ReviewAsync(id, new(1, wrongPurchase, null), ct));
        await inbound.ReviewAsync(id, new(1, purchase, "XML conferido"), ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => inbound.ReviewAsync(id, new(1, null, null), ct));
        Assert.Equal(id, Assert.Single(await inbound.ForPurchaseAsync(purchase, ct)).Id);
        Assert.Equal(purchase, (await inbound.GetAsync(id, ct)).Note.PurchaseId);
        await Assert.ThrowsAsync<InvalidData>(() => purchases.SaveAsync(purchase, new(otherSupplier, today, null, [new(code, 2)], Version: 1), ct));
        await Assert.ThrowsAsync<InvalidData>(() => suppliers.SaveAsync(supplier, new("Fornecedor fictício", Version: 1), ct));
        await suppliers.SaveAsync(supplier, new("Fornecedor fictício atualizado", NfeIssuerTaxId, Version: 1), ct);
        Assert.Equal(0m, (await stock.GetAsync(lot, ct)).Balance);
        Assert.Empty((await purchases.GetAsync(purchase, ct)).Receipts);
        await purchases.ReceiveAsync(purchase, new(Guid.NewGuid(), today, [new(code, 2, 20)], null, 1), ct);
        Assert.Equal(2m, (await stock.GetAsync(lot, ct)).Balance);

        await inbound.SetArchivedAsync(id, 2, true, ct);
        Assert.Equal("Arquivada", (await inbound.GetAsync(id, ct)).Note.Status);
        await Assert.ThrowsAsync<InvalidData>(() => inbound.ReviewAsync(id, new(3, purchase, null), ct));
        await inbound.SetArchivedAsync(id, 3, false, ct);
        Assert.Equal("Conferida", (await inbound.GetAsync(id, ct)).Note.Status);
        var sandbox = await inbound.ImportAsync(Processed(SignedNfe(key, cert, today, code, 40, 0, 0), "2"), ct);
        await Assert.ThrowsAsync<InvalidData>(() => inbound.ReviewAsync(sandbox, new(1, purchase, null), ct));

        var outsideAudit = new AccessService(db, matrix);
        var outsideFiscal = new FiscalDocuments(db, matrix, outsideAudit, product);
        var outside = new WorkshopInboundInvoices(db, matrix, outsideAudit, product, outsideFiscal);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.GetAsync(id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.DownloadAsync(id, ct));
        await Assert.ThrowsAsync<InvalidData>(() => outside.ImportAsync(bytes, ct));
        var technician = await SignIn(db, "tecnico");
        var techAudit = new AccessService(db, technician);
        var tech = new WorkshopInboundInvoices(db, technician, techAudit, product, new(db, technician, techAudit, product));
        await Assert.ThrowsAsync<AccessDenied>(() => tech.DownloadAsync(id, ct));
    }

    private static byte[] Processed((string Key, string Digest, byte[] Bytes) invoice, string environment,
        string protocol = "131260000000082")
    {
        XNamespace ns = "http://www.portalfiscal.inf.br/nfe";
        var signed = XElement.Parse(Encoding.UTF8.GetString(invoice.Bytes), LoadOptions.PreserveWhitespace);
        var processed = new XElement(ns + "nfeProc", new XAttribute("versao", "4.00"), signed,
            new XElement(ns + "protNFe", new XAttribute("versao", "4.00"), new XElement(ns + "infProt",
                new XElement(ns + "tpAmb", environment), new XElement(ns + "chNFe", invoice.Key),
                new XElement(ns + "nProt", protocol), new XElement(ns + "digVal", invoice.Digest),
                new XElement(ns + "cStat", "100"))));
        return Encoding.UTF8.GetBytes(processed.ToString(SaveOptions.DisableFormatting));
    }
}
