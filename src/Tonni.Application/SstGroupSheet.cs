using System.Globalization;

namespace Tonni.Application;

public sealed record SstGroupSheetTab(string Name, IReadOnlyList<string> Columns);
public sealed record SstGroupImportLine(string Sheet, int Line, string Group, string Item, string? Error);

public static class SstGroupSheet
{
    public const int MaxRows = 200;
    public const int MaxSites = 5;
    public const int MaxBytes = 2 * 1024 * 1024;
    public static IReadOnlyList<SstGroupSheetTab> Tabs { get; } =
    [
        new("GHE e Funções", ["GHE", "Setor", "Função"]),
        new("GHE e Ambientes", ["GHE", "Ambiente"]),
        new("Riscos e Medidas de Controle", ["GHE", "Perigo", "Categoria", "Código de referência", "Exposição",
            "Probabilidade", "Gravidade", "Tipo de controle", "Medida de controle", "CA do EPI"])
    ];

    internal sealed record Role(string Sector, string Name, int Line);
    internal sealed record Risk(string Name, string Category, string Reference, string Exposure, byte? Probability, byte? Severity, string Control, int Line)
    {
        public string ExposureText => Reference.Length == 0 ? Exposure
            : "Referência " + Reference + (Exposure.Length == 0 ? "" : " · " + Exposure);
    }
    internal sealed record Group(string Name, string Environment, string? AdditionalEnvironments, Role[] Roles, Risk[] Risks);
    internal sealed record Workbook(Group[] Groups, IReadOnlyList<SstGroupImportLine> Lines);
    private sealed record Row(SstGroupSheetTab Tab, string Group, string[] Values, int Line);

    internal static async Task<Workbook> ReadAsync(Upload upload, CancellationToken ct)
    {
        var workbook = await ImportSheet.ReadTabsAsync(upload, Tabs.Select(tab => tab.Name).ToArray(), MaxRows, MaxBytes, ct);
        var lines = new List<SstGroupImportLine>();
        var roles = Rows(Tabs[0], workbook[Tabs[0].Name].Rows, lines).ToArray();
        var environments = Rows(Tabs[1], workbook[Tabs[1].Name].Rows, lines).ToLookup(row => ImportSheet.Key(row.Group));
        var risks = Rows(Tabs[2], workbook[Tabs[2].Name].Rows, lines).ToLookup(row => ImportSheet.Key(row.Group));
        if (lines.Count > MaxRows) throw new InvalidData($"Use até {MaxRows} linhas de dados no total.");
        if (roles.Length == 0) throw new InvalidData("Informe pelo menos um GHE com setor e função na primeira aba.");
        var groups = roles.ToLookup(row => ImportSheet.Key(row.Group));
        foreach (var row in environments.SelectMany(group => group).Where(row => !groups.Contains(ImportSheet.Key(row.Group))))
            Reject(lines, Tabs[1], row, "Informe o GHE também na aba GHE e Funções.");
        foreach (var row in risks.SelectMany(group => group).Where(row => !groups.Contains(ImportSheet.Key(row.Group))))
            Reject(lines, Tabs[2], row, "Informe o GHE também na aba GHE e Funções.");

        var result = new List<Group>();
        foreach (var groupedRoles in groups)
        {
            var groupRoles = new List<Role>();
            var roleKeys = new HashSet<(string, string)>();
            foreach (var row in groupedRoles)
            {
                try
                {
                    var sector = Field(row, 1, 120);
                    var name = Field(row, 2, 120);
                    if (!roleKeys.Add((ImportSheet.Key(sector), ImportSheet.Key(name)))) throw new InvalidData("Função repetida no GHE.");
                    groupRoles.Add(new(sector, name, row.Line));
                }
                catch (InvalidData error) { Reject(lines, Tabs[0], row, error.Message); }
            }
            var nameOfGroup = groupedRoles.First().Group;
            var groupEnvironments = environments[groupedRoles.Key].ToArray();
            string primary = "";
            string? additional = null;
            try
            {
                if (groupEnvironments.Length == 0) throw new InvalidData("Informe ao menos um ambiente na aba GHE e Ambientes.");
                var names = groupEnvironments.Select(row => Field(row, 1, 150)).ToArray();
                primary = names[0];
                additional = SstStructure.FormatGroupEnvironments(primary, names.Skip(1));
            }
            catch (InvalidData error)
            {
                if (groupEnvironments.Length == 0) Reject(lines, Tabs[0], groupedRoles.First(), error.Message);
                else Reject(lines, Tabs[1], groupEnvironments[0], error.Message);
            }
            var groupRisks = ReadRisks(risks[groupedRoles.Key], lines);
            if (groupRoles.Count > 100) Reject(lines, Tabs[0], groupedRoles.First(), "Use até 100 funções por GHE.");
            result.Add(new(nameOfGroup, primary, additional, groupRoles.ToArray(), groupRisks));
        }
        return new(result.ToArray(), lines);
    }

