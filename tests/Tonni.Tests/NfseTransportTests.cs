using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Tonni.Application;
using Xunit;

namespace Tonni.Tests;

public sealed class NfseTransportTests
{
    private const string Dps = "DPS310620029212345600010000001000000000000001";
    private static readonly string AccessKey = new('7', 50);

    [Fact]
    public async Task SendConsumesOnlyMatchingInvoiceAndKeepsRejectionCodes()
    {
        var invoice = Invoice(Dps);
        var signedDps = "DPS assinada de teste"u8.ToArray();
        using var acceptedHandler = new FakeSefin(Reply(HttpStatusCode.Created,
            new { tipoAmbiente = 2, idDps = Dps, chaveAcesso = AccessKey, nfseXmlGZipB64 = Package(invoice) }));
        using var accepted = Client(acceptedHandler);
        var status = await NfseTransport.ExchangeAsync(accepted, Dps, signedDps, false, CancellationToken.None);
        Assert.Equal(Nfse.Authorized, status.Status);
        Assert.Equal(invoice, status.Invoice);
        Assert.Equal(["POST /API/SefinNacional/nfse"], acceptedHandler.Requests);
        Assert.Equal(Package(signedDps), acceptedHandler.EncodedDps);

        using var wrongHandler = new FakeSefin(Reply(HttpStatusCode.Created,
            new { tipoAmbiente = 1, idDps = Dps, chaveAcesso = AccessKey, nfseXmlGZipB64 = Package(invoice) }));
        using var wrong = Client(wrongHandler);
        Assert.Equal(Nfse.Uncertain, (await NfseTransport.ExchangeAsync(wrong, Dps, signedDps, false, CancellationToken.None)).Status);

        using var rejectedHandler = new FakeSefin(Reply(HttpStatusCode.BadRequest, new { tipoAmbiente = 2, erros = new[] { new { codigo = "E001", descricao = "Dado privado" } } }),
            () => new(HttpStatusCode.NotFound));
        using var rejected = Client(rejectedHandler);
        var refusal = await NfseTransport.ExchangeAsync(rejected, Dps, signedDps, false, CancellationToken.None);
        Assert.Equal(Nfse.Rejected, refusal.Status);
        Assert.Contains("E001", refusal.Message);
        Assert.DoesNotContain("Dado privado", refusal.Message);
        Assert.Equal(["POST /API/SefinNacional/nfse", "GET /API/SefinNacional/dps/" + Dps], rejectedHandler.Requests);
    }

    [Fact]
    public async Task IndeterminatePostRecoversByDpsAndDoesNotSendAgain()
    {
        using var handler = new FakeSefin(() => throw new HttpRequestException(), Reply(HttpStatusCode.OK, new { tipoAmbiente = 2, chaveAcesso = AccessKey }),
            Reply(HttpStatusCode.OK, new { tipoAmbiente = 2, chaveAcesso = AccessKey, nfseXmlGZipB64 = Package(Invoice(Dps)) }));
        using var client = Client(handler);
        Assert.Equal(Nfse.Uncertain, (await NfseTransport.ExchangeAsync(client, Dps, [1], false, CancellationToken.None)).Status);
        var recovered = await NfseTransport.ExchangeAsync(client, Dps, [1], true, CancellationToken.None);
        Assert.Equal(Nfse.Authorized, recovered.Status);
        Assert.Equal(AccessKey, recovered.Key);
        Assert.Equal(["POST /API/SefinNacional/nfse", "GET /API/SefinNacional/dps/" + Dps, "GET /API/SefinNacional/nfse/" + AccessKey], handler.Requests);
    }

    private static byte[] Invoice(string id) => Encoding.UTF8.GetBytes($"""
        <NFSe xmlns="http://www.sped.fazenda.gov.br/nfse"><infNFSe Id="NFS{AccessKey}"><DPS><infDPS Id="{id}"><tpAmb>2</tpAmb></infDPS></DPS></infNFSe></NFSe>
        """);

    private static string Package(byte[] bytes)
    {
        using var result = new MemoryStream();
        using (var gzip = new GZipStream(result, CompressionLevel.Fastest, leaveOpen: true)) gzip.Write(bytes);
        return Convert.ToBase64String(result.ToArray());
    }

    private static Func<HttpResponseMessage> Reply(HttpStatusCode code, object body) => () => new(code) { Content = new StringContent(JsonSerializer.Serialize(body)) };
    private static HttpClient Client(HttpMessageHandler handler) => new(handler, disposeHandler: false) { BaseAddress = new("https://sefin.test/API/SefinNacional/") };

    private sealed class FakeSefin(params Func<HttpResponseMessage>[] planned) : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> responses = new(planned);
        public List<string> Requests { get; } = [];
        public string? EncodedDps { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add($"{request.Method} {request.RequestUri!.AbsolutePath}");
            if (request.Content is not null)
            {
                using var content = JsonDocument.Parse(await request.Content.ReadAsStringAsync(cancellationToken));
                EncodedDps = content.RootElement.GetProperty("dpsXmlGZipB64").GetString();
            }
            return responses.Dequeue()();
        }
    }
}
