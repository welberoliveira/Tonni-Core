using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Tonni.Modules;

namespace Tonni.Infrastructure;

public sealed record EsocialResult(string? Protocol, string Code, string Message, EsocialEventOutcome? Event = null,
    IReadOnlyList<string>? Occurrences = null);
public sealed record EsocialEventOutcome(string Id, string Code, string? Receipt, IReadOnlyList<string> Occurrences);

public static class Esocial
{
    private const string Host = "https://webservices.producaorestrita.esocial.gov.br/servicos/empregador/";
    private const string Contract = "http://www.esocial.gov.br/servicos/empregador/lote/eventos/envio/";
    private const string SendSchema = "http://www.esocial.gov.br/schema/lote/eventos/envio/v1_1_1";
    private const string QuerySchema = "http://www.esocial.gov.br/schema/lote/eventos/envio/consulta/retornoProcessamento/v1_0_0";
    private static readonly string[] Events = ["evtCAT", "evtMonit", "evtAfastTemp", "evtExpRisco"];
    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";

    public static string? NormalizeDocument(string? value, bool allowRoot = false) =>
        BrazilianTaxDocument.Normalize(value, allowRoot);

    public static bool MatchesEmployer(string registration, string? taxId) =>
        NormalizeDocument(registration, allowRoot: true) == registration && NormalizeDocument(taxId) is { } employer
        && (employer == registration || employer.Length == 14 && employer[..8] == registration);

    public static XElement ReadBatch(string input, SstEsocialProfile profile, string schemaPath)
    {
        var batch = Read(input);
        if (profile.Environment != IntegrationCatalog.Testing) throw new EsaFormatException("Use um perfil de homologação para a produção restrita.");
        XNamespace ns = SendSchema;
        if (batch.Name != ns + "eSocial") throw new EsaFormatException("Use um lote de envio eSocial no leiaute v1.1.1.");
        if (!MatchesIdentification(batch.Descendants(ns + "ideEmpregador").FirstOrDefault(), profile.Registration))
            throw new EsaFormatException("A inscrição do empregador no lote deve corresponder à configuração de homologação da ordem.");
        if (!MatchesIdentification(batch.Descendants(ns + "ideTransmissor").FirstOrDefault(), profile.Transmitter))
            throw new EsaFormatException("A identificação do transmissor no lote deve corresponder ao perfil conferido.");
        var events = batch.Descendants(ns + "evento").ToArray();
        if (events.Length is <1 or >50 || events.Any(item => !IsSignedRestrictedEvent(item, profile.Registration)))
            throw new EsaFormatException("Use eventos com assinatura, ambiente 2 e a mesma inscrição do empregador do lote.");
        var schemas = BatchSchema(schemaPath);
        try { new XDocument(new XElement(batch)).Validate(schemas, null); }
        catch (XmlSchemaValidationException) { throw new EsaFormatException("A estrutura do lote diverge do XSD de envio."); }
        return batch;
    }

