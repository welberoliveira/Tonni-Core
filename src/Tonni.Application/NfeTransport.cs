using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Microsoft.Extensions.Configuration;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record NfeCredentials(string? SchemaDirectory, string? StateRegistration, string? Fingerprint, string? Certificate = null,
    string? Password = null)
{
    public bool Configured => SchemaDirectory is not null && StateRegistration is { Length: 13 } && StateRegistration.All(char.IsAsciiDigit)
        && Fingerprint is { Length: 64 } && Fingerprint.All(char.IsAsciiHexDigit)
        && new[] { "nfe", "enviNFe", "consSitNFe", "retEnviNFe", "retConsSitNFe", "procNFe" }.All(name => File.Exists(Schema(name)));

    public bool InvalidationConfigured => Configured && File.Exists(Schema("inutNFe")) && File.Exists(Schema("retInutNFe"));

    public string Schema(string name) => Path.Combine(SchemaDirectory!, name + "_v4.00.xsd");
}

public sealed record NfeOutcome(string Status, string Message, string? Protocol = null, byte[]? AuthorizedXml = null);

public sealed partial class NfeTransport(Func<Guid, Guid, NfeCredentials> credentials)
{
    private static readonly Uri Endpoint = new("https://hnfe.fazenda.mg.gov.br/nfe2/services/");
    private static readonly XNamespace Soap = "http://www.w3.org/2003/05/soap-envelope";
    private const string ServiceNamespace = "http://www.portalfiscal.inf.br/nfe/wsdl/";

    public static NfeTransport FromConfiguration(IConfiguration config) => new((company, branch) =>
    {
        var section = config.GetSection($"Tonni:Nfe:Credenciais:{company:D}:{branch:D}");
        return config.GetValue<bool>("Tonni:Nfe:HabilitarHomologacaoMg")
            ? new(config["Tonni:Nfe:Esquemas"], section["InscricaoEstadual"], section["CertificadoSha256"], section["Certificado"], section["Senha"])
            : new(null, null, null);
    });

    public NfeCredentials Material(Guid company, Guid branch) => credentials(company, branch);

    public async Task<NfeOutcome> RunAsync(NfeSubmission item, bool query, CancellationToken ct)
    {
        var material = Material(item.CompanyId, item.BranchId);
        if (!material.Configured || !query && (!string.Equals(item.SignerFingerprint, material.Fingerprint, StringComparison.OrdinalIgnoreCase)
                || item.StateRegistration != material.StateRegistration)
            || !File.Exists(material.Certificate)) return Missing(query);
        using var certificate = OpenCertificate(material);
        if (certificate is null) return Missing(query);
        using var client = ClientWithCertificate(certificate);
        return await ExchangeAsync(client, material, item.AccessKey, item.Digest, item.SignedXml, query, ct);
    }

    private static X509Certificate2? OpenCertificate(NfeCredentials material)
    {
        X509Certificate2 certificate;
        try { certificate = X509CertificateLoader.LoadPkcs12FromFile(material.Certificate!, material.Password, X509KeyStorageFlags.EphemeralKeySet); }
        catch (Exception error) when (error is CryptographicException or IOException or UnauthorizedAccessException) { return null; }
        var now = DateTime.UtcNow;
        if (certificate.HasPrivateKey && certificate.NotBefore.ToUniversalTime() <= now && certificate.NotAfter.ToUniversalTime() > now
            && string.Equals(material.Fingerprint, certificate.GetCertHashString(HashAlgorithmName.SHA256), StringComparison.OrdinalIgnoreCase))
            return certificate;
        certificate.Dispose();
        return null;
    }

