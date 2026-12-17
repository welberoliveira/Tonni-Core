namespace Tonni.Application;

internal sealed record SstSheetWorker(int Line, string Code, string Name, string Sector, string Role, DateOnly? Admission, string Employment, string? Error);

internal static class SstWorkerSheet
{
    public const int MaxRows = 200;
    public const int MaxBytes = 2 * 1024 * 1024;
    public const string Template = "Matrícula;Nome;Setor;Função;Data de admissão;Vínculo\r\n";
    private static readonly string[] Headers = ["MATRICULA", "NOME", "SETOR", "FUNCAO", "DATA DE ADMISSAO", "VINCULO"];
    public static async Task<IReadOnlyList<SstSheetWorker>> ReadAsync(Upload upload, CancellationToken ct)
    {
        var sheet = await ImportSheet.ReadAsync(upload, MaxRows, MaxBytes, ct);
        return MapRows(sheet.Rows, sheet.Date1904);
    }

    private static IReadOnlyList<SstSheetWorker> MapRows(IEnumerable<ImportSheet.Row> rows, bool date1904)
    {
        using var enumeration = rows.GetEnumerator();
        if (!enumeration.MoveNext()) throw new InvalidData("A planilha está vazia. Baixe o modelo para incluir o cabeçalho.");
        var header = enumeration.Current;
        var index = header.Cells.Where(item => Headers.Contains(Key(item.Value.Value)))
            .ToLookup(item => Key(item.Value.Value), item => item.Key);
        if (header.Error is not null || index.Any(group => group.Count() != 1) || Headers.Where(key => key != "DATA DE ADMISSAO").Any(key => !index.Contains(key)))
            throw new InvalidData("Confira o cabeçalho com Matrícula, Nome, Setor, Função e Vínculo. Data de admissão é opcional.");
        var columns = Headers.Select(name => index[name].SingleOrDefault(-1)).ToArray();
        var result = new List<SstSheetWorker>();
        while (enumeration.MoveNext())
        {
            var row = enumeration.Current;
            if (row.Error is null && row.Cells.Values.All(cell => !cell.Formula && string.IsNullOrWhiteSpace(cell.Value))) continue;
            if (result.Count >= MaxRows) throw new InvalidData($"Separe a planilha em arquivos de até {MaxRows} trabalhadores.");
            var fields = columns.Select(position => row.Cells.GetValueOrDefault(position) ?? new ImportSheet.Cell()).ToArray();
            var values = fields.Select(cell => cell.Value.Trim()).ToArray();
            var error = row.Error;
            if (fields.Any(cell => cell.Formula)) error ??= "Substitua fórmulas e valores de erro por texto ou datas.";
            if (values.Any(cell => cell.Length > 150)) error ??= "Use até 150 caracteres por campo.";
            var admission = ImportSheet.Date(values[4], fields[4].Numeric, date1904);
            if (values[4].Length > 0 && admission is null) error ??= "Informe a admissão como data ou deixe em branco.";
            string Value(int position) => values[position][..Math.Min(values[position].Length, 150)];
            result.Add(new(row.Line, Value(0), Value(1), Value(2), Value(3), admission, Value(5), error));
        }
        return result.Count == 0 ? throw new InvalidData("Inclua ao menos um trabalhador abaixo do cabeçalho.") : result;
    }

    internal static string Key(string value) => ImportSheet.Key(value);
}
