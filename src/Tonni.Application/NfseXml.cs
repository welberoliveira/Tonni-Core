using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.Xml;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Tonni.Infrastructure;

namespace Tonni.Application;

public sealed record NfseInvoiceMetadata(string? Number, DateTimeOffset? IssuedAt, decimal? NetTotal);

public static class NfseXml
{
    public const int Limit = 1024 * 1024;
    private const string Namespace = "http://www.sped.fazenda.gov.br/nfse";
    private static readonly XNamespace Ns = Namespace;
    private static readonly XmlReaderSettings SafeReader = new()
    { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = Limit * 2L };

    public static string ValidateDps(byte[] bytes, FiscalSnapshot snapshot, string? schemaPath, ClimateDpsNumber? numbering = null)
    {
        if (bytes.Length is 0 or > Limit) throw new InvalidData("Selecione o XML da DPS assinada, com até 1 MB.");
        if (snapshot.ClimateService is not { } expected || snapshot.Environment != FiscalDocuments.Sandbox)
            throw new InvalidData("Selecione uma prévia de NFS-e em Homologação.");
        if (string.IsNullOrWhiteSpace(schemaPath) || !File.Exists(schemaPath))
            throw new InvalidData("Configure no servidor o XSD da DPS de Produção Restrita.");

        try
        {
            var schema = new XmlSchemaSet { XmlResolver = new FiscalSchemaResolver(Path.GetDirectoryName(Path.GetFullPath(schemaPath))!) };
            schema.Add(Namespace, schemaPath);
            schema.Compile();
            var dps = Read(bytes);
            // A cópia usada pelo XSD fica separada do DOM usado na validação da assinatura.
            dps.Validate(schema, (_, _) => throw new InvalidData("A DPS não atende ao XSD de Produção Restrita configurado."));
            var info = dps.Root?.Name == Ns + "DPS" ? dps.Root.Element(Ns + "infDPS") : null;
            if (info is null || info.Element(Ns + "subst") is not null || (string?)info.Element(Ns + "tpAmb") != "2"
                || (string?)info.Element(Ns + "tpEmit") != "1")
                throw new InvalidData("Informe uma DPS de Homologação para emissão original.");
            var id = (string?)info.Attribute("Id") ?? "";
            var issuerPrefix = $"DPS{expected.Issuer.Municipality}2{expected.Issuer.Cnpj}";
            if (id.Length != 45 || !id.StartsWith(issuerPrefix, StringComparison.Ordinal) || !id[issuerPrefix.Length..].All(char.IsAsciiDigit)
                || (string?)info.Element(Ns + "cLocEmi") != expected.Issuer.Municipality
                || (string?)info.Element(Ns + "prest")?.Element(Ns + "CNPJ") != expected.Issuer.Cnpj)
                throw new InvalidData("O identificador e o prestador da DPS precisam corresponder à filial emissora.");
            if (expected.Issuer.MunicipalRegistration.Length > 0
                && (string?)info.Element(Ns + "prest")?.Element(Ns + "IM") != expected.Issuer.MunicipalRegistration)
                throw new InvalidData("A inscrição municipal da DPS diverge do cadastro fiscal da filial.");
            if (numbering is not null)
                ValidateNumbering(info, id[issuerPrefix.Length..], numbering);

            var taker = info.Element(Ns + "toma");
            var taxId = Esocial.NormalizeDocument(snapshot.Item.ClientTaxId);
            if (taxId is null || taxId != ((string?)taker?.Element(Ns + "CNPJ") ?? (string?)taker?.Element(Ns + "CPF")))
                throw new InvalidData("A DPS precisa identificar o CPF ou CNPJ do cliente informado na prévia fiscal.");
            var service = info.Element(Ns + "serv")?.Element(Ns + "cServ");
            if (expected.Tax is { } tax)
                ValidateTax(info, service, tax);
            var values = info.Element(Ns + "valores");
            var amount = (string?)values?.Element(Ns + "vServPrest")?.Element(Ns + "vServ");
            var discounts = values?.Element(Ns + "vDescCondIncond");
            var unconditional = (string?)discounts?.Element(Ns + "vDescIncond") ?? "0";
            var conditional = (string?)discounts?.Element(Ns + "vDescCond") ?? "0";
            var expectedDiscount = snapshot.Item.Discount ?? 0;
            var competence = (snapshot.Item.Period ?? snapshot.Item.Date).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if ((string?)service?.Element(Ns + "cTribNac") != expected.Code || (string?)info.Element(Ns + "dCompet") != competence
                || !decimal.TryParse(amount, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var gross)
                || gross != snapshot.Item.Total + expectedDiscount
                || !decimal.TryParse(unconditional, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var discount) || discount != expectedDiscount
                || !decimal.TryParse(conditional, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var deferred) || deferred != 0
                || !string.Equals(((string?)service?.Element(Ns + "xDescServ"))?.ReplaceLineEndings("\n").Trim(),
                    expected.Description.ReplaceLineEndings("\n").Trim(), StringComparison.Ordinal))
                throw new InvalidData("Confira o código, a discriminação, a competência, o valor bruto e os descontos da DPS com a prévia.");
            VerifySignature(bytes, id);
            return id;
        }
        catch (XmlSchemaException) { throw new InvalidData("O XSD da DPS está indisponível ou não é válido."); }
        catch (XmlException) { throw new InvalidData("O XML da DPS é inválido."); }
        catch (CryptographicException) { throw new InvalidData("A assinatura digital da DPS não pôde ser verificada."); }
        catch (IOException) { throw new InvalidData("O servidor não conseguiu ler o XSD da DPS."); }
        catch (UnauthorizedAccessException) { throw new InvalidData("A conta de serviço não tem acesso ao XSD da DPS."); }
    }

