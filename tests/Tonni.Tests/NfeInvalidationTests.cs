using System.Data;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed class NfeInvalidationTransportTests
{
    [Fact]
    public async Task InvalidationSignsTheOfficialIdentifierAndCorrelatesSefazResults()
    {
        var row = new NfeInvalidation { Cnpj = "92123456000100", Year = 2026, Series = 3, FirstNumber = 51, LastNumber = 59,
            Reason = "Falha de sequência no teste" };
        using var schemas = new InvalidationSchemas();
        using var rsa = RSA.Create(2048);
        using var cert = new CertificateRequest("CN=Inutilizacao Ficticia Tonni", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        var xml = NfeTransport.SignInvalidation(row, cert);
        var signed = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        signed.LoadXml(Encoding.UTF8.GetString(xml));
        var signature = new SignedXml(signed);
        signature.LoadXml((XmlElement)signed.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl)[0]!);
        Assert.True(signature.CheckSignature(cert, verifySignatureOnly: true));
        Assert.Equal("#ID31269212345600010055003000000051000000059", ((Reference)signature.SignedInfo!.References[0]!).Uri);
        Assert.Contains("Falha de sequência no teste", signed.InnerText);

        const string matching = "<ano>26</ano><CNPJ>92123456000100</CNPJ><mod>55</mod><serie>3</serie><nNFIni>51</nNFIni><nNFFin>59</nNFFin>";
        async Task<NfeInvalidationOutcome> Exchange(string code, string range = matching, string protocol = "131260000000082", string environment = "2")
        {
            var payload = $"""
                <Envelope xmlns="http://www.w3.org/2003/05/soap-envelope"><Body><nfeResultMsg xmlns="http://www.portalfiscal.inf.br/nfe/wsdl/NFeInutilizacao4">
                <retInutNFe xmlns="http://www.portalfiscal.inf.br/nfe" versao="4.00"><infInut><tpAmb>{environment}</tpAmb><verAplic>MGTeste</verAplic>
                <cStat>{code}</cStat><xMotivo>Retorno fictício</xMotivo><cUF>31</cUF>{range}<dhRecbto>2026-12-06T12:00:00-03:00</dhRecbto>
                {(protocol.Length == 0 ? "" : $"<nProt>{protocol}</nProt>")}</infInut></retInutNFe></nfeResultMsg></Body></Envelope>
                """;
            using var client = new HttpClient(new InvalidationHandler(async request =>
            {
                Assert.Equal("/nfe2/services/NFeInutilizacao4", request.RequestUri!.AbsolutePath);
                Assert.Contains("/nfeInutilizacaoNF", request.Content!.Headers.ContentType!.ToString());
                var outgoing = await request.Content.ReadAsStringAsync();
                var embedded = XDocument.Parse(outgoing).Descendants(XName.Get("inutNFe", "http://www.portalfiscal.inf.br/nfe")).Single();
                Assert.True(XNode.DeepEquals(XElement.Parse(Encoding.UTF8.GetString(xml)), embedded));
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload) };
            })) { BaseAddress = new Uri("https://homologacao.invalid/nfe2/services/") };
            return await NfeTransport.ExchangeInvalidationAsync(client, schemas.Credentials, row, xml, CancellationToken.None);
        }

        var approved = await Exchange("102");
        Assert.Equal(NfeInvalidations.Confirmed, approved.Status);
        Assert.Equal("131260000000082", approved.Protocol);
        Assert.Contains("retInutNFe", Encoding.UTF8.GetString(approved.Response!));
        Assert.Equal(NfeInvalidations.Uncertain, (await Exchange("102", matching.Replace(">59<", ">60<"))).Status);
        Assert.Equal(NfeInvalidations.Uncertain, (await Exchange("102", environment: "1")).Status);
        Assert.Equal(NfeInvalidations.Uncertain, (await Exchange("102", protocol: "")).Status);
        Assert.Equal(NfeInvalidations.Recovered, (await Exchange("563", range: "")).Status);
        Assert.Equal(NfeInvalidations.Conflict, (await Exchange("563", range: "", protocol: "")).Status);
        Assert.Equal(NfeInvalidations.Conflict, (await Exchange("241", range: "", protocol: "")).Status);
        Assert.Equal(NfeInvalidations.Rejected, (await Exchange("203", range: "", protocol: "")).Status);
    }

    private sealed class InvalidationHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => reply(request);
    }
}

