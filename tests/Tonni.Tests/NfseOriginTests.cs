using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Theory]
    [InlineData("extintores", 175, 15)]
    [InlineData("agua-e-gas", 160, 0)]
    public async Task NfseUsesTheServiceOriginAndRechecksItBeforeSending(string slug, int gross, int discount)
    {
        var product = Products.Find(slug)!;
        await using var db = Open(slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var fiscal = new FiscalDocuments(db, admin, audit, product);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        const string clientTaxId = "50123456000199";
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Tomador fictício " + stamp, clientTaxId,
            "Endereço fictício", "", ""), ct);
        var origin = await CreateNfseOriginAsync(db, admin, audit, product, client, stamp, ct);
        var input = new FiscalInput(Guid.NewGuid(), FiscalDocuments.Services, origin, FiscalDocuments.Sandbox);
        var historical = await fiscal.PreviewAsync(null, input, ct);
        Assert.Null(historical.Snapshot.ClimateService);
        Assert.Equal(gross - discount, historical.Snapshot.Item.Total);
        Assert.Equal(discount, historical.Snapshot.Item.Discount ?? 0);
        var draft = await fiscal.SaveAsync(null, input with { Fingerprint = historical.Fingerprint }, ct);
        var issuer = await fiscal.IssuerAsync(ct);
        var issuerInput = new FiscalIssuerInput("Emitente fictício " + stamp, "92123456000100", "12345", "3106200", "Rua fictícia", "30000-000", issuer.Version);
        await fiscal.SaveIssuerAsync(issuerInput, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => fiscal.SaveIssuerAsync(issuerInput, ct));
        await Assert.ThrowsAsync<InvalidData>(() => fiscal.PreviewAsync(draft, input with { Version = 1, ServiceCode = "140101" }, ct));
        var service = input with { Version = 1, ServiceCode = "140101", ServiceDescription = "Serviço fictício " + stamp };
        var preview = await fiscal.PreviewAsync(draft, service, ct);
        await fiscal.SaveAsync(draft, service with { Fingerprint = preview.Fingerprint }, ct);
        Assert.Equal(issuerInput.Cnpj, preview.Snapshot.ClimateService!.Issuer.Cnpj);
        Assert.Equal(FiscalDocuments.Checked, (await fiscal.SimulateAsync(draft, Guid.NewGuid(), 2, ct)).Status);

        var pfx = Path.GetTempFileName();
        var fallback = Path.ChangeExtension(pfx, ".xsd");
        try
        {
            using var key = RSA.Create(2048);
            using var certificate = new CertificateRequest("CN=NFS-e de teste", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
                .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(3));
            File.WriteAllBytes(pfx, certificate.Export(X509ContentType.Pkcs12));
            File.WriteAllText(fallback, """
                <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="http://www.sped.fazenda.gov.br/nfse">
                    <xs:element name="DPS" type="xs:anyType"/>
                </xs:schema>
                """);
            var schema = Environment.GetEnvironmentVariable("TONNI_TEST_NFSE_DPS_XSD") ?? fallback;
            var transport = new NfseTransport((_, _) => new(pfx, null, schema));
            var nfse = new Nfse(db, admin, audit, fiscal, transport);
            var first = Dps(gross, discount);
            var incorrect = Dps(gross + 1, discount);
            await Assert.ThrowsAsync<InvalidData>(() => nfse.QueueAsync(draft, 3, Guid.NewGuid(), incorrect.Bytes, ct));
            if (discount > 0)
                await Assert.ThrowsAsync<InvalidData>(() => nfse.QueueAsync(draft, 3, Guid.NewGuid(), Dps(gross - discount, 0).Bytes, ct));
            var id = Guid.NewGuid();
            Assert.Equal(id, await nfse.QueueAsync(draft, 3, id, first.Bytes, ct));
            Assert.Equal(id, await nfse.QueueAsync(draft, 3, id, first.Bytes, ct));
            await Assert.ThrowsAsync<ConcurrentEdit>(() => nfse.QueueAsync(draft, 3, id, incorrect.Bytes, ct));
            await Assert.ThrowsAsync<InvalidData>(() => fiscal.SetArchivedAsync(draft, 4, true, "Teste de bloqueio", ct));

            var clientId = await db.ClientUnits.Where(row => row.Id == client).Select(row => row.ClientId).SingleAsync(ct);
            var customer = await db.Clients.SingleAsync(row => row.Id == clientId, ct);
            customer.TaxId = "00123456000100";
            await db.SaveChangesAsync(ct);
            Assert.Null(await Nfse.ClaimAsync(db, await JobAsync(id), ct));
            Assert.Equal(Nfse.Blocked, Assert.Single(await nfse.RowsAsync(draft, ct)).Status);

            customer.TaxId = clientTaxId;
            await db.SaveChangesAsync(ct);
            var retry = Dps(gross, discount);
            var sending = Guid.NewGuid();
            await nfse.QueueAsync(draft, 4, sending, retry.Bytes, ct);
            var sendJob = await JobAsync(sending);
            var claimed = await Nfse.ClaimAsync(db, sendJob, ct);
            Assert.NotNull(claimed);
            Assert.False(claimed.Query);
            Assert.Equal(retry.Id, claimed.Submission.DpsId);
            await Nfse.FinishAsync(db, sendJob, claimed.Submission, new(Nfse.Uncertain, "Resposta fictícia pendente"), ct);
            await nfse.QueryAsync(draft, sending, claimed.Submission.Version, ct);
            var inquiry = await JobAsync(sending);
            var query = await Nfse.ClaimAsync(db, inquiry, ct);
            Assert.NotNull(query);
            Assert.True(query.Query);
            var keyValue = new string('1', 50);
            var invoice = Encoding.UTF8.GetBytes($"<NFSe xmlns='http://www.sped.fazenda.gov.br/nfse'><infNFSe Id='NFS{keyValue}'><DPS><infDPS Id='{retry.Id}'><tpAmb>2</tpAmb></infDPS></DPS></infNFSe></NFSe>");
            Assert.True(NfseXml.MatchesInvoice(invoice, retry.Id, keyValue));
            await Nfse.FinishAsync(db, inquiry, query.Submission, new(Nfse.Authorized, "Retorno fictício", keyValue, invoice), ct);
            Assert.Equal(invoice, (await nfse.InvoiceAsync(draft, sending, ct)).Content);
            var otherUnit = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Active);
            var outsider = await SignIn(db, "admin", otherUnit.CompanyId, otherUnit.BranchId);
            var otherFiscal = new FiscalDocuments(db, outsider, new(db, outsider), product);
            var otherNfse = new Nfse(db, outsider, new(db, outsider), otherFiscal, transport);
            await Assert.ThrowsAsync<MissingRecord>(() => otherNfse.RowsAsync(draft, ct));
            await Assert.ThrowsAsync<MissingRecord>(() => otherNfse.InvoiceAsync(draft, sending, ct));

            (string Id, byte[] Bytes) Dps(decimal serviceGross, decimal serviceDiscount)
            {
                var reference = RandomNumberGenerator.GetInt32(100000, 999999).ToString(CultureInfo.InvariantCulture);
                var dpsId = "DPS3106200292123456000100" + "00001" + reference.PadLeft(15, '0');
                var item = preview.Snapshot.Item;
                return (dpsId, SignedDps(dpsId, reference, item.Period ?? item.Date, clientTaxId, service.ServiceDescription!, key, certificate, serviceGross, serviceDiscount));
            }

            async Task<QueuedJob> JobAsync(Guid submission)
            {
                // The processor updates the submission, while the worker account owns the outbox write.
                var jobId = await db.NfseSubmissions.Where(row => row.Id == submission).Select(row => row.JobId).SingleAsync(ct);
                return await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == jobId, ct);
            }
        }
        finally { File.Delete(pfx); File.Delete(fallback); }
        await transaction.RollbackAsync(ct);
    }

    private static async Task<string> CreateNfseOriginAsync(TonniDb db, Access admin, AccessService audit, Product product,
        Guid client, string stamp, CancellationToken ct)
    {
        if (product.Slug == "extintores")
        {
            var counter = new WorkshopCounter(db, admin, audit, product);
            var sale = await counter.SaveAsync(null, new(Guid.NewGuid(), client, stamp, "Pix", "15", [new(null, "Serviço de teste", "1", "175")]), ct);
            await counter.PostAsync(sale, 1, ct);
            return $"{FiscalDocuments.SaleSource}:{sale:D}";
        }

        var inventory = new WaterInventory(db, admin, audit, product);
        var supply = new WaterSupplyContracts(db, admin, audit, inventory, new WaterVessels(db, admin, audit, inventory));
        var billing = new WaterSupplyBilling(db, admin, audit, inventory);
        var water = await new CatalogService(db, admin, audit, product).CreateAsync(new("AG-" + stamp, "Água fictícia", null, 10, 16), ct);
        var today = WaterPricing.Today;
        var contract = await supply.SaveAsync(null, new(Guid.NewGuid(), client, water, null, 10, "16", "0", "160", WaterSupplyContracts.Monthly,
            today, today, today.AddMonths(2), "Contrato fictício"), ct);
        await supply.PublishAsync(contract, 1, ct);
        await billing.ConfigureAsync(contract, new(2, today, false), ct);
        var charge = await billing.IssueAsync(contract, today, ct);
        return $"{FiscalDocuments.SupplySource}:{charge:D}";
    }
}