    private static void ValidateNumbering(XElement info, string idTail, ClimateDpsNumber numbering)
    {
        if (!int.TryParse((string?)info.Element(Ns + "serie"), NumberStyles.None, CultureInfo.InvariantCulture, out var series)
            || !long.TryParse((string?)info.Element(Ns + "nDPS"), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            || series != numbering.Series || number is < 1 or > ClimateDpsNumber.MaxNumber
            || idTail != string.Create(CultureInfo.InvariantCulture, $"{series:D5}{number:D15}"))
            throw new InvalidData("A série e o número no XML devem corresponder ao identificador da DPS e à série de homologação configurada.");
        if (numbering.Next is not long next || number < next)
            throw new ConcurrentEdit("A numeração da DPS foi alcançada pelo histórico da filial. Confira o próximo número e assine a DPS atualizada.");
    }

    private static void ValidateTax(XElement info, XElement? service, NfseTaxSettings settings)
    {
        var regime = info.Element(Ns + "prest")?.Element(Ns + "regTrib");
        if (settings.Nbs is not null && settings.Nbs != (string?)service?.Element(Ns + "cNBS")
            || !MatchesTaxCode(settings.SimpleOption, regime, "opSimpNac")
            || !MatchesTaxCode(settings.SimpleAssessment, regime, "regApTribSN")
            || !MatchesTaxCode(settings.SpecialRegime, regime, "regEspTrib"))
            throw new InvalidData("O NBS e os regimes tributários da DPS precisam corresponder à prévia salva.");
    }

    private static bool MatchesTaxCode(int? code, XElement? regime, string name) =>
        code is null || code.Value.ToString(CultureInfo.InvariantCulture) == (string?)regime?.Element(Ns + name);

    private static void VerifySignature(byte[] bytes, string id)
    {
        var xml = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        using var reader = XmlReader.Create(new MemoryStream(bytes, writable: false), SafeReader);
        xml.Load(reader);
        var signatures = xml.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl);
        if (signatures.Count != 1 || signatures[0] is not XmlElement element || element.ParentNode != xml.DocumentElement)
            throw new InvalidData("A DPS precisa conter a assinatura digital do emitente.");
        var signature = new SignedXml(xml);
        signature.LoadXml(element);
        if (signature.SignedInfo is not { References.Count: 1, SignatureMethod: SignedXml.XmlDsigRSASHA256Url } info
            || info.References[0] is not Reference reference || reference.Uri != "#" + id || reference.DigestMethod != SignedXml.XmlDsigSHA256Url
            || reference.TransformChain.Count != 2 || reference.TransformChain[0].Algorithm != SignedXml.XmlDsigEnvelopedSignatureTransformUrl
            || reference.TransformChain[1].Algorithm != SignedXml.XmlDsigC14NTransformUrl || !signature.CheckSignature())
            throw new InvalidData("A assinatura da DPS não corresponde ao conteúdo informado.");
    }

    public static bool MatchesInvoice(byte[] bytes, string dpsId, string accessKey) => FindInvoice(bytes, dpsId, accessKey) is not null;

    public static NfseInvoiceMetadata? ReadInvoiceMetadata(byte[] bytes, string dpsId, string? accessKey)
    {
        if (!ValidKey(accessKey) || FindInvoice(bytes, dpsId, accessKey!) is not { } invoice) return null;

        var number = (string?)invoice.Element(Ns + "nNFSe");
        var instant = (string?)invoice.Element(Ns + "dhProc");
        var value = (string?)invoice.Element(Ns + "valores")?.Element(Ns + "vLiq");
        DateTimeOffset? issued = null;
        if (instant is not null && DateTimeOffset.TryParseExact(instant,
            ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"], CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out var timestamp)
            && (instant.EndsWith('Z') || instant.Length >= 6 && instant[^6] is '+' or '-'))
            issued = timestamp.ToUniversalTime();
        decimal? netTotal = decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
            && amount is >= 0 and < 1_000_000_000_000_000m && decimal.Round(amount, 2) == amount ? amount : null;
        return new(number is { Length: >= 1 and <= 13 } && number.All(char.IsAsciiDigit) ? number : null, issued, netTotal);
    }

    private static XElement? FindInvoice(byte[] bytes, string dpsId, string accessKey)
    {
        if (bytes.Length is 0 or > Limit) return null;
        try
        {
            var root = Read(bytes).Root;
            var invoice = root?.Name == Ns + "NFSe" ? root.Element(Ns + "infNFSe") : null;
            var info = invoice?.Element(Ns + "DPS")?.Element(Ns + "infDPS");
            return (string?)invoice?.Attribute("Id") == "NFS" + accessKey && (string?)info?.Attribute("Id") == dpsId
                && (string?)info?.Element(Ns + "tpAmb") == "2" ? invoice : null;
        }
        catch (XmlException) { return null; }
    }

    public static bool ValidKey(string? key) => key is { Length: 50 } && Regex.IsMatch(key, "^[0-9A-Z]{50}$", RegexOptions.CultureInvariant);

    private static XDocument Read(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var reader = XmlReader.Create(stream, SafeReader);
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
    }

}
