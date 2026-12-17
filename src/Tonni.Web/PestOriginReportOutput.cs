using System.Globalization;
using System.Text;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

public static class PestOriginReportOutput
{
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    public const string FileName = "dedetizacao-origens";
    public static string LocalDateTime(DateTimeOffset? date) => date is { } time
        ? PestReportOutput.Day(ClimateAgenda.LocalDay(time)) + " " + ClimateAgenda.LocalTime(time).ToString("HH:mm", Pt) : "";
    public static string Rate(decimal? value) => value?.ToString("0.##", Pt) is { } rate ? rate + "%" : "—";
    public static string Location(PestOriginLine row) => string.IsNullOrEmpty(row.City) ? "" : string.IsNullOrEmpty(row.State) ? row.City : $"{row.City}/{row.State}";

    public static byte[] Csv(PestOriginReport report)
    {
        var output = new StringBuilder("\uFEFF");
        string[] header = ["Data de entrada", "Oportunidade", "Nome", "Contato", "Telefone", "Cidade/UF", "Origem", "Estágio",
            "Primeira conversa", "Última conversa", "Primeiro agendamento"];
        if (report.Finance) header = [.. header, "Orçamento", "Situação do orçamento", "Orçamentos", "Aprovados", "Valor aprovado", "Receita faturada"];
        output.AppendJoin(';', header.Select(Ui.CsvCell)).Append("\r\n");
        foreach (var row in report.Rows)
        {
            string[] cells = [PestReportOutput.Day(row.Day), row.Code, row.Name, row.Contact, row.Phone ?? "", Location(row), row.Origin, row.Stage,
                LocalDateTime(row.FirstConversation), LocalDateTime(row.LastConversation), LocalDateTime(row.FirstAppointment)];
            if (report.Finance) cells = [.. cells, row.QuoteCode ?? "", row.QuoteStatus ?? "", row.Quotes?.ToString(Pt) ?? "",
                row.Approved?.ToString(Pt) ?? "", row.ApprovedValue?.ToString("0.00", Pt) ?? "", row.Billed?.ToString("0.00", Pt) ?? ""];
            output.AppendJoin(';', cells.Select(Ui.CsvCell)).Append("\r\n");
        }
        return Encoding.UTF8.GetBytes(output.ToString());
    }

    public static byte[] Pdf(PestOriginReport report)
    {
        var filter = report.Filter;
        var lines = new List<string> { report.Company + " · " + report.Branch,
            filter.All ? "Todos os períodos" : $"Entradas de {PestReportOutput.Day(filter.From)} a {PestReportOutput.Day(filter.To)}" };
        if (filter.Origin is { Length: > 0 }) lines.Add("Origem: " + filter.Origin);
        if (filter.Search is { Length: > 0 }) lines.Add("Busca: " + filter.Search);
        lines.Add("");
        lines.Add("Evolução semanal");
        lines.AddRange(report.Weeks.Select(week => $"{PestReportOutput.Day(week.Start)} · {week.Opportunities} oportunidades · {week.Converted} convertidas"));
        lines.Add("");
        lines.Add("Detalhamento e distribuição por origem");
        foreach (var group in report.Origins.Append(report.Totals))
        {
            lines.Add($"{group.Name} · {group.Opportunities} oportunidades · {Rate(group.Share)} do total");
            lines.Add($"{group.Converted} convertidas · Conversão {Rate(group.ConversionRate)}");
            if (report.Finance)
                lines.Add($"{group.Quotes} orçamentos · {group.Approved} aprovados · Valor aprovado {Ui.Money(group.ApprovedValue)} · Faturado {Ui.Money(group.Billed)}");
        }
        lines.Add("");
        lines.Add("Oportunidades do recorte");
        foreach (var row in report.Rows)
        {
            lines.Add($"{PestReportOutput.Day(row.Day)} · {row.Code} · {row.Name} · {row.Origin} · {row.Stage}");
            lines.Add(string.Join(" · ", new[] { row.Contact, row.Phone, Location(row) }.Where(value => !string.IsNullOrEmpty(value))));
            lines.Add($"Primeira conversa: {LocalDateTime(row.FirstConversation)} · Última conversa: {LocalDateTime(row.LastConversation)}");
            if (row.FirstAppointment.HasValue) lines.Add("Primeiro agendamento: " + LocalDateTime(row.FirstAppointment));
            if (report.Finance && row.QuoteCode is not null) lines.Add($"Orçamento {row.QuoteCode} · {row.QuoteStatus}");
        }
        return PdfReport.Create(PestReports.OriginTitle, lines);
    }
}
