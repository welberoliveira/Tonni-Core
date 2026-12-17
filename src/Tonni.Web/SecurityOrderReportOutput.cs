using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

internal static class SecurityOrderReportOutput
{
    public const string Title = "Relatório de ordens de serviço";

    public static string DateBasis(string value) => SecurityOrderReports.DateBases[value];
    public static string OrderCount(int count) => count == 1 ? "1 ordem" : $"{count} ordens";

    public static string? Format(string? format) => format switch
    {
        null or "" => null,
        "xlsx" or "pdf" => format,
        _ => throw new Tonni.Application.InvalidData("Escolha Excel ou PDF para exportar.")
    };

    public static (byte[] Content, string Type, string Name) File(SecurityOrderReport report, SecurityOrderFilter filter, string format) =>
        format == "xlsx" ? (Excel(report, filter), SpreadsheetExport.ContentType, "ordens-seguranca.xlsx")
            : (PdfReport.Create(Title, PdfLines(report, filter)), "application/pdf", "ordens-seguranca.pdf");

    private static IEnumerable<string> Filters(SecurityOrderReport report, SecurityOrderFilter filter)
    {
        yield return $"Filial: {report.Branch}";
        yield return $"{DateBasis(filter.DateBasis)}: {filter.From:dd/MM/yyyy} a {filter.To:dd/MM/yyyy}";
        if (filter.Status is { Length: > 0 } status) yield return $"Situação: {SecurityOrderReports.Statuses[status]}";
        if (filter.Kind is { Length: > 0 } kind) yield return $"Tipo de ordem: {kind}";
        if (filter.Technician.HasValue) yield return $"Técnico: {report.Rows.FirstOrDefault()?.Technician ?? "Sem ordens no recorte"}";
    }

    private static IEnumerable<string> PdfLines(SecurityOrderReport report, SecurityOrderFilter filter)
    {
        foreach (var field in Filters(report, filter)) yield return field;
        yield return $"Total de ordens: {report.Rows.Count}";
        if (report.Timing.MeasuredExecution > 0 || report.Timing.MeasuredTravel > 0)
            yield return $"Execução: {report.Timing.ExecutionMinutes} min em {OrderCount(report.Timing.MeasuredExecution)} · Deslocamento: {report.Timing.TravelMinutes} min em {OrderCount(report.Timing.MeasuredTravel)}";
        foreach (var (status, count) in report.StatusCounts) yield return $"{SecurityOrderReports.Statuses[status]}: {count}";
        foreach (var breakdown in report.Breakdown)
        {
            yield return "";
            yield return breakdown.Name;
            foreach (var group in breakdown.Groups) yield return $"{group.Name}: {group.Total}";
        }
        yield return "";
        yield return "Ordens do período";
        foreach (var row in report.Rows)
        {
            yield return $"{row.Number} · {row.Title} · {SecurityOrderReports.Statuses[row.Status]}";
            yield return $"{row.Client} · {row.Technician ?? "Sem técnico atribuído"} · {row.Kind} · {row.Equipment}";
            yield return $"Abertura: {Ui.Date(row.Opened)} · Primeiro checklist: {(row.Started is { } started ? Ui.Date(started) : "sem registro")}";
            if (row.ExecutionStartedAt is { } executionStarted) yield return $"Início registrado: {Ui.Date(executionStarted)}";
            if (row.Requested.HasValue || row.Scheduled.HasValue)
                yield return $"Solicitação: {OptionalDate(row.Requested) ?? "sem registro"} · Agendado: {OptionalDate(row.Scheduled) ?? "sem registro"}";
            if (row.PlannedMinutes.HasValue || row.ExecutionMinutes.HasValue || row.TravelMinutes.HasValue)
                yield return $"Previsto: {Minutes(row.PlannedMinutes)} · Execução: {Minutes(row.ExecutionMinutes)} · Deslocamento: {Minutes(row.TravelMinutes)}";
        }
    }

    private static string? OptionalDate(DateTimeOffset? value) => value is { } date ? Ui.Date(date) : null;
    private static string Minutes(int? minutes) => minutes.HasValue ? $"{minutes} min" : "sem registro";

    private static System.Xml.Linq.XElement NumberOrBlank(int? minutes) =>
        minutes is int value ? SpreadsheetExport.Number(value) : SpreadsheetExport.Text(null);

    private static byte[] Excel(SecurityOrderReport report, SecurityOrderFilter filter)
    {
        var orders = report.Rows.Select(row => SpreadsheetExport.Row(SpreadsheetExport.Text(row.Number), SpreadsheetExport.Text(row.Title),
            SpreadsheetExport.Text(row.Client), SpreadsheetExport.Text(row.Technician ?? "Sem técnico atribuído"),
            SpreadsheetExport.Text(row.Kind), SpreadsheetExport.Text(row.Equipment), SpreadsheetExport.Text(SecurityOrderReports.Statuses[row.Status]),
            SpreadsheetExport.Text(Ui.Date(row.Opened)), SpreadsheetExport.Text(OptionalDate(row.Requested)),
            SpreadsheetExport.Text(OptionalDate(row.Scheduled)), SpreadsheetExport.Text(OptionalDate(row.Started)),
            NumberOrBlank(row.PlannedMinutes), NumberOrBlank(row.ExecutionMinutes), NumberOrBlank(row.TravelMinutes),
            SpreadsheetExport.Text(OptionalDate(row.ExecutionStartedAt))));
        var summary = Filters(report, filter).Select(line => SpreadsheetExport.Row(SpreadsheetExport.Text(line)))
            .Append(SpreadsheetExport.Row(SpreadsheetExport.Text("Total"), SpreadsheetExport.Text("Ordens"), SpreadsheetExport.Number(report.Rows.Count)))
            .Append(SpreadsheetExport.Row(SpreadsheetExport.Text("Execução"), SpreadsheetExport.Text($"Minutos em {OrderCount(report.Timing.MeasuredExecution)}"),
                SpreadsheetExport.Number(report.Timing.ExecutionMinutes)))
            .Append(SpreadsheetExport.Row(SpreadsheetExport.Text("Deslocamento"), SpreadsheetExport.Text($"Minutos em {OrderCount(report.Timing.MeasuredTravel)}"),
                SpreadsheetExport.Number(report.Timing.TravelMinutes)))
            .Concat(report.StatusCounts.Select(item => SpreadsheetExport.Row(SpreadsheetExport.Text("Por situação"),
                SpreadsheetExport.Text(SecurityOrderReports.Statuses[item.Key]), SpreadsheetExport.Number(item.Value))))
            .Concat(report.Breakdown.SelectMany(breakdown => breakdown.Groups.Select(group => SpreadsheetExport.Row(
                SpreadsheetExport.Text(breakdown.Name), SpreadsheetExport.Text(group.Name), SpreadsheetExport.Number(group.Total)))));
        return SpreadsheetExport.Write([
            new("Ordens", ["Ordem", "Assunto", "Cliente", "Técnico", "Tipo de ordem", "Equipamento", "Situação", "Abertura", "Solicitação", "Agendado", "Primeiro checklist", "Previsto (min)", "Execução (min)", "Deslocamento (min)", "Início registrado"],
                [13, 42, 30, 27, 23, 35, 19, 22, 22, 22, 22, 18, 18, 22, 22], orders),
            new("Resumo", ["Agrupamento", "Descrição", "Ordens"], [52, 45, 14], summary)
        ]);
    }
}
