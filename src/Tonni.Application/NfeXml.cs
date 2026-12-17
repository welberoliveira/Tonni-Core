using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;

namespace Tonni.Application;

public sealed record NfeLine(string Code, decimal Quantity, decimal UnitPrice, decimal Total);
public sealed record NfeSource(FiscalIssuerView Issuer, string Recipient, DateOnly Day, decimal Shipping, decimal Discount,
    decimal Total, IReadOnlyList<NfeLine> Lines);
public sealed record NfeDocument(string Key, string Digest, XElement Xml);
internal sealed record NfeIssuedMetadata(string? Series, string? Number, string? Operation, DateTimeOffset? IssuedAt);

public static class NfeXml
{
    public const int Limit = 500 * 1024;
    internal const string Namespace = "http://www.portalfiscal.inf.br/nfe";
    internal static readonly XNamespace Ns = Namespace;
    private static readonly XmlReaderSettings Reader = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
        MaxCharactersInDocument = Limit * 2 };

    public static NfeDocument Validate(byte[] xml, NfeSource expected, string stateRegistration, string signerFingerprint, string schemaPath)
    {
        if (xml.Length is < 1 or > Limit) throw new InvalidData("Selecione o XML da NF-e assinada, com até 500 kB.");
        try
        {
            var root = Read(xml);
            ValidateSchema(root, schemaPath);
            var invoices = root.Elements(Ns + "infNFe").Take(2).ToArray();
            if (root.Name != Ns + "NFe" || invoices is not [var invoice] || (string?)invoice.Attribute("versao") != "4.00")
                throw new InvalidData("Selecione uma única NF-e assinada no leiaute 4.00.");

            var identity = invoice.Element(Ns + "ide");
            var issuer = invoice.Element(Ns + "emit");
            var address = issuer?.Element(Ns + "enderEmit");
            var cnpj = Value(issuer, "CNPJ");
            if (Value(identity, "tpAmb") != "2" || Value(identity, "mod") != "55" || Value(identity, "cUF") != "31"
                || Value(identity, "tpNF") != "1" || Value(identity, "finNFe") != "1" || Value(identity, "tpEmis") != "1"
                || Value(address, "UF") != "MG" || Value(address, "cMun") != expected.Issuer.Municipality
                || cnpj != expected.Issuer.Cnpj || Value(issuer, "IE") != stateRegistration)
                throw new InvalidData("Confira o emitente de Minas Gerais, a inscrição estadual e a emissão normal de saída em Homologação.");
            var recipient = invoice.Element(Ns + "dest");
            if (expected.Recipient != (Value(recipient, "CNPJ") ?? Value(recipient, "CPF")))
                throw new InvalidData("O CPF ou CNPJ do destinatário precisa corresponder à origem do documento.");
            if (!DateTimeOffset.TryParse(Value(identity, "dhEmi"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var issued)
                || DateOnly.FromDateTime(issued.DateTime) < expected.Day)
                throw new InvalidData("A emissão deve ser na data da operação ou depois dela.");

            var key = (string?)invoice.Attribute("Id") is string id && id.StartsWith("NFe", StringComparison.Ordinal) ? id[3..] : "";
            var prefix = $"31{issued.ToString("yyMM", CultureInfo.InvariantCulture)}{cnpj}55{Value(identity, "serie")?.PadLeft(3, '0')}" +
                $"{Value(identity, "nNF")?.PadLeft(9, '0')}1{Value(identity, "cNF")}{Value(identity, "cDV")}";
            if (!ValidKey(key) || key != prefix) throw new InvalidData("A chave de acesso da NF-e diverge dos dados da própria nota.");

            CheckItems(invoice, expected);
            return new(key, CheckSignature(xml, key, signerFingerprint), root);
        }
        catch (XmlSchemaException) { throw new InvalidData("O XML da NF-e não atende ao XSD de Homologação configurado."); }
        catch (XmlException) { throw new InvalidData("O XML da NF-e é inválido."); }
        catch (CryptographicException) { throw new InvalidData("A assinatura da NF-e não pôde ser conferida."); }
        catch (IOException) { throw new ExternalUnavailable("O servidor não conseguiu ler o pacote XSD da NF-e."); }
        catch (UnauthorizedAccessException) { throw new ExternalUnavailable("O serviço não tem acesso ao pacote XSD da NF-e."); }
    }

    private static void CheckItems(XElement invoice, NfeSource expected)
    {
        var products = invoice.Elements(Ns + "det").Select(line => line.Element(Ns + "prod")).ToArray();
        if (products.Any(line => Value(line, "indTot") != "1")) throw new InvalidData("Inclua todos os produtos no total da NF-e.");
        var items = products.Select(line => new NfeLine(Value(line, "cProd") ?? "", Amount(line, "qCom"), Amount(line, "vUnCom"), Amount(line, "vProd")));
        static IOrderedEnumerable<NfeLine> Sort(IEnumerable<NfeLine> lines) => lines.OrderBy(line => line.Code, StringComparer.Ordinal)
            .ThenBy(line => line.Quantity).ThenBy(line => line.UnitPrice).ThenBy(line => line.Total);
        if (!Sort(items).SequenceEqual(Sort(expected.Lines)))
            throw new InvalidData("Os códigos, as quantidades e os preços dos produtos precisam corresponder à operação registrada.");

        var total = invoice.Element(Ns + "total")?.Element(Ns + "ICMSTot");
        if (Amount(total, "vProd") != expected.Lines.Sum(line => line.Total) || Amount(total, "vNF") != expected.Total
            || Amount(total, "vDesc") != expected.Discount || Amount(total, "vFrete") != expected.Shipping
            || products.Sum(line => Amount(line, "vDesc", optional: true)) != expected.Discount
            || products.Sum(line => Amount(line, "vFrete", optional: true)) != expected.Shipping)
            throw new InvalidData("O valor dos produtos, o frete, o desconto e o total da NF-e precisam conferir com a prévia.");
    }

    private static string CheckSignature(byte[] bytes, string key, string fingerprint) =>
        CheckSignature(bytes, key, fingerprint, DateTime.UtcNow, processed: false);

    internal static string CheckInboundSignature(byte[] bytes, string key, DateTime issuedAt) =>
        CheckSignature(bytes, key, null, issuedAt, processed: true);

    private static string CheckSignature(byte[] bytes, string key, string? fingerprint, DateTime signedAt, bool processed)
    {
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        using var reader = XmlReader.Create(new MemoryStream(bytes, writable: false), Reader);
        document.Load(reader);
        var envelope = processed ? document.DocumentElement?["NFe", Namespace] : document.DocumentElement;
        var invoice = envelope?["infNFe", Namespace];
        var signatures = document.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl);
        if (invoice is null || signatures.Count != 1 || signatures[0] is not XmlElement node || node.ParentNode != envelope)
            throw new InvalidData("A NF-e precisa conter uma assinatura digital do emitente.");
        var signed = new SignedXml(document);
        signed.LoadXml(node);
        if (signed.SignedInfo is not { References.Count: 1, SignatureMethod: SignedXml.XmlDsigRSASHA1Url,
                CanonicalizationMethod: SignedXml.XmlDsigC14NTransformUrl } info
            || info.References[0] is not Reference reference || reference.Uri != "#NFe" + key
            || signed.GetIdElement(document, "NFe" + key) != invoice
            || reference.DigestMethod != SignedXml.XmlDsigSHA1Url || reference.TransformChain.Count != 2
            || reference.TransformChain[0].Algorithm != SignedXml.XmlDsigEnvelopedSignatureTransformUrl
            || reference.TransformChain[1].Algorithm != SignedXml.XmlDsigC14NTransformUrl
            || signed.KeyInfo is not { Count: 1 } || signed.KeyInfo.OfType<KeyInfoX509Data>().SingleOrDefault()?.Certificates is not { Count: 1 } certificates
            || certificates[0] is not X509Certificate2 certificate)
            throw new InvalidData("A assinatura não segue o padrão XMLDSig da NF-e.");
        using (certificate)
        {
            if (signedAt < certificate.NotBefore.ToUniversalTime() || signedAt >= certificate.NotAfter.ToUniversalTime()
                || fingerprint is not null && !string.Equals(fingerprint, certificate.GetCertHashString(HashAlgorithmName.SHA256), StringComparison.OrdinalIgnoreCase)
                || !signed.CheckSignature(certificate, verifySignatureOnly: true))
                throw new InvalidData(processed ? "A assinatura do XML precisa estar íntegra e o certificado válido na data de emissão."
                    : "A assinatura precisa estar íntegra e usar o certificado vigente configurado para esta filial.");
        }
        return Convert.ToBase64String(reference.DigestValue!);
    }

    internal static NfeIssuedMetadata? ReadIssuedMetadata(byte[] bytes, string key)
    {
        if (!ValidKey(key) || bytes.Length is 0 or > Limit * 2) return null;
        try
        {
            var root = Read(bytes);
            if (root.Name != Ns + "nfeProc") return null;
            var invoice = root.Element(Ns + "NFe")?.Element(Ns + "infNFe");
            var protocol = root.Element(Ns + "protNFe")?.Element(Ns + "infProt");
            var identity = invoice?.Element(Ns + "ide");
            if ((string?)invoice?.Attribute("Id") != "NFe" + key || Value(protocol, "chNFe") != key
                || Value(protocol, "tpAmb") != "2" || Value(identity, "tpAmb") != "2") return null;

            var series = Value(identity, "serie");
            var number = Value(identity, "nNF");
            var operation = Value(identity, "natOp");
            if (series is not { Length: >= 1 and <= 3 } || series.PadLeft(3, '0') != key.Substring(22, 3)) series = null;
            if (number is not { Length: >= 1 and <= 9 } || number.PadLeft(9, '0') != key.Substring(25, 9)) number = null;
            var instant = Value(identity, "dhEmi");
            DateTimeOffset? issued = null;
            if (instant is not null && DateTimeOffset.TryParseExact(instant,
                ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"], CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var timestamp)
                && (instant.EndsWith('Z') || instant.Length >= 6 && instant[^6] is '+' or '-'))
                issued = timestamp.ToUniversalTime();
            return new(series, number, operation is { Length: > 0 and <= 60 } ? operation : null, issued);
        }
        catch (XmlException) { return null; }
    }

    internal static bool ValidKey(string? key)
    {
        if (key is not { Length: 44 } || !key.All(char.IsAsciiDigit)) return false;
        var sum = 0;
        for (var index = 42; index >= 0; index--) sum += (key[index] - '0') * ((42 - index) % 8 + 2);
        var digit = 11 - sum % 11;
        return key[43] - '0' == (digit > 9 ? 0 : digit);
    }

    internal static XElement Read(byte[] bytes)
    {
        using var reader = XmlReader.Create(new MemoryStream(bytes, writable: false), Reader);
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace).Root ?? throw new XmlException();
    }

    internal static void ValidateSchema(XElement root, string path)
    {
        var schemas = new XmlSchemaSet { XmlResolver = new FiscalSchemaResolver(Path.GetDirectoryName(Path.GetFullPath(path))!) };
        schemas.Add(Namespace, path);
        new XDocument(new XElement(root)).Validate(schemas, null);
    }

    internal static string? Value(XElement? element, string tag) => (string?)element?.Element(Ns + tag);

    private static decimal Amount(XElement? element, string tag, bool optional = false) =>
        decimal.TryParse(Value(element, tag) ?? (optional ? "0" : ""), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? value : throw new InvalidData("Confira os valores dos itens e dos totais da NF-e.");
}
