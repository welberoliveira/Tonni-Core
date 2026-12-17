using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record EsocialValidatedEvent(string Id, XElement Packet);

public sealed class SstEsocialEventXml(string? directory)
{
    private const string EventNamespace = "http://www.esocial.gov.br/schema/evt/";
    private static readonly XNamespace SignatureNamespace = SignedXml.XmlDsigNamespaceUrl;

    public EsocialValidatedEvent Validate(string xml, SstEsocialEvent record, EsocialSource source, string workerDocument,
        string previousReceipt, SstEsocialProfile profile)
    {
        var (id, packet, name) = ReadEvent(xml, record, source, workerDocument, previousReceipt, profile, signed: true);
        ValidateSchema(packet, name);
        ValidateSignature(xml, id);
        return new(id, packet);
    }

    public string ValidateUnsigned(string xml, SstEsocialEvent record, EsocialSource source, string workerDocument,
        string previousReceipt, SstEsocialProfile profile) => ReadEvent(xml, record, source, workerDocument, previousReceipt, profile, signed: false).Id;

    internal static string Sign(string xml, X509Certificate2 certificate)
    {
        using var key = certificate.GetRSAPrivateKey();
        if (key is null || key.KeySize < 2048 || certificate.Extensions.OfType<X509BasicConstraintsExtension>().Any(item => item.CertificateAuthority)
            || certificate.Extensions.OfType<X509KeyUsageExtension>().Any(item => (item.KeyUsages & X509KeyUsageFlags.DigitalSignature) == 0))
            throw new InvalidData("O certificado do perfil precisa permitir assinatura digital com chave privada RSA de pelo menos 2048 bits.");
        var document = ReadDocument(xml);
        if (document.FirstChild is XmlDeclaration declaration) declaration.Encoding = "utf-8";
        var signer = new SignedXml(document) { SigningKey = key, KeyInfo = new KeyInfo() };
        signer.SignedInfo!.CanonicalizationMethod = SignedXml.XmlDsigC14NTransformUrl;
        signer.SignedInfo.SignatureMethod = SignedXml.XmlDsigRSASHA256Url;
        var reference = new Reference("") { DigestMethod = SignedXml.XmlDsigSHA256Url };
        reference.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        reference.AddTransform(new XmlDsigC14NTransform());
        signer.AddReference(reference);
        signer.KeyInfo.AddClause(new KeyInfoX509Data(certificate));
        signer.ComputeSignature();
        document.DocumentElement!.AppendChild(document.ImportNode(signer.GetXml(), true));
        return document.OuterXml;
    }

