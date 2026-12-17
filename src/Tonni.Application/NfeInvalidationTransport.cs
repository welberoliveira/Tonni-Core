using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class NfeTransport
{
    private const string InvalidationService = "NFeInutilizacao4";
    private const string InvalidationOperation = "nfeInutilizacaoNF";
    private static readonly XNamespace InvalidationNamespace = ServiceNamespace + InvalidationService;

    public async Task<NfeInvalidationOutcome> RunInvalidationAsync(NfeInvalidation row, Func<byte[], CancellationToken, Task> saveRequest,
        CancellationToken ct)
    {
        var material = Material(row.CompanyId, row.BranchId);
        if (!material.InvalidationConfigured || !File.Exists(material.Certificate)) return InvalidCredentials(row);
        using var certificate = OpenCertificate(material);
        if (certificate is null) return InvalidCredentials(row);

        var recovering = row.RequestXml is not null;
        byte[] request;
        try
        {
            request = row.RequestXml ?? SignInvalidation(row, certificate);
            NfeXml.ValidateSchema(NfeXml.Read(request), material.Schema("inutNFe"));
        }
        catch (Exception error) when (error is CryptographicException or XmlException or XmlSchemaException or IOException or UnauthorizedAccessException)
        {
            return new(recovering ? NfeInvalidations.Uncertain : NfeInvalidations.Blocked,
                "Confira a assinatura e os esquemas XML de inutilização da filial.");
        }
        if (!recovering) await saveRequest(request, ct);

        using var client = ClientWithCertificate(certificate);
        var outcome = await ExchangeInvalidationAsync(client, material, row, request, ct);
        return recovering && outcome.Status == NfeInvalidations.Rejected
            ? outcome with { Status = NfeInvalidations.Uncertain, Message = "A tentativa anterior segue sem confirmação. " + outcome.Message }
            : outcome;
    }

    private static NfeInvalidationOutcome InvalidCredentials(NfeInvalidation row) =>
        new(row.RequestXml is null ? NfeInvalidations.Blocked : NfeInvalidations.Uncertain, "Confira o certificado e os XSD de inutilização de Homologação.");

    public static byte[] SignInvalidation(NfeInvalidation row, X509Certificate2 certificate)
    {
        var ns = NfeXml.Ns;
        var id = FormattableString.Invariant($"ID31{row.Year % 100:D2}{row.Cnpj}55{row.Series:D3}{row.FirstNumber:D9}{row.LastNumber:D9}");
        var body = new XElement(ns + "inutNFe", new XAttribute("versao", "4.00"),
            new XElement(ns + "infInut", new XAttribute("Id", id),
                new XElement(ns + "tpAmb", "2"), new XElement(ns + "xServ", "INUTILIZAR"), new XElement(ns + "cUF", "31"),
                new XElement(ns + "ano", (row.Year % 100).ToString("D2", CultureInfo.InvariantCulture)), new XElement(ns + "CNPJ", row.Cnpj),
                new XElement(ns + "mod", "55"), new XElement(ns + "serie", row.Series), new XElement(ns + "nNFIni", row.FirstNumber),
                new XElement(ns + "nNFFin", row.LastNumber), new XElement(ns + "xJust", row.Reason)));
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        document.LoadXml(body.ToString(SaveOptions.DisableFormatting));
        using var key = certificate.GetRSAPrivateKey() ?? throw new CryptographicException("Certificado sem chave RSA.");
        var signer = new SignedXml(document) { SigningKey = key, KeyInfo = new KeyInfo() };
        signer.SignedInfo!.SignatureMethod = SignedXml.XmlDsigRSASHA1Url;
        signer.SignedInfo.CanonicalizationMethod = SignedXml.XmlDsigC14NTransformUrl;
        signer.KeyInfo.AddClause(new KeyInfoX509Data(certificate));
        var reference = new Reference("#" + id) { DigestMethod = SignedXml.XmlDsigSHA1Url };
        reference.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        reference.AddTransform(new XmlDsigC14NTransform());
        signer.AddReference(reference);
        signer.ComputeSignature();
        document.DocumentElement!.AppendChild(document.ImportNode(signer.GetXml(), true));
        return Encoding.UTF8.GetBytes(document.OuterXml);
    }

    public static async Task<NfeInvalidationOutcome> ExchangeInvalidationAsync(HttpClient client, NfeCredentials material, NfeInvalidation row,
        byte[] signed, CancellationToken ct)
    {
        var ns = NfeXml.Ns;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(28));
        try
        {
            var xml = NfeXml.Read(signed);
            if (xml.Name != ns + "inutNFe" || !Matches(xml.Element(ns + "infInut"), row, required: true)
                || NfeXml.Value(xml.Element(ns + "infInut"), "tpAmb") != "2")
                return new(NfeInvalidations.Uncertain, "O XML do pedido não corresponde à faixa salva.");
            NfeXml.ValidateSchema(xml, material.Schema("inutNFe"));
            var envelope = new XElement(Soap + "Envelope",
                new XElement(Soap + "Body", new XElement(InvalidationNamespace + "nfeDadosMsg", xml)));
            using var request = new HttpRequestMessage(HttpMethod.Post, InvalidationService)
            {
                Content = new StringContent(envelope.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "application/soap+xml")
            };
            request.Content.Headers.ContentType!.Parameters.Add(new NameValueHeaderValue("action", $"\"{InvalidationNamespace}/{InvalidationOperation}\""));
            using var response = await client.SendAsync(request, deadline.Token);
            if (!response.IsSuccessStatusCode) return UncertainInvalidation();
            var bytes = await response.Content.ReadAsByteArrayAsync(deadline.Token);
            if (bytes.Length > 2 * NfeXml.Limit) return UncertainInvalidation();
            var soap = NfeXml.Read(bytes);
            var packet = soap.Name == Soap + "Envelope"
                ? soap.Element(Soap + "Body")?.Element(InvalidationNamespace + "nfeResultMsg")?.Element(ns + "retInutNFe")
                : null;
            if (packet is null || (string?)packet.Attribute("versao") != "4.00") return UncertainInvalidation();
            NfeXml.ValidateSchema(packet, material.Schema("retInutNFe"));
            var info = packet.Element(ns + "infInut");
            if (NfeXml.Value(info, "tpAmb") != "2" || NfeXml.Value(info, "cUF") != "31") return UncertainInvalidation();
            var code = NfeXml.Value(info, "cStat");
            var protocol = NfeXml.Value(info, "nProt");
            var validProtocol = protocol is { Length: 15 } && protocol.All(char.IsAsciiDigit);
            var result = Encoding.UTF8.GetBytes(packet.ToString(SaveOptions.DisableFormatting));

            if (code == "102" && validProtocol && Matches(info, row, required: true))
                return new(NfeInvalidations.Confirmed, Message(info, code), protocol, result);
            if (code == "563" && validProtocol && Matches(info, row, required: false))
                return new(NfeInvalidations.Recovered, Message(info, code), protocol, result);
            if (!Matches(info, row, required: false)) return UncertainInvalidation();
            if (code is "241" or "256" or "563")
                return new(NfeInvalidations.Conflict, Message(info, code), validProtocol ? protocol : null, result);
            if (code is "102" or "108" or "109" or "656" or "999")
                return UncertainInvalidation() with { Response = result };
            if (code is { Length: 3 } && code.All(char.IsAsciiDigit) && code[0] is >= '2' and <= '9')
                return new(NfeInvalidations.Rejected, Message(info, code), Response: result);
            return UncertainInvalidation();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return UncertainInvalidation(); }
        catch (Exception error) when (error is HttpRequestException or XmlException or XmlSchemaException or IOException or UnauthorizedAccessException)
        { return UncertainInvalidation(); }
    }

    private static bool Matches(XElement? info, NfeInvalidation row, bool required)
    {
        bool Number(string field, int expected) => NfeXml.Value(info, field) is string value
            ? int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var actual) && actual == expected : !required;
        var cnpj = NfeXml.Value(info, "CNPJ");
        return (cnpj is null ? !required : cnpj == row.Cnpj) && Number("ano", row.Year % 100) && Number("mod", 55)
            && Number("serie", row.Series) && Number("nNFIni", row.FirstNumber) && Number("nNFFin", row.LastNumber);
    }

    private static NfeInvalidationOutcome UncertainInvalidation() =>
        new(NfeInvalidations.Uncertain, "Retorno indefinido. Confira ou reenvie o mesmo pedido para recuperar o protocolo.");
}
