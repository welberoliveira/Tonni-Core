using System.Data;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private const string NfeStateRegistration = "0623079040081";
    private const string NfeIssuerTaxId = "92123456000100";
    private const string NfeRecipientTaxId = "50123456000199";

    [Theory]
    [InlineData("extintores", false, 40, 0, 5)]
    [InlineData("agua-e-gas", false, 40, 0, 0)]
    [InlineData("agua-e-gas", true, 40, 5, 0)]
    public async Task NfeBindsProductsAndRecoversAuthorizationByKey(string slug, bool delivery, int gross, int freight, int discount)
    {
        var product = Products.Find(slug)!;
        await using var db = Open(slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var fiscal = new FiscalDocuments(db, admin, audit, product);
        var code = "NF-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var customer = await new CompanyService(db, admin, audit).AddClientAsync(new("Tomador fictício " + code, NfeRecipientTaxId,
            "Rua fictícia, 18 · Belo Horizonte/MG", "Pessoa fictícia", "teste@tonni.test"), ct);
        var origin = await CreateNfeOriginAsync(db, admin, audit, product, customer, code, delivery, ct);
        var input = new FiscalInput(Guid.NewGuid(), FiscalDocuments.Goods, origin, FiscalDocuments.Sandbox);
        var preview = await fiscal.PreviewAsync(null, input, ct);
        var draft = await fiscal.SaveAsync(null, input with { Fingerprint = preview.Fingerprint }, ct);
        var production = input with { Operation = Guid.NewGuid(), Environment = FiscalDocuments.Production };
        var future = await fiscal.PreviewAsync(null, production, ct);
        var productionId = await fiscal.SaveAsync(null, production with { Fingerprint = future.Fingerprint }, ct);
        Assert.Equal(gross + freight - discount, preview.Snapshot.Item.Total);
        var issuer = await fiscal.IssuerAsync(ct);
        await fiscal.SaveIssuerAsync(new("Emitente fictício", NfeIssuerTaxId, null, "3106200", "Rua fictícia, 1", "30110000", issuer.Version), ct);

        var configured = Environment.GetEnvironmentVariable("TONNI_TEST_NFE_XSD");
        using var schemas = new NfeTestSchemas(configured);
        using var rsa = RSA.Create(2048);
        using var certificate = new CertificateRequest("CN=NF-e ficticia Tonni", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(3));
        var material = new NfeCredentials(schemas.Path, NfeStateRegistration, certificate.GetCertHashString(HashAlgorithmName.SHA256));
        var transport = new NfeTransport((_, _) => material);
        var nfe = new Nfe(db, admin, audit, fiscal, transport);
        Assert.True(nfe.Configured);
        var day = preview.Snapshot.Item.Date;
        var signed = SignedNfe(rsa, certificate, day, code, gross, freight, discount);
        var wrongProduct = SignedNfe(rsa, certificate, day, code + "-DIVERGENTE", gross, freight, discount);
        var wrongFreight = SignedNfe(rsa, certificate, day, code, gross, freight + 1, discount);
        var productionXml = SignedNfe(rsa, certificate, day, code, gross, freight, discount, "1");
        await Assert.ThrowsAsync<InvalidData>(() => nfe.QueueAsync(productionId, 1, Guid.NewGuid(), signed.Bytes, ct));
        await Assert.ThrowsAsync<InvalidData>(() => nfe.QueueAsync(draft, 1, Guid.NewGuid(), wrongProduct.Bytes, ct));
        await Assert.ThrowsAsync<InvalidData>(() => nfe.QueueAsync(draft, 1, Guid.NewGuid(), wrongFreight.Bytes, ct));
        await Assert.ThrowsAsync<InvalidData>(() => nfe.QueueAsync(draft, 1, Guid.NewGuid(), productionXml.Bytes, ct));
        var tampered = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(signed.Bytes).Replace("VENDA DE PRODUTO", "VENDA DE MERCADORIA", StringComparison.Ordinal));
        await Assert.ThrowsAsync<InvalidData>(() => nfe.QueueAsync(draft, 1, Guid.NewGuid(), tampered, ct));

        if (slug == "extintores")
        {
            var reserved = new NfeInvalidation { Id = Guid.NewGuid(), CompanyId = admin.CompanyId, BranchId = admin.BranchId,
                ActorId = admin.User.Id, JobId = Guid.NewGuid(), Year = day.Year, Series = 1,
                FirstNumber = int.Parse(signed.Key.AsSpan(25, 9), CultureInfo.InvariantCulture),
                LastNumber = int.Parse(signed.Key.AsSpan(25, 9), CultureInfo.InvariantCulture), Cnpj = NfeIssuerTaxId,
                Reason = "Faixa fictícia reservada", Fingerprint = new string('F', 64), Status = NfeInvalidations.Confirmed,
                Created = DateTimeOffset.UtcNow, Updated = DateTimeOffset.UtcNow };
            db.NfeInvalidations.Add(reserved);
            await db.SaveChangesAsync(ct);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => nfe.QueueAsync(draft, 1, Guid.NewGuid(), signed.Bytes, ct));
            reserved.Status = NfeInvalidations.Rejected;
            await db.SaveChangesAsync(ct);
        }

        var operation = Guid.NewGuid();
        Assert.Equal(operation, await nfe.QueueAsync(draft, 1, operation, signed.Bytes, ct));
        Assert.Equal(operation, await nfe.QueueAsync(draft, 1, operation, signed.Bytes, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => nfe.QueueAsync(draft, 1, operation, wrongProduct.Bytes, ct));
        await Assert.ThrowsAsync<InvalidData>(() => fiscal.SetArchivedAsync(draft, 2, true, "Teste", ct));
        var clientId = await db.ClientUnits.Where(row => row.Id == customer).Select(row => row.ClientId).SingleAsync(ct);
        var client = await db.Clients.SingleAsync(row => row.Id == clientId, ct);
        client.TaxId = "00123456000100";
        await db.SaveChangesAsync(ct);
        Assert.Null(await Nfe.ClaimAsync(db, await JobAsync(operation), ct));
        Assert.Equal(Nfe.Blocked, Assert.Single(await nfe.RowsAsync(draft, ct)).Status);

        client.TaxId = NfeRecipientTaxId;
        await db.SaveChangesAsync(ct);
        var attempt = Guid.NewGuid();
        await nfe.QueueAsync(draft, 2, attempt, signed.Bytes, ct);
        var job = await JobAsync(attempt);
        var claim = await Nfe.ClaimAsync(db, job, ct);
        Assert.NotNull(claim);
        Assert.False(claim.Query);
        using var suspect = Client(_ => Reply(false, "104", "204", signed.Key, signed.Digest));
        var uncertain = await NfeTransport.ExchangeAsync(suspect, material, signed.Key, signed.Digest, signed.Bytes, false, ct);
        Assert.Equal(Nfe.Uncertain, uncertain.Status);
        using var duplicateNumber = Client(_ => Reply(false, "104", "539", signed.Key, signed.Digest));
        Assert.Equal(Nfe.Uncertain, (await NfeTransport.ExchangeAsync(duplicateNumber, material, signed.Key, signed.Digest, signed.Bytes, false, ct)).Status);
        using var rejected = Client(_ => Reply(false, "104", "225", signed.Key, signed.Digest));
        Assert.Equal(Nfe.Rejected, (await NfeTransport.ExchangeAsync(rejected, material, signed.Key, signed.Digest, signed.Bytes, false, ct)).Status);
        using var wrongDigest = Client(_ => Reply(false, "104", "100", signed.Key, Convert.ToBase64String(new byte[20])));
        Assert.Equal(Nfe.Uncertain, (await NfeTransport.ExchangeAsync(wrongDigest, material, signed.Key, signed.Digest, signed.Bytes, false, ct)).Status);
        using var direct = Client(_ => Reply(false, "104", "100", signed.Key, signed.Digest));
        Assert.Equal(Nfe.Authorized, (await NfeTransport.ExchangeAsync(direct, material, signed.Key, signed.Digest, signed.Bytes, false, ct)).Status);
        await Nfe.FinishAsync(db, job, claim.Submission, uncertain, ct);
        if (slug == "extintores")
            Assert.Empty((await fiscal.WorkshopIssuedAsync("nfe", signed.Key, null, null, 1, ct)).Items);

        await nfe.QueryAsync(draft, attempt, claim.Submission.Version, ct);
        var lookupJob = await JobAsync(attempt);
        var lookup = await Nfe.ClaimAsync(db, lookupJob, ct);
        Assert.NotNull(lookup);
        Assert.True(lookup.Query);
        using var authorized = Client(_ => Reply(true, "100", "100", signed.Key, signed.Digest));
        var result = await NfeTransport.ExchangeAsync(authorized, material, signed.Key, signed.Digest, signed.Bytes, true, ct);
        Assert.Equal(Nfe.Authorized, result.Status);
        Assert.Equal("131260000000082", result.Protocol);
        await Nfe.FinishAsync(db, lookupJob, lookup.Submission, result, ct);
        var file = await nfe.InvoiceAsync(draft, attempt, ct);
        Assert.Equal(result.AuthorizedXml, file.Content);
        Assert.EndsWith(signed.Key + ".xml", file.Name);
        var wrapped = XElement.Parse(Encoding.UTF8.GetString(file.Content), LoadOptions.PreserveWhitespace);
        var original = XElement.Parse(Encoding.UTF8.GetString(signed.Bytes), LoadOptions.PreserveWhitespace);
        Assert.True(XNode.DeepEquals(original, wrapped.Element(original.Name)));
        if (slug == "extintores")
        {
            var registered = ClimateAgenda.LocalDay(lookup.Submission.Updated);
            var issued = Assert.Single((await fiscal.WorkshopIssuedAsync("nfe", signed.Key, registered, registered, 1, ct)).Items);
            Assert.Equal(draft, issued.Draft);
            Assert.Equal(attempt, issued.Submission);
            Assert.Equal("1", issued.Series);
            Assert.Equal(signed.Key.Substring(25, 9).TrimStart('0'), issued.Number);
            Assert.Equal("VENDA DE PRODUTO", issued.Operation);
            Assert.Equal(day, ClimateAgenda.LocalDay(Assert.IsType<DateTimeOffset>(issued.IssuedAt)));
            Assert.Equal(preview.Snapshot.Item.Total, issued.Total);
            Assert.True(issued.Downloadable);
            Assert.Empty((await fiscal.WorkshopIssuedAsync("nfe", signed.Key, registered.AddDays(1), null, 1, ct)).Items);
            var invalidations = new NfeInvalidations(db, admin, audit, fiscal, transport);
            var number = int.Parse(signed.Key.AsSpan(25, 9), CultureInfo.InvariantCulture);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => invalidations.PreviewAsync(new(Guid.NewGuid(),
                day.Year, 1, number, number, "Conflito com nota autorizada fictícia."), ct));
        }
        var sibling = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId && row.Active);
        var other = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var otherAudit = new AccessService(db, other);
        var outside = new Nfe(db, other, otherAudit, new(db, other, otherAudit, product), transport);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.RowsAsync(draft, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.InvoiceAsync(draft, attempt, ct));
        if (slug == "extintores")
            Assert.Empty((await new FiscalDocuments(db, other, otherAudit, product).WorkshopIssuedAsync("nfe", signed.Key, null, null, 1, ct)).Items);
        await transaction.RollbackAsync(ct);

        async Task<QueuedJob> JobAsync(Guid id)
        {
            var jobId = await db.NfeSubmissions.Where(row => row.Id == id).Select(row => row.JobId).SingleAsync(ct);
            return await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == jobId, ct);
        }

        HttpClient Client(Func<HttpRequestMessage, string> response) => new(new NfeTestHandler(async request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("application/soap+xml", request.Content!.Headers.ContentType!.MediaType);
            var body = await request.Content.ReadAsStringAsync(ct);
            if (request.RequestUri!.AbsolutePath.EndsWith("NFeAutorizacao4", StringComparison.Ordinal))
            {
                Assert.Contains("nfeAutorizacaoLote", request.Content.Headers.ContentType.ToString());
                Assert.Contains("<indSinc>1</indSinc>", body);
                Assert.Contains("NFe" + signed.Key, body);
            }
            else
            {
                Assert.EndsWith("NFeConsultaProtocolo4", request.RequestUri.AbsolutePath);
                Assert.Contains("nfeConsultaNF", request.Content.Headers.ContentType.ToString());
                Assert.Contains($"<chNFe>{signed.Key}</chNFe>", body);
                Assert.DoesNotContain("<Signature", body);
            }
            return new(HttpStatusCode.OK) { Content = new StringContent(response(request), Encoding.UTF8, "application/soap+xml") };
        })) { BaseAddress = new("https://sefaz.test/") };
    }

    private static async Task<string> CreateNfeOriginAsync(TonniDb db, Access actor, AccessService audit, Product product, Guid customer,
        string code, bool delivery, CancellationToken ct)
    {
        if (product.Slug == "extintores")
        {
            await new WorkshopInventory(db, actor, audit, product).SaveAsync(null, new(code, "Produto fiscal fictício", "Peça", "Lote de teste",
                "un.", "Estoque de teste", null, 8), ct);
            var counter = new WorkshopCounter(db, actor, audit, product);
            var sale = await counter.SaveAsync(null, new(Guid.NewGuid(), customer, code, "Pix", "5", [new(code, null, "2", "20")]), ct);
            await counter.PostAsync(sale, 1, ct);
            return $"{FiscalDocuments.SaleSource}:{sale:D}";
        }
        var item = await new CatalogService(db, actor, audit, product).CreateAsync(new(code, "Galão fictício", null, 8, 20m), ct);
        if (!delivery)
        {
            var inventory = new WaterInventory(db, actor, audit, product);
            var counter = new WaterCounterSales(db, actor, audit, inventory, new(db, actor, audit, inventory));
            var input = new WaterCounterInput(Guid.NewGuid(), item, customer, 2, "20", "Pix", null);
            var price = await counter.PreviewAsync(input, ct);
            return $"{FiscalDocuments.SaleSource}:{await counter.ConfirmAsync(input with { Confirmation = price.Signature }, ct):D}";
        }
        var day = WaterPricing.Today;
        var work = new WorkService(db, actor, audit, product);
        var order = await work.CreateAsync(new(code, customer, actor.User.Id, day), ct);
        async Task Advance(string stage, Dictionary<string, string?> values)
        {
            var current = await work.GetAsync(order, false, ct);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), current.Order.Version, stage, values), false, ct);
        }
        await Advance("produtos", new() { ["produto"] = code, ["preco"] = "0", ["disponivel"] = "0" });
        await Advance("pedidos", new() { ["quantidade"] = "2", ["taxa"] = "5" });
        await Advance("separacao", new() { ["quantidade"] = "2", ["separador"] = "Pessoa fictícia" });
        using var http = new HttpClient();
        var routes = new WaterDeliveryRouting(db, product, actor, audit, work, new(db, actor, audit, product, new EphemeralDataProtectionProvider()),
            new(http, actor, product, null));
        var number = (await work.GetAsync(order, false, ct)).Order.Number;
        var route = await routes.SaveAsync(null, new(Guid.NewGuid(), day, actor.User.Id, code, number + " | 10:00-11:00", "4"), ct);
        await routes.DispatchAsync(route, 1, (await routes.PreviewDispatchAsync(route, 1, ct)).Token, ct);
        await Advance("rotas", new() { ["parada"] = "1", ["endereco"] = "Rua fictícia, 18 · Belo Horizonte/MG" });
        await Advance("entregas", new() { ["entregue"] = "2", ["cascos"] = "0", ["recebedor"] = "Pessoa fictícia" });
        return $"{FiscalDocuments.OrderSource}:{order:D}";
    }

    private static (string Key, string Digest, byte[] Bytes) SignedNfe(RSA key, X509Certificate2 certificate, DateOnly day, string code,
        decimal gross, decimal freight, decimal discount, string environment = "2", Action<XmlDocument>? customize = null,
        string issuerTaxId = NfeIssuerTaxId, string recipientTaxId = NfeRecipientTaxId)
    {
        var number = RandomNumberGenerator.GetInt32(1, 999_999_999).ToString(CultureInfo.InvariantCulture);
        var prefix = "31" + day.ToString("yyMM", CultureInfo.InvariantCulture) + issuerTaxId + "55001" + number.PadLeft(9, '0') + "112345678";
        var sum = prefix.Reverse().Select((digit, index) => (digit - '0') * (2 + index % 8)).Sum();
        var checkDigit = 11 - sum % 11;
        var accessKey = prefix + (checkDigit > 9 ? 0 : checkDigit).ToString(CultureInfo.InvariantCulture);
        var issued = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "T10:00:00-03:00";
        string Amount(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);
        var unit = Amount(gross / 2);
        var total = Amount(gross + freight - discount);
        var freightXml = freight > 0 ? $"<vFrete>{Amount(freight)}</vFrete>" : "";
        var discountXml = discount > 0 ? $"<vDesc>{Amount(discount)}</vDesc>" : "";
        var xml = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        xml.LoadXml($"""
            <NFe xmlns="http://www.portalfiscal.inf.br/nfe"><infNFe Id="NFe{accessKey}" versao="4.00">
            <ide><cUF>31</cUF><cNF>12345678</cNF><natOp>VENDA DE PRODUTO</natOp><mod>55</mod><serie>1</serie><nNF>{number}</nNF><dhEmi>{issued}</dhEmi>
            <tpNF>1</tpNF><idDest>1</idDest><cMunFG>3106200</cMunFG><tpImp>1</tpImp><tpEmis>1</tpEmis><cDV>{accessKey[^1]}</cDV><tpAmb>{environment}</tpAmb>
            <finNFe>1</finNFe><indFinal>1</indFinal><indPres>1</indPres><procEmi>0</procEmi><verProc>TonniTeste</verProc></ide>
            <emit><CNPJ>{issuerTaxId}</CNPJ><xNome>Emitente ficticio</xNome><enderEmit><xLgr>Rua ficticia</xLgr><nro>1</nro><xBairro>Centro</xBairro>
            <cMun>3106200</cMun><xMun>Belo Horizonte</xMun><UF>MG</UF><CEP>30110000</CEP></enderEmit><IE>{NfeStateRegistration}</IE><CRT>1</CRT></emit>
            <dest><CNPJ>{recipientTaxId}</CNPJ><xNome>NF-E EMITIDA EM AMBIENTE DE HOMOLOGACAO - SEM VALOR FISCAL</xNome><enderDest>
            <xLgr>Rua ficticia</xLgr><nro>18</nro><xBairro>Centro</xBairro><cMun>3106200</cMun><xMun>Belo Horizonte</xMun><UF>MG</UF></enderDest><indIEDest>9</indIEDest></dest>
            <det nItem="1"><prod><cProd>{code}</cProd><cEAN>SEM GTIN</cEAN><xProd>Produto ficticio</xProd><NCM>39233000</NCM><CFOP>5102</CFOP>
            <uCom>UN</uCom><qCom>2.0000</qCom><vUnCom>{unit}</vUnCom><vProd>{Amount(gross)}</vProd><cEANTrib>SEM GTIN</cEANTrib>
            <uTrib>UN</uTrib><qTrib>2.0000</qTrib><vUnTrib>{unit}</vUnTrib>{freightXml}{discountXml}<indTot>1</indTot></prod>
            <imposto><ICMS><ICMSSN102><orig>0</orig><CSOSN>102</CSOSN></ICMSSN102></ICMS><PIS><PISNT><CST>07</CST></PISNT></PIS>
            <COFINS><COFINSNT><CST>07</CST></COFINSNT></COFINS></imposto></det>
            <total><ICMSTot><vBC>0.00</vBC><vICMS>0.00</vICMS><vICMSDeson>0.00</vICMSDeson><vFCP>0.00</vFCP><vBCST>0.00</vBCST><vST>0.00</vST>
            <vFCPST>0.00</vFCPST><vFCPSTRet>0.00</vFCPSTRet><vProd>{Amount(gross)}</vProd><vFrete>{Amount(freight)}</vFrete><vSeg>0.00</vSeg><vDesc>{Amount(discount)}</vDesc>
            <vII>0.00</vII><vIPI>0.00</vIPI><vIPIDevol>0.00</vIPIDevol><vPIS>0.00</vPIS><vCOFINS>0.00</vCOFINS><vOutro>0.00</vOutro><vNF>{total}</vNF></ICMSTot></total>
            <transp><modFrete>9</modFrete></transp><pag><detPag><tPag>01</tPag><vPag>{total}</vPag></detPag></pag></infNFe></NFe>
            """);
        customize?.Invoke(xml);
        var signer = new SignedXml(xml) { SigningKey = key, KeyInfo = new KeyInfo() };
        signer.KeyInfo.AddClause(new KeyInfoX509Data(certificate));
        signer.SignedInfo!.CanonicalizationMethod = SignedXml.XmlDsigC14NTransformUrl;
        signer.SignedInfo.SignatureMethod = SignedXml.XmlDsigRSASHA1Url;
        var reference = new Reference("#NFe" + accessKey) { DigestMethod = SignedXml.XmlDsigSHA1Url };
        reference.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        reference.AddTransform(new XmlDsigC14NTransform());
        signer.AddReference(reference);
        signer.ComputeSignature();
        xml.DocumentElement!.AppendChild(xml.ImportNode(signer.GetXml(), true));
        return (accessKey, Convert.ToBase64String(reference.DigestValue!), Encoding.UTF8.GetBytes(xml.OuterXml));
    }

    private static string Reply(bool query, string outer, string inner, string key, string digest)
    {
        var service = query ? "NFeConsultaProtocolo4" : "NFeAutorizacao4";
        var label = query ? "retConsSitNFe" : "retEnviNFe";
        var identity = query ? $"<chNFe>{key}</chNFe>" : "";
        const string at = "2026-12-02T10:00:00-03:00";
        return $"""
            <Envelope xmlns="http://www.w3.org/2003/05/soap-envelope"><Body><nfeResultMsg xmlns="http://www.portalfiscal.inf.br/nfe/wsdl/{service}">
            <{label} xmlns="http://www.portalfiscal.inf.br/nfe" versao="4.00"><tpAmb>2</tpAmb><verAplic>MGTeste</verAplic><cStat>{outer}</cStat>
            <xMotivo>Resposta ficticia</xMotivo><cUF>31</cUF><dhRecbto>{at}</dhRecbto>{identity}<protNFe versao="4.00"><infProt><tpAmb>2</tpAmb>
            <verAplic>MGTeste</verAplic><chNFe>{key}</chNFe><dhRecbto>{at}</dhRecbto><nProt>131260000000082</nProt><digVal>{digest}</digVal>
            <cStat>{inner}</cStat><xMotivo>Protocolo ficticio</xMotivo></infProt></protNFe></{label}></nfeResultMsg></Body></Envelope>
            """;
    }

    private sealed class NfeTestHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => respond(request);
    }

    private sealed class NfeTestSchemas : IDisposable
    {
        private readonly DirectoryInfo? temporary;
        public string Path { get; }

        public NfeTestSchemas(string? configured)
        {
            if (configured is not null) { Path = configured; return; }
            temporary = Directory.CreateTempSubdirectory("tonni-nfe-");
            Path = temporary.FullName;
            foreach (var (file, root) in new[] { ("nfe", "NFe"), ("enviNFe", "enviNFe"), ("consSitNFe", "consSitNFe"),
                         ("retEnviNFe", "retEnviNFe"), ("retConsSitNFe", "retConsSitNFe"), ("procNFe", "nfeProc") })
                File.WriteAllText(System.IO.Path.Combine(Path, file + "_v4.00.xsd"),
                    $"<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema' targetNamespace='http://www.portalfiscal.inf.br/nfe'><xs:element name='{root}' type='xs:anyType'/></xs:schema>");
        }

        public void Dispose()
        {
            if (temporary is null) return;
            foreach (var file in temporary.EnumerateFiles()) file.Delete();
            temporary.Delete();
        }
    }
}
