using System.Globalization;
using System.Text;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

public static class SstQuestionnaireOutput
{
    public static string Address(HttpRequest request, ProductSession session, Guid id) =>
        $"{session.PublicOrigin}{request.PathBase}{SstQuestionnaires.AnswerPath}/{id:D}";

    public static byte[] Codes(IEnumerable<string> codes, string address) => Csv(
        [["Endereço do questionário", "Código de participação"], .. codes.Select(code => new[] { address, code })]);

    public static byte[] Results(IEnumerable<SstQuestionnaireResult> results) => Csv(
        [ResultHeader, .. results.Select(ResultColumns)]);

    public static byte[] Selection(IEnumerable<SstQuestionnaireReport> selection) => Csv(
        [["Protocolo", "Questionário", "Empregador", "Estabelecimento", "Grupo", "Situação", "Início efetivo", "Fim efetivo", .. ResultHeader],
         .. selection.SelectMany(report =>
         {
             var survey = report.Survey;
             string[] columns = [survey.Code, survey.Title, survey.Employer, survey.Site, survey.Group, survey.Status,
                 survey.OpenedAt is { } opened ? Ui.Date(opened) : "", survey.EndedAt is { } ended ? Ui.Date(ended) : ""];
             var results = report.Results.Length > 0 ? report.Results : [new("", null)];
             return results.Select(result => columns.Concat(ResultColumns(result)).ToArray());
         })]);

    public static (byte[] Content, string MediaType, string Name) Climate(SstQuestionnaireClimateReport report, string format) => format switch
    {
        "csv" => (ClimateCsv(report), "text/csv; charset=utf-8", "clima-organizacional.csv"),
        "pdf" => (PdfReport.Create(SstQuestionnaires.ClimateTitle, ClimateLines(report)), "application/pdf", "clima-organizacional.pdf"),
        _ => throw new InvalidData("Selecione PDF ou CSV para exportar o relatório.")
    };

    private static byte[] ClimateCsv(SstQuestionnaireClimateReport report) => Csv(
        [["De", "Até", "Protocolo", "Questionário", "Avaliação", "Empregador", "Estabelecimento", "Grupo", "Encerramento", .. ResultHeader],
         .. report.Surveys.SelectMany(item =>
         {
             var survey = item.Survey;
             string[] columns = [Date(report.From), Date(report.To), survey.Code, survey.Title, survey.AssessmentTitle,
                 survey.Employer, survey.Site, survey.Group, survey.EndedAt is { } ended ? Ui.Date(ended) : ""];
             var rows = item.Results.Length > 0 ? item.Results : [new("", null)];
             return rows.Select(result => columns.Concat(ResultColumns(result)).ToArray());
         })]);

    private static IEnumerable<string> ClimateLines(SstQuestionnaireClimateReport report)
    {
        yield return $"Coletas encerradas de {Date(report.From)} a {Date(report.To)}";
        yield return $"{report.Surveys.Count} coletas encerradas · {report.WithResults} com resultados · {report.EligibleQuestions} perguntas com divulgação";
        if (report.Surveys.Count == 0) yield return "Nenhuma coleta encerrada no recorte.";
        foreach (var item in report.Surveys)
        {
            var survey = item.Survey;
            yield return "";
            yield return $"{survey.Code} · {survey.Title}";
            yield return $"{survey.AssessmentTitle} · {survey.Employer} · {survey.Site} · {survey.Group}";
            if (survey.EndedAt is { } ended) yield return $"Encerramento em {Ui.Date(ended)}";
            if (item.Results.Length == 0) yield return "O total de participações ficou abaixo do mínimo para divulgação.";
            foreach (var result in item.Results)
            {
                yield return string.Join(" · ", new[] { result.Question, result.Kind, result.Category, result.Severity }.Where(value => !string.IsNullOrEmpty(value)));
                yield return result.IsDisclosed
                    ? string.Join(" · ", result.Distribution()) + $" · Pontuação média {Score(result.Score)}"
                    : Disclosure(result);
            }
        }
    }

    private static string Date(DateOnly day) => day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public static string Score(decimal? score) => score?.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR")) ?? "";

    public static string Disclosure(SstQuestionnaireResult result) => result.IsDisclosed ? "Publicado"
        : result.Question.Length == 0 ? "Resultados indisponíveis"
        : result.Kind == SstQuestionnaires.Descriptive ? "Apuração descritiva indisponível" : "Respostas insuficientes nesta pergunta";

    private static string[] ResultHeader => ["Pergunta", .. SstQuestionnaires.Choices, "Divulgação", "Pontuação média", "Tipo", "Categoria", "Criticidade", "Distribuição",
        "Respostas descritivas revisadas"];

    private static string[] ResultColumns(SstQuestionnaireResult row) => [row.Question,
        .. SstQuestionnaires.Choices.Select((_, index) => row.Kind == SstQuestionnaires.Scale ? row.Counts?[index].ToString(CultureInfo.InvariantCulture) ?? "" : ""),
        Disclosure(row), Score(row.Score), row.Question.Length == 0 ? "" : row.Kind, row.Category ?? "", row.Severity ?? "",
        string.Join(" · ", row.Distribution()), row.ReviewedCount?.ToString(CultureInfo.InvariantCulture) ?? ""];

    private static byte[] Csv(IEnumerable<string[]> rows)
    {
        var records = rows.ToArray();
        var scoreColumn = Array.IndexOf(records[0], "Pontuação média");
        var lines = records.Select(row => string.Join(';', row.Select((value, column) => column == scoreColumn
            && decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.GetCultureInfo("pt-BR"), out _)
            ? $"\"{value}\"" : Ui.CsvCell(value))));
        return Encoding.UTF8.GetBytes("\uFEFF" + string.Join("\r\n", lines) + "\r\n");
    }
}
