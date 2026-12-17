using System.Globalization;
using System.Text;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

internal static class SstInspectionReportFiles
{
    public const string Title = "Relatório de inspeções de SST";
    public static IReadOnlyList<(string Key, string Label)> Formats { get; } =
        [("pdf", "PDF"), ("docx", "DOCX (Word)"), ("rtf", "RTF"), ("xlsx", "XLSX (Excel)")];

    public static void CheckFormat(string? format)
    {
        if (!Formats.Any(item => item.Key == format)) throw new InvalidData("Selecione um formato de documento.");
    }

    public static SstPreventionFile Create(SstInspectionReport report, string format)
    {
        const string name = "relatorio-inspecoes-sst";
        var summary = Summary(report).ToArray();
        var details = report.Inspections.Select(item => (item.Inspection.Code, Entries(item, report.IncludeActions).ToArray())).ToArray();
        if (format == "xlsx")
        {
            var rows = summary.Select(field => Row(null, field)).Concat(details.SelectMany(record => record.Item2.Select(field => Row(record.Code, field))));
            return new(SpreadsheetExport.Write("Inspeções", ["Inspeção", "Campo", "Valor"], [14, 35, 80], rows),
                name + ".xlsx", SpreadsheetExport.ContentType);
        }
        var lines = summary.Select(Format).Concat(details.SelectMany(record =>
            new[] { "", record.Code }.Concat(record.Item2.Select(Format))));
        return format switch
        {
            "pdf" => new(PdfReport.Create(Title, lines), name + ".pdf"),
            "docx" => new(WordReport.Create(Title, lines), name + ".docx", WordReport.MediaType),
            "rtf" => new(RichText(new[] { Title, "" }.Concat(lines)), name + ".rtf", "application/rtf"),
            _ => throw new InvalidData("Selecione um formato de documento.")
        };

        static string Format((string Label, string Value) field) => $"{field.Label}: {field.Value}";
        static System.Xml.Linq.XElement Row(string? code, (string Label, string Value) field) =>
            SpreadsheetExport.Row(SpreadsheetExport.Text(code), SpreadsheetExport.Text(field.Label), SpreadsheetExport.Text(field.Value));
    }

    public static IEnumerable<(string Label, string Value)> Summary(SstInspectionReport report)
    {
        yield return ("Estabelecimento", report.Establishment);
        yield return ("Setor", report.Sector);
        yield return ("Período", $"{Day(report.From)} a {Day(report.To)}");
        if (report.Kind is not null) yield return ("Tipo de inspeção", report.Kind);
        yield return ("Checklist", report.Checklist ?? "Todos");
        yield return ("Situação das inspeções", report.State);
        yield return ("Plano de ação", report.IncludeActions ? report.ActionState ?? "Todas as situações" : "Não incluído");
        yield return ("Inspeções encontradas", report.Inspections.Count.ToString(CultureInfo.InvariantCulture));
    }

    public static IEnumerable<(string Label, string Value)> Entries(SstInspectionReportItem item, bool includeActions)
    {
        var view = item.Inspection;
        var row = view.Record;
        yield return ("Local", row.Location);
        yield return ("Tipo", row.Kind);
        yield return ("Situação", view.Situation);
        yield return ("Data da inspeção", Day(row.Day));
        yield return ("GHE", view.Group ?? "Não informado");
        yield return ("Responsável", row.Responsible);
        if (view.Checklist is { } checklist)
        {
            yield return ("Checklist", $"{checklist.Name} · Revisão {checklist.Revision}");
            var questions = view.Questions;
            var answers = view.Answers;
            for (var index = 0; index < questions.Length; index++)
                yield return ($"Pergunta {index + 1}", $"{questions[index]} · {answers.GetValueOrDefault(index + 1) ?? "Pendente"}");
        }
        yield return ("Não conformidade", row.Deviation.Length > 0 ? row.Deviation : "Sem desvio registrado");
        if (view.DeviationParent is not null) yield return ("Categoria principal", view.DeviationParent);
        if (view.DeviationCategory is not null) yield return ("Classificação", view.DeviationCategory);
        if (row.ObservedEmployment is not null) yield return ("Vínculo observado", row.ObservedEmployment);
        if (view.Contractor is not null) yield return ("Prestadora", view.Contractor);
        foreach (var evidence in view.Evidence) yield return ("Evidência", $"{evidence.Name} · {evidence.Author} · {Ui.Date(evidence.Created)}");
        if (includeActions)
        {
            if (item.Actions.Count == 0) yield return ("Plano de ação", "Nenhuma ação no recorte");
            foreach (var action in item.Actions)
            {
                yield return (action.Code, $"{action.Title} · {action.State} · {action.Responsible} · Prazo {Day(action.DueOn)}");
                if (action.Measure.Length > 0) yield return ("Medida da ação", action.Measure);
            }
        }
    }

    private static string Day(DateOnly? date) => date?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "Não informada";

    private static byte[] RichText(IEnumerable<string> lines)
    {
        var output = new StringBuilder(@"{\rtf1\ansi\deff0\uc1{\fonttbl{\f0 Arial;}}\f0\fs22 ");
        foreach (var line in lines)
        {
            foreach (var character in line)
            {
                switch (character)
                {
                    case '\\' or '{' or '}': output.Append('\\').Append(character); break;
                    case '\r': break;
                    case '\n': output.Append(@"\line "); break;
                    case '\t': output.Append(@"\tab "); break;
                    case >= ' ' and <= '~': output.Append(character); break;
                    case >= '\u0080': output.Append(@"\u").Append(unchecked((short)character).ToString(CultureInfo.InvariantCulture)).Append('?'); break;
                }
            }
            output.AppendLine(@"\par");
        }
        return Encoding.ASCII.GetBytes(output.Append('}').ToString());
    }
}