public sealed partial class MySqlTests
{
    [Fact]
    public async Task InvalidationReservesTheRangeAndPreservesTheSameRequestOnRetry()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var fiscal = new FiscalDocuments(db, admin, audit, product);
        var issuer = await fiscal.IssuerAsync(ct);
        await fiscal.SaveIssuerAsync(new("Emitente fictício", "92123456000100", null, "3106200", "Rua fictícia, 1", "30110000", issuer.Version), ct);
        using var schemas = new InvalidationSchemas();
        var service = new NfeInvalidations(db, admin, audit, fiscal, new NfeTransport((_, _) => schemas.Credentials));
        var input = new NfeInvalidationInput(Guid.NewGuid(), NfeInvalidations.CurrentYear, 17, 100, 105, "Falha fictícia na sequência.");
        await Assert.ThrowsAsync<InvalidData>(() => service.PreviewAsync(input with { LastNumber = 10100 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.PreviewAsync(input with { Year = input.Year + 1 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.PreviewAsync(input with { Reason = "Curta" }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.QueueAsync(input, ct));
        var preview = await service.PreviewAsync(input, ct);
        var checkedInput = input with { Fingerprint = preview.Fingerprint };
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.QueueAsync(checkedInput with { LastNumber = 106 }, ct));
        var id = await service.QueueAsync(checkedInput, ct);
        Assert.Equal(input.Operation, id);
        Assert.Equal(id, await service.QueueAsync(checkedInput, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.PreviewAsync(input with { Operation = Guid.NewGuid(), FirstNumber = 103, LastNumber = 107 }, ct));
        var queued = await service.GetAsync(id, ct);
        Assert.Equal(NfeInvalidations.Pending, queued.Status);
        Assert.StartsWith("IU", queued.Code);
        var jobs = await db.NfeInvalidations.Where(row => row.Id == id).Select(row => row.JobId).ToArrayAsync(ct);
        Assert.Single(jobs);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.RetryAsync(id, queued.Version, ct));

        var recovered = new NfeInvalidation { Id = Guid.NewGuid(), CompanyId = admin.CompanyId, BranchId = admin.BranchId, JobId = Guid.NewGuid(),
            ActorId = admin.User.Id, Cnpj = preview.Cnpj, Year = input.Year, Series = 18, FirstNumber = 106, LastNumber = 108,
            Reason = input.Reason!, Fingerprint = new string('F', 64), Status = NfeInvalidations.Uncertain, Message = "Retorno fictício indefinido",
            RequestXml = "<pedidoFicticio/>"u8.ToArray(), Created = DateTimeOffset.UtcNow, Updated = DateTimeOffset.UtcNow };
        db.NfeInvalidations.Add(recovered);
        await db.SaveChangesAsync(ct);
        var previousJob = recovered.JobId;
        await service.RetryAsync(recovered.Id, 1, ct);
        Assert.Equal(NfeInvalidations.Pending, recovered.Status);
        Assert.NotEqual(previousJob, recovered.JobId);
        Assert.Equal("<pedidoFicticio/>"u8.ToArray(), (await service.XmlAsync(recovered.Id, false, ct)).Content);
        await Assert.ThrowsAsync<MissingRecord>(() => service.XmlAsync(recovered.Id, true, ct));
        Assert.Contains((await service.ListAsync(input.Year, NfeInvalidations.Pending, 1, ct)).Rows, row => row.Id == id);
        var other = admin.Units.First(row => row.Active && row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId);
        var sibling = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var outside = new NfeInvalidations(db, sibling, new(db, sibling), new(db, sibling, new(db, sibling), product), new((_, _) => schemas.Credentials));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.GetAsync(id, ct));
        var technician = await SignIn(db, "tecnico");
        var restricted = new NfeInvalidations(db, technician, new(db, technician), new(db, technician, new(db, technician), product), new((_, _) => schemas.Credentials));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.GetAsync(id, ct));
        await transaction.RollbackAsync(ct);
    }
}

internal sealed class InvalidationSchemas : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("tonni-inutilizacao-").FullName;
    public NfeCredentials Credentials => new(directory, "0623079040081", new string('A', 64));

    public InvalidationSchemas()
    {
        foreach (var name in new[] { "nfe", "enviNFe", "consSitNFe", "retEnviNFe", "retConsSitNFe", "procNFe", "inutNFe", "retInutNFe" })
            File.WriteAllText(Credentials.Schema(name), $"""
                <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="http://www.portalfiscal.inf.br/nfe">
                  <xs:element name="{name}" type="xs:anyType"/>
                </xs:schema>
                """);
    }

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(directory)) File.Delete(file);
        Directory.Delete(directory);
    }
}
