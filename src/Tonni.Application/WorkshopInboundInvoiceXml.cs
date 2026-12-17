using System.Globalization;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;
using Tonni.Infrastructure;

namespace Tonni.Application;

public sealed record WorkshopInboundInvoiceLine(int Number, string Code, string Description, string Unit,
    decimal Quantity, decimal UnitPrice, decimal Total);

internal sealed record WorkshopInboundInvoiceDocument(string Key, string Protocol, string Environment,
    string SenderName, string SenderCnpj, string RecipientCnpj, DateOnly IssuedOn, decimal Total,
    IReadOnlyList<WorkshopInboundInvoiceLine> Items);

internal static class WorkshopInboundInvoiceXml
{
    private static readonly XNamespace Ns = NfeXml.Ns;

    internal static WorkshopInboundInvoiceDocument Read(byte[] bytes)
    {
        if (bytes.Length is < 1 or > NfeXml.Limit)
            throw new InvalidData("Selecione um arquivo XML de NF-e com até 500 kB.");
        try
        {
            var root = NfeXml.Read(bytes);
            if (root.Name != Ns + "nfeProc" || (string?)root.Attribute("versao") != "4.00")
                throw new InvalidData("Selecione um XML processado de NF-e no leiaute 4.00.");
            var signed = One(root, "NFe");
            var note = One(signed, "infNFe");
            var protocol = One(One(root, "protNFe"), "infProt");
            var identity = One(note, "ide");
            var sender = One(note, "emit");
            var recipient = One(note, "dest");
            var cnpj = Document(sender, "emitente");
            var destination = Document(recipient, "destinatário");
            var environment = Value(identity, "tpAmb");
            if ((string?)note.Attribute("versao") != "4.00" || Value(identity, "mod") != "55" || environment is not ("1" or "2"))
                throw new InvalidData("O XML deve ser de uma NF-e modelo 55, com ambiente e leiaute válidos.");
            if (!DateTimeOffset.TryParseExact(Value(identity, "dhEmi"), "yyyy-MM-dd'T'HH:mm:sszzz",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var issued) || issued.Year < 2006)
                throw new InvalidData("Confira a data de emissão da NF-e.");

            var id = (string?)note.Attribute("Id");
            var key = id?.StartsWith("NFe", StringComparison.Ordinal) == true ? id[3..] : "";
            var expected = Value(identity, "cUF") + issued.ToString("yyMM", CultureInfo.InvariantCulture) + cnpj + "55"
                + Value(identity, "serie")?.PadLeft(3, '0') + Value(identity, "nNF")?.PadLeft(9, '0')
                + Value(identity, "tpEmis") + Value(identity, "cNF") + Value(identity, "cDV");
            if (!NfeXml.ValidKey(key) || key != expected || Value(protocol, "chNFe") != key || Value(protocol, "tpAmb") != environment)
                throw new InvalidData("A chave da NF-e diverge dos dados ou do protocolo no arquivo.");
            var number = Value(protocol, "nProt");
            if (number is null || number.Length is not (15 or 17) || !number.All(char.IsAsciiDigit)
                || Value(protocol, "cStat") is not ("100" or "150"))
                throw new InvalidData("O XML deve conter o protocolo de autorização informado na NF-e.");
            var digest = NfeXml.CheckInboundSignature(bytes, key, issued.UtcDateTime);
            if (Value(protocol, "digVal") != digest)
                throw new InvalidData("O protocolo no arquivo diverge da assinatura da NF-e.");

            var lines = note.Elements(Ns + "det").Select(Line).OrderBy(row => row.Number).ToArray();
            if (lines.Length is < 1 or > 990 || lines.Select(row => row.Number).Distinct().Count() != lines.Length)
                throw new InvalidData("Confira a numeração e a quantidade de itens da NF-e.");
            var total = Amount(One(One(note, "total"), "ICMSTot"), "vNF", 2, 9_999_999_999_999m);
            return new(key, number, environment, CompanyService.Text(Value(sender, "xNome"), "Nome do emitente", 150),
                cnpj, destination, DateOnly.FromDateTime(issued.DateTime), total, lines);
        }
        catch (XmlException) { throw new InvalidData("O XML de importação é inválido."); }
        catch (CryptographicException) { throw new InvalidData("A assinatura do XML de importação não pôde ser conferida."); }
    }

    private static WorkshopInboundInvoiceLine Line(XElement node)
    {
        if (!int.TryParse((string?)node.Attribute("nItem"), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            || number is < 1 or > 990) throw new InvalidData("Confira o número do item da NF-e.");
        var product = One(node, "prod");
        return new(number, CompanyService.Text(Value(product, "cProd"), "Código do produto", 60),
            CompanyService.Text(Value(product, "xProd"), "Descrição do produto", 120),
            CompanyService.Text(Value(product, "uCom"), "Unidade comercial", 6),
            Amount(product, "qCom", 4, 9_999_999_999_999m), Amount(product, "vUnCom", 10, 9_999_999_999_999m),
            Amount(product, "vProd", 2, 9_999_999_999_999m));
    }

    private static XElement One(XElement parent, string name) => parent.Elements(Ns + name).Take(2).ToArray() is [var item]
        ? item : throw new InvalidData($"Confira o grupo {name} do XML processado.");

    private static string? Value(XElement node, string name) =>
        node.Elements(Ns + name).Take(2).ToArray() is [var item] && !item.HasElements ? item.Value : null;

    private static string Document(XElement party, string label)
    {
        var cnpj = Value(party, "CNPJ");
        return cnpj is { Length: 14 } && cnpj.All(char.IsAsciiDigit) && Esocial.NormalizeDocument(cnpj) == cnpj
            ? cnpj : throw new InvalidData($"Confira o CNPJ do {label} da NF-e.");
    }

    private static decimal Amount(XElement source, string name, int scale, decimal maximum)
    {
        if (!decimal.TryParse(Value(source, name), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            || value < 0 || value > maximum || value != decimal.Round(value, scale))
            throw new InvalidData("Confira as quantidades e valores da NF-e.");
        return value;
    }
}