    private static IEnumerable<Row> Rows(SstGroupSheetTab tab, IReadOnlyList<ImportSheet.Row> sheet, List<SstGroupImportLine> lines)
    {
        if (sheet.Count == 0 || !tab.Columns.Select((name, index) =>
            sheet[0].Cells.TryGetValue(index, out var cell) && !cell.Formula && ImportSheet.Key(cell.Value) == ImportSheet.Key(name)).All(match => match)
            || sheet[0].Cells.Any(cell => cell.Key >= tab.Columns.Count && (cell.Value.Formula || !string.IsNullOrWhiteSpace(cell.Value.Value))))
            throw new InvalidData($"Mantenha os títulos e a ordem das colunas do modelo na aba “{tab.Name}”.");
        foreach (var row in sheet.Skip(1))
        {
            var values = Enumerable.Range(0, tab.Columns.Count).Select(index => row.Cells.GetValueOrDefault(index)?.Value.Trim() ?? "").ToArray();
            var item = string.Join(" · ", values.Skip(1).Take(tab == Tabs[0] ? 2 : 1));
            string? error = null;
            if (row.Cells.Values.Any(cell => cell.Formula)) error = "Substitua fórmulas e células com erro pelos valores.";
            else if (row.Cells.Any(cell => cell.Key >= tab.Columns.Count && !string.IsNullOrWhiteSpace(cell.Value.Value)))
                error = "Mantenha os dados nas colunas do modelo.";
            else if (values[0].Length is 0 or > 150 || values[0].Contains('\n') || values[0].Contains('\r'))
                error = "Informe o nome do GHE em uma linha, com até 150 caracteres.";
            lines.Add(new(tab.Name, row.Line, Short(values[0]), Short(item), error));
            if (error is null) yield return new(tab, values[0], values, row.Line);
        }
    }

    private static string Short(string text) => text.Length > 200 ? text[..200] : text;

    private static Risk[] ReadRisks(IEnumerable<Row> rows, List<SstGroupImportLine> lines)
    {
        var tab = Tabs[2];
        var result = new Dictionary<(string Name, string Category), Risk>();
        foreach (var row in rows)
        {
            try
            {
                var name = Field(row, 1, 150);
                var category = SstPrevention.Categories.SingleOrDefault(value => ImportSheet.Key(value) == ImportSheet.Key(row.Values[2]))
                    ?? throw new InvalidData("Selecione uma categoria de risco do Tonni.");
                var reference = Field(row, 3, 60, required: false);
                var exposure = Field(row, 4, 1000, required: false);
                var probability = Score(row.Values[5]);
                var severity = Score(row.Values[6]);
                if (probability.HasValue != severity.HasValue)
                    throw new InvalidData("Informe probabilidade e gravidade juntas ou deixe as duas em branco.");
                var risk = new Risk(name, category, reference, exposure, probability, severity, Control(row), row.Line);
                CompanyService.Text(risk.ExposureText, "Referência e exposição", 1000, required: false);
                var key = (ImportSheet.Key(name), category);
                if (result.TryGetValue(key, out var first))
                {
                    if (first.Reference != reference || first.Exposure != exposure || first.Probability != probability || first.Severity != severity)
                        throw new InvalidData($"Use os mesmos dados do perigo da linha {first.Line} ao acrescentar outra medida.");
                    if (risk.Control.Length == 0 || first.Control.Split('\n').Contains(risk.Control, StringComparer.Ordinal))
                        throw new InvalidData($"Perigo ou medida de controle repetido. Confira a linha {first.Line}.");
                    var combined = first.Control.Length == 0 ? risk.Control : first.Control + "\n" + risk.Control;
                    result[key] = first with { Control = CompanyService.Text(combined, "Medidas do perigo", 1500) };
                }
                else result.Add(key, risk);
            }
            catch (InvalidData error) { Reject(lines, tab, row, error.Message); }
        }
        return result.Values.ToArray();
    }

    private static string Control(Row row)
    {
        var type = ImportSheet.Key(row.Values[7]);
        var description = Field(row, 8, 1400, required: false);
        var ca = Field(row, 9, 30, required: false);
        if (type.Length == 0 && description.Length == 0 && ca.Length == 0) return "";
        if (type is not ("EPI" or "EPC" or "OUTROS") || description.Length == 0
            || (type == "EPI" ? ca.Length == 0 || !ca.All(char.IsAsciiDigit) : ca.Length > 0))
            throw new InvalidData("Escolha EPI, EPC ou Outros e descreva a medida. Para EPI, informe o CA numérico.");
        if (description.Contains('\r') || description.Contains('\n'))
            throw new InvalidData("Informe uma medida de controle por linha da planilha.");
        return type == "EPI" ? $"EPI · CA {ca} · {description}" : $"{type} · {description}";
    }

    private static byte? Score(string value) => value.Length == 0 ? null
        : byte.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var score) && score is >= 1 and <= 3 ? score
        : throw new InvalidData("Use 1, 2 ou 3 para probabilidade e gravidade.");

    private static string Field(Row row, int index, int max, bool required = true) =>
        CompanyService.Text(row.Values[index], row.Tab.Columns[index], max, required);

    private static void Reject(List<SstGroupImportLine> lines, SstGroupSheetTab tab, Row row, string error)
    {
        var index = lines.FindIndex(line => line.Sheet == tab.Name && line.Line == row.Line);
        var line = lines[index];
        lines[index] = line with { Error = line.Error is null ? error : line.Error + " " + error };
    }
}