    public static XmlSchemaSet BatchSchema(string schemaPath)
    {
        var schemas = new XmlSchemaSet { XmlResolver = null };
        using var schema = XmlReader.Create(schemaPath, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        schemas.Add(SendSchema, schema);
        schemas.Compile();
        return schemas;
    }

    public static string CreateBatch(SstEsocialProfile profile, string id, XElement packet)
    {
        XNamespace ns = SendSchema;
        XElement Identity(string tag, string document) => new(ns + tag,
            new XElement(ns + "tpInsc", document.Length == 11 ? "2" : "1"), new XElement(ns + "nrInsc", document));
        return new XElement(ns + "eSocial", new XElement(ns + "envioLoteEventos", new XAttribute("grupo", 2),
            Identity("ideEmpregador", profile.Registration), Identity("ideTransmissor", profile.Transmitter),
            new XElement(ns + "eventos", new XElement(ns + "evento", new XAttribute("Id", id), packet))))
            .ToString(SaveOptions.DisableFormatting);
    }

    private static bool MatchesIdentification(XElement? group, string document) => group is not null
        && group.Element(group.Name.Namespace + "nrInsc")?.Value == document
        && group.Element(group.Name.Namespace + "tpInsc")?.Value == (document.Length == 11 ? "2" : "1");

    private static bool IsSignedRestrictedEvent(XElement wrapper, string employer)
    {
        var blocks = wrapper.Elements().Take(2).ToArray();
        var packet = blocks.Length == 1 ? blocks[0] : null;
        if (packet is null || packet.Name.LocalName != "eSocial") return false;
        var evt = packet.Elements().FirstOrDefault(item => Events.Contains(item.Name.LocalName));
        if (evt is null || !evt.Name.NamespaceName.StartsWith("http://www.esocial.gov.br/schema/evt/", StringComparison.Ordinal)) return false;
        return evt.Element(evt.Name.Namespace + "ideEvento")?.Element(evt.Name.Namespace + "tpAmb")?.Value == "2"
            && MatchesIdentification(evt.Element(evt.Name.Namespace + "ideEmpregador"), employer)
            && packet.Elements(XName.Get("Signature", "http://www.w3.org/2000/09/xmldsig#")).Count() == 1;
    }

    public static XElement Read(string input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > 1_500_000) throw new EsaFormatException("Use um XML de até 1,5 MB.");
        try
        {
            using var reader = XmlReader.Create(new StringReader(input), new XmlReaderSettings
            { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1_500_000 });
            return XElement.Load(reader, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException) { throw new EsaFormatException("XML de lote inválido."); }
    }

    public static async Task<EsocialResult> SendAsync(string kind, string value, X509Certificate2 certificate, CancellationToken ct, string? eventId = null)
    {
        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        handler.ClientCertificates.Add(certificate);
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
        var query = kind == "esocial.consulta";
        var method = query ? "ConsultarLoteEventos" : "EnviarLoteEventos";
        var parameter = query ? "consulta" : "loteEventos";
        XNamespace contract = Contract + (query ? "consulta/retornoProcessamento/v1_1_0" : "v1_1_0");
        XNamespace ns = QuerySchema;
        var payload = query ? new XElement(ns + "eSocial",
            new XElement(ns + "consultaLoteEventos", new XElement(ns + "protocoloEnvio", value))) : Read(value);
        var envelope = new XElement(Soap + "Envelope", new XAttribute(XNamespace.Xmlns + "soap", Soap),
            new XElement(Soap + "Body", new XElement(contract + method, new XElement(contract + parameter, payload))));
        var route = query ? "consultarloteeventos/WsConsultarLoteEventos.svc" : "enviarloteeventos/WsEnviarLoteEventos.svc";
        using var request = new HttpRequestMessage(HttpMethod.Post, Host + route)
            { Content = new StringContent(envelope.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "text/xml") };
        request.Headers.Add("SOAPAction", "\"" + contract + "/Servico" + method + "/" + method + "\"");
        using var response = await client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return Result(await response.Content.ReadAsStringAsync(ct), eventId);
    }

    public static EsocialResult Result(string input, string? eventId = null)
    {
        var response = Read(input);
        var status = response.Descendants().FirstOrDefault(item => item.Name.LocalName == "status");
        string Value(string key) => status?.Elements().FirstOrDefault(item => item.Name.LocalName == key)?.Value ?? "";
        var code = Value("cdResposta");
        if (code.Length == 0) throw new InvalidOperationException("Resposta eSocial sem código.");
        var protocol = response.Descendants().FirstOrDefault(item => item.Name.LocalName == "protocoloEnvio")?.Value;
        var item = eventId is null ? null : response.Descendants().SingleOrDefault(node => node.Name.LocalName == "evento"
            && node.Attribute("Id")?.Value == eventId && node.Parent?.Name.LocalName == "retornoEventos");
        var returned = item?.Descendants().SingleOrDefault(node => node.Name.LocalName == "retornoEvento" && node.Elements().Any(child => child.Name.LocalName == "processamento"));
        var processing = returned?.Elements().SingleOrDefault(node => node.Name.LocalName == "processamento");
        static string? Field(XElement? node, string name) => node?.Elements().SingleOrDefault(field => field.Name.LocalName == name)?.Value;
        var eventCode = Field(processing, "cdResposta");
        var receipt = Field(returned?.Elements().SingleOrDefault(node => node.Name.LocalName == "recibo"), "nrRecibo");
        static string[] Occurrences(XElement? parent) => parent?.Descendants().Where(node => node.Name.LocalName == "ocorrencia")
            .Select(node => string.Join(" · ", new[] { Field(node, "codigo"), Field(node, "descricao") }.Where(value => !string.IsNullOrWhiteSpace(value))))
            .Where(value => value.Length > 0).Take(30).Select(value => value.Length <= 500 ? value : value[..500]).ToArray() ?? [];
        var occurrenceSummary = eventCode is not null && eventId is not null ? new EsocialEventOutcome(eventId, eventCode, receipt, Occurrences(processing)) : null;
        return new EsocialResult(protocol, code, code switch
        {
            "201" or "202" => "Retorno recebido. Consulte também os eventos individuais no eSocial.",
            "101" => "Lote aguardando processamento.",
            _ => "Retorno recebido. Revise o código com o responsável pelo eSocial."
        }, occurrenceSummary, Occurrences(status));
    }
}

public sealed class EsaFormatException(string message) : Exception(message);