    private static (string Id, XElement Packet, string Name) ReadEvent(string xml, SstEsocialEvent record, EsocialSource source,
        string workerDocument, string previousReceipt, SstEsocialProfile profile, bool signed)
    {
        var name = record.Kind switch
        {
            SstEsocialSources.Accident => "evtCAT",
            SstEsocialSources.Medical => "evtMonit",
            SstEsocialSources.Absence => "evtAfastTemp",
            SstEsocialSources.Exposure => "evtExpRisco",
            _ => throw new MissingRecord()
        };
        if (string.IsNullOrWhiteSpace(xml) || System.Text.Encoding.UTF8.GetByteCount(xml) > 500_000)
            throw new InvalidData("Selecione um evento XML de até 500 kB.");
        XElement packet;
        try { packet = Esocial.Read(xml); }
        catch (EsaFormatException error) { throw new InvalidData(error.Message); }
        var ns = packet.Name.Namespace;
        var evt = packet.Element(ns + name);
        if (packet.Name.LocalName != "eSocial" || !ns.NamespaceName.StartsWith(EventNamespace + name + "/", StringComparison.Ordinal)
            || evt is null || packet.Elements().Count() != (signed ? 2 : 1)
            || packet.Descendants(SignatureNamespace + "Signature").Count() != (signed ? 1 : 0)
            || signed && packet.Element(SignatureNamespace + "Signature") is null)
            throw new InvalidData(signed ? "O arquivo deve conter somente um evento assinado do tipo selecionado."
                : "O arquivo deve conter somente um evento sem assinatura do tipo selecionado.");

        var id = evt.Attribute("Id")?.Value ?? "";
        if (id.Length != 36 || !id.StartsWith("ID", StringComparison.Ordinal) || id[2..].Any(ch => !char.IsAsciiLetterOrDigit(ch)))
            throw new InvalidData("O identificador do evento no XML é inválido.");
        var employer = evt.Element(ns + "ideEmpregador");
        if (employer?.Element(ns + "nrInsc")?.Value != profile.Registration
            || employer.Element(ns + "tpInsc")?.Value != (profile.Registration.Length == 11 ? "2" : "1"))
            throw new InvalidData("O empregador do arquivo diverge do perfil configurado.");
        var identity = evt.Element(ns + "ideEvento");
        if (identity?.Element(ns + "tpAmb")?.Value != (record.Environment == IntegrationCatalog.Testing ? "2" : "1"))
            throw new InvalidData("O ambiente do XML diverge da revisão.");
        var rectification = previousReceipt.Length > 0;
        if (identity!.Element(ns + "indRetif")?.Value != (rectification ? "2" : "1")
            || (identity.Element(ns + "nrRecibo")?.Value ?? "") != previousReceipt)
            throw new InvalidData("Confira se o XML é original ou retificador e se informa o recibo vinculado a esta revisão.");
        var worker = evt.Element(ns + "ideVinculo");
        if (worker?.Element(ns + "cpfTrab")?.Value != workerDocument || worker.Element(ns + "matricula")?.Value != source.Registration)
            throw new InvalidData("O CPF ou a matrícula no XML diverge da identificação conferida para o trabalhador.");
        var absence = evt.Element(ns + "infoAfastamento");
        var standaloneEnd = record.AbsenceStartId.HasValue;
        if (standaloneEnd && (source.AbsenceEnding is null || absence?.Element(ns + "iniAfastamento") is not null))
            throw new InvalidData("O XML do término separado deve conter somente o grupo de término do afastamento.");
        var date = record.Kind switch
        {
            SstEsocialSources.Accident => evt.Element(ns + "cat")?.Element(ns + "dtAcid"),
            SstEsocialSources.Medical => evt.Element(ns + "exMedOcup")?.Element(ns + "aso")?.Element(ns + "dtAso"),
            SstEsocialSources.Absence => standaloneEnd ? absence?.Element(ns + "fimAfastamento")?.Element(ns + "dtTermAfast")
                : absence?.Element(ns + "iniAfastamento")?.Element(ns + "dtIniAfast"),
            _ => evt.Element(ns + "infoExpRisco")?.Element(ns + "dtIniCondicao")
        };
        if (date?.Value != (source.AbsenceEnding?.Day ?? source.EventDay).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            throw new InvalidData("A data do evento no XML diverge da data da fonte selecionada.");
        if (record.Kind == SstEsocialSources.Accident && source.AccidentType is { } type
            && evt.Element(ns + "cat")?.Element(ns + "tpAcid")?.Value != SstAccidents.AccidentTypes.GetValueOrDefault(type))
            throw new InvalidData("O tipo de acidente do XML diverge da ocorrência selecionada.");
        if (record.Kind == SstEsocialSources.Absence && !standaloneEnd)
        {
            if (absence?.Element(ns + "iniAfastamento")?.Element(ns + "codMotAfast")?.Value != "01")
                throw new InvalidData("Use o motivo 01 para o afastamento vinculado a acidente ou doença do trabalho.");
            if (absence.Element(ns + "fimAfastamento") is { } ending
                && ending.Element(ns + "dtTermAfast")?.Value != source.AbsenceThrough?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                throw new InvalidData("A data de término do XML diverge do afastamento registrado.");
        }

        return (id, packet, name);
    }

    private void ValidateSchema(XElement packet, string name)
    {
        if (string.IsNullOrWhiteSpace(directory)) throw new ExternalUnavailable("Configure a pasta do pacote oficial de XSD dos eventos no servidor.");
        var schemas = new XmlSchemaSet { XmlResolver = null };
        try
        {
            var eventSchema = ReadSchema(name + ".xsd");
            foreach (var item in eventSchema.Includes.OfType<XmlSchemaExternal>())
            {
                if (item.SchemaLocation is not ("tipos.xsd" or "xmldsig-core-schema.xsd"))
                    throw new XmlSchemaException();
                item.Schema = ReadSchema(item.SchemaLocation);
            }
            schemas.Add(eventSchema);
            schemas.Compile();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException or XmlSchemaException)
        { throw new ExternalUnavailable("O pacote de XSD de eventos não pôde ser carregado no servidor."); }
        if (!schemas.Contains(packet.Name.NamespaceName)) throw new InvalidData("O leiaute desse XML diverge da versão oficial configurada.");
        try { new XDocument(new XElement(packet)).Validate(schemas, null); }
        catch (XmlSchemaValidationException) { throw new InvalidData("O XML não atende ao leiaute XSD configurado para este evento."); }
    }

    private XmlSchema ReadSchema(string name)
    {
        using var reader = XmlReader.Create(Path.Combine(directory!, name), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XmlSchema.Read(reader, null) ?? throw new XmlSchemaException();
    }

    private static void ValidateSignature(string xml, string id)
    {
        try
        {
            var document = ReadDocument(xml);
            var signature = document.DocumentElement!.ChildNodes.OfType<XmlElement>()
                .Single(element => element.LocalName == "Signature" && element.NamespaceURI == SignatureNamespace.NamespaceName);
            var signer = new SignedXml(document);
            signer.LoadXml(signature);
            if (signer.SignedInfo is not { References.Count: 1, SignatureMethod: SignedXml.XmlDsigRSASHA256Url,
                    CanonicalizationMethod: SignedXml.XmlDsigC14NTransformUrl } signed
                || signed.References[0] is not Reference reference || reference.Uri is not "" && reference.Uri != "#" + id
                || reference.DigestMethod != SignedXml.XmlDsigSHA256Url || reference.TransformChain.Count != 2
                || reference.TransformChain[0].Algorithm != SignedXml.XmlDsigEnvelopedSignatureTransformUrl
                || reference.TransformChain[1].Algorithm != SignedXml.XmlDsigC14NTransformUrl
                || signer.KeyInfo is not { Count: 1 } || signer.KeyInfo.OfType<KeyInfoX509Data>().SingleOrDefault()?.Certificates is not { Count: 1 } certificates
                || certificates[0] is not X509Certificate2 certificate)
                throw new InvalidData("A assinatura precisa seguir o padrão XMLDSig RSA-SHA256 do eSocial.");
            using var publicKey = certificate.GetRSAPublicKey();
            if (publicKey is null || publicKey.KeySize < 2048 || DateTime.UtcNow < certificate.NotBefore.ToUniversalTime()
                || DateTime.UtcNow >= certificate.NotAfter.ToUniversalTime() || !signer.CheckSignature(certificate, verifySignatureOnly: true))
                throw new InvalidData("A assinatura do evento é inválida ou usa um certificado fora da validade.");
        }
        catch (Exception error) when (error is CryptographicException or XmlException) { throw new InvalidData("A assinatura digital do XML não pôde ser conferida."); }
    }

    private static XmlDocument ReadDocument(string xml)
    {
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null, MaxCharactersInDocument = 500_000 });
        document.Load(reader);
        return document;
    }
}