    private static HttpClient ClientWithCertificate(X509Certificate2 certificate)
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = false, ClientCertificateOptions = ClientCertificateOption.Manual };
        handler.ClientCertificates.Add(certificate);
        return new HttpClient(handler) { BaseAddress = Endpoint, MaxResponseContentBufferSize = 2 * NfeXml.Limit,
            Timeout = TimeSpan.FromSeconds(25) };
    }

    public static async Task<NfeOutcome> ExchangeAsync(HttpClient client, NfeCredentials material, string key, string digest, byte[] xml,
        bool query, CancellationToken ct)
    {
        if (!NfeXml.ValidKey(key)) return new(Nfe.Blocked, "Chave de acesso inválida para a comunicação fiscal.");
        var ns = NfeXml.Ns;
        var service = query ? "NFeConsultaProtocolo4" : "NFeAutorizacao4";
        XNamespace ws = ServiceNamespace + service;
        var operation = query ? "nfeConsultaNF" : "nfeAutorizacaoLote";
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(28));
        try
        {
            var invoice = NfeXml.Read(xml);
            var message = query
                ? new XElement(ns + "consSitNFe", new XAttribute("versao", "4.00"), new XElement(ns + "tpAmb", "2"),
                    new XElement(ns + "xServ", "CONSULTAR"), new XElement(ns + "chNFe", key))
                : new XElement(ns + "enviNFe", new XAttribute("versao", "4.00"), new XElement(ns + "idLote", key[29..43]),
                    new XElement(ns + "indSinc", "1"), invoice);
            NfeXml.ValidateSchema(message, material.Schema(message.Name.LocalName));
            var envelope = new XElement(Soap + "Envelope", new XElement(Soap + "Body", new XElement(ws + "nfeDadosMsg", message)));
            using var request = new HttpRequestMessage(HttpMethod.Post, service)
            {
                Content = new StringContent(envelope.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "application/soap+xml")
            };
            request.Content.Headers.ContentType!.Parameters.Add(new NameValueHeaderValue("action", $"\"{ws}/{operation}\""));
            using var response = await client.SendAsync(request, deadline.Token);
            if (!response.IsSuccessStatusCode) return Uncertain();
            var bytes = await response.Content.ReadAsByteArrayAsync(deadline.Token);
            if (bytes.Length > 2 * NfeXml.Limit) return Uncertain();
            var soap = NfeXml.Read(bytes);
            var result = soap.Name == Soap + "Envelope" ? soap.Element(Soap + "Body")?.Element(ws + "nfeResultMsg") : null;
            var label = query ? "retConsSitNFe" : "retEnviNFe";
            var payload = result?.Element(ns + label);
            if (payload is null || NfeXml.Value(payload, "tpAmb") != "2" || NfeXml.Value(payload, "cUF") != "31") return Uncertain();
            NfeXml.ValidateSchema(payload, material.Schema(label));
            return Result(payload, material, invoice, key, digest, query);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return Uncertain(); }
        catch (Exception error) when (error is HttpRequestException or IOException or XmlException or XmlSchemaException or UnauthorizedAccessException)
        { return Uncertain(); }
    }

    private static NfeOutcome Result(XElement payload, NfeCredentials material, XElement invoice, string key, string digest, bool query)
    {
        var ns = NfeXml.Ns;
        var outer = NfeXml.Value(payload, "cStat");
        if (query && NfeXml.Value(payload, "chNFe") is string returnedKey && returnedKey != key) return Uncertain();
        var protocols = payload.Elements(ns + "protNFe").Take(2).ToArray();
        var protocol = protocols is [var single] ? single : null;
        var info = protocol?.Element(ns + "infProt");
        var inner = NfeXml.Value(info, "cStat");
        if (info is not null && (NfeXml.Value(info, "tpAmb") != "2" || NfeXml.Value(info, "chNFe") != key)) return Uncertain();
        if ((query ? outer is "100" or "150" : outer == "104") && inner is "100" or "150")
        {
            var number = NfeXml.Value(info, "nProt");
            if (number is not { Length: 15 } || !number.All(char.IsAsciiDigit) || NfeXml.Value(info, "digVal") != digest) return Uncertain();
            var complete = new XElement(ns + "nfeProc", new XAttribute("versao", "4.00"), invoice, protocol);
            NfeXml.ValidateSchema(complete, material.Schema("procNFe"));
            return new(Nfe.Authorized, Message(info, inner), number, Encoding.UTF8.GetBytes(complete.ToString(SaveOptions.DisableFormatting)));
        }
        var status = inner ?? outer;
        var source = inner is null ? payload : info;
        if (status is "101" or "110" or "205" or "301" or "302") return new(Nfe.Closed, Message(source, status));
        if (status is "204" or "539" or "217" or "108" or "109" or "656") return Uncertain();
        if (!query && (outer != "104" || info is not null) && status is { Length: 3 } && status.All(char.IsAsciiDigit) && status[0] is >= '2' and <= '9')
            return new(Nfe.Rejected, Message(source, status));
        return Uncertain();
    }

    private static string Message(XElement? source, string code)
    {
        var reason = NfeXml.Value(source, "xMotivo") ?? "Retorno processado.";
        return $"SEFAZ {code} · {new string(reason.Where(c => !char.IsControl(c)).Take(200).ToArray())}";
    }

    private static NfeOutcome Uncertain() => new(Nfe.Uncertain, "Resultado em verificação. Consulte a chave antes de preparar outro envio.");
    private static NfeOutcome Missing(bool query) => new(query ? Nfe.Uncertain : Nfe.Blocked,
        "Confira o certificado, a inscrição estadual e os esquemas de Homologação da filial.");
}
