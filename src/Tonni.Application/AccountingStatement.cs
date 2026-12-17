using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.VisualBasic.FileIO;

namespace Tonni.Application;

public sealed record AccountingStatementLine(string Date, string Direction, string Description, decimal Amount, string Identifier)
{
    public decimal Signed => Direction == "Crédito" ? Amount : -Amount;

    internal bool Conflicts(AccountingStatementLine other) =>
        Identifier.Length != 0 && other.Identifier.Length != 0
            ? string.Equals(Identifier, other.Identifier, StringComparison.OrdinalIgnoreCase)
            : Date == other.Date && Signed == other.Signed &&
                string.Equals(Description, other.Description, StringComparison.OrdinalIgnoreCase);

    internal static AccountingStatementLine From(Dictionary<string,string> data) =>
        new(data["data"],data["tipo"],data["nome"],decimal.Parse(data["valor"], CultureInfo.InvariantCulture),
            data.GetValueOrDefault("identificador") ?? "");

    public static IReadOnlyList<AccountingStatementLine> Preview(Dictionary<string,string> data) =>
        JsonSerializer.Deserialize<AccountingStatementLine[]>(data["previa"]) ?? [];

    internal static void Prepare(Dictionary<string,string> values, ExpansionUpload upload)
    {
        if (upload.Content.Length > ExpansionDirectory.UploadLimit ||
            Path.GetExtension(upload.Name).ToLowerInvariant() is not (".csv" or ".txt"))
            throw new InvalidData("Escolha um extrato CSV ou TXT de até 3 MB.");
        string source;
        try { source = new UTF8Encoding(false,true).GetString(upload.Content).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException) { throw new InvalidData("Salve o extrato usando a codificação UTF-8."); }
        using var csv = new TextFieldParser(new StringReader(source)) { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = true };
        csv.SetDelimiters(";");
        var lines = new List<AccountingStatementLine>();
        try
        {
            var header = csv.ReadFields() ?? [];
            var columns = header.Select(Plain).ToArray();
            if (columns is not (["DATA","TIPO","DESCRICAO","VALOR"] or ["DATA","TIPO","DESCRICAO","VALOR","IDENTIFICADOR"]))
                throw new InvalidData("Use o cabeçalho data;tipo;descricao;valor com identificador opcional na quinta coluna.");
            while (!csv.EndOfData)
            {
                if (lines.Count >= 500) throw new InvalidData("Importe no máximo 500 movimentos por arquivo.");
                var number = csv.LineNumber;
                var row = csv.ReadFields() ?? [];
                if (row.Length != header.Length || row.Any(cell => cell.Any(char.IsControl)) ||
                    row[2].Length is 0 or > 240 || row.Length == 5 && row[4].Length > 100 ||
                    !DateOnly.TryParseExact(row[0],["dd/MM/yyyy","yyyy-MM-dd"],CultureInfo.InvariantCulture,DateTimeStyles.None,out var date) ||
                    !decimal.TryParse(row[3].Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var amount) ||
                    amount is <= 0 or > 999_999_999_999m || amount % 0.01m != 0)
                    throw new InvalidData($"Linha {number} inválida. Confira as colunas, a data, a descrição e o valor positivo sem separador de milhares.");
                var type = Plain(row[1]) switch
                {
                    "CREDITO" or "C" => "Crédito",
                    "DEBITO" or "D" => "Débito",
                    _ => throw new InvalidData($"Use crédito ou débito na linha {number}.")
                };
                var item = new AccountingStatementLine(date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
                    type,row[2],amount,row.Length == 5 ? row[4] : "");
                if (lines.Any(item.Conflicts))
                    throw new InvalidData($"Movimento repetido na linha {number}. Informe identificadores distintos para operações iguais.");
                lines.Add(item);
            }
        }
        catch (MalformedLineException) { throw new InvalidData($"Confira as aspas no extrato, linha {csv.ErrorLineNumber}."); }
        if (lines.Count == 0) throw new InvalidData("O extrato precisa de pelo menos um movimento.");
        values["previa"] = JsonSerializer.Serialize(lines);
        values["linhas"] = lines.Count.ToString(CultureInfo.InvariantCulture);
        values["entradas"] = lines.Where(line => line.Signed > 0).Sum(line => line.Amount).ToString(CultureInfo.InvariantCulture);
        values["saidas"] = lines.Where(line => line.Signed < 0).Sum(line => line.Amount).ToString(CultureInfo.InvariantCulture);
    }

    private static string Plain(string text) => string.Concat(text.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).Trim().ToUpperInvariant();
}
