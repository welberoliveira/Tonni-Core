using System.Globalization;
using System.Text;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

public static class SolarRadarOutput
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    public static string Money(decimal? amount) => amount?.ToString("C", Portuguese) ?? "—";
    public static string Date(DateOnly? date) => date?.ToString("dd/MM/yyyy", Portuguese) ?? "";
    public static string Iso(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
    public static string Opportunities(int count) => $"{count} {(count == 1 ? "oportunidade" : "oportunidades")}";

    public static IReadOnlyList<string> Columns(bool finance) => finance
        ? ["Código", "Data de cadastro", "Oportunidade", "Cliente", "Etapa", "Origem", "Responsável", "Proposta registrada", "Valor em negociação", "Origem do valor"]
        : ["Código", "Data de cadastro", "Oportunidade", "Cliente", "Etapa", "Origem", "Responsável", "Proposta registrada"];

    public static byte[] Csv(SolarRadarReport report)
    {
        var content = new StringBuilder("\uFEFF");
        content.AppendJoin(';', Columns(report.Finance).Select(Ui.CsvCell)).Append("\r\n");
        foreach (var row in report.Rows)
        {
            string[] cells = [row.Code, Date(row.Day), row.Title, row.Client, row.State, row.Origin, row.Responsible, row.HasProposal ? "Sim" : "Não"];
            if (report.Finance) cells = [.. cells, row.NegotiationAmount?.ToString("0.00", Portuguese) ?? "", row.AmountSource ?? ""];
            content.AppendJoin(';', cells.Select(Ui.CsvCell)).Append("\r\n");
        }
        return Encoding.UTF8.GetBytes(content.ToString());
    }

    public static byte[] Pdf(SolarRadarReport report)
    {
        var filter = report.Filter;
        var lines = new List<string> { $"{report.Company} · {report.Branch}", $"Cadastros de {Date(filter.From)} a {Date(filter.Through)}" };
        if (filter.State is { } state) lines.Add("Etapa · " + state);
        if (filter.Origin is { } origin) lines.Add("Origem · " + origin);
        if (filter.Responsible.HasValue) lines.Add("Responsável · " + (report.Rows.FirstOrDefault()?.Responsible ?? "Sem registros no recorte"));
        lines.Add($"Oportunidades · {report.Count} · Propostas registradas · {report.Proposals}");
        lines.Add($"Em negociação · {report.NegotiationCount}");
        if (report.Finance) lines.Add($"Valor em negociação · {Money(report.NegotiationAmount)} · {report.PricedNegotiations} com valor informado");
        foreach (var section in new[] { (Title: "Por etapa", Groups: report.ByState), (Title: "Por origem", Groups: report.ByOrigin) })
        {
            lines.Add("");
            lines.Add(section.Title);
            foreach (var group in section.Groups)
                lines.Add($"{group.Name} · {Opportunities(group.Opportunities)} · {group.Proposals} {(group.Proposals == 1 ? "proposta" : "propostas")}"
                    + (report.Finance ? $" · {Money(group.NegotiationAmount)}" : ""));
        }
        lines.Add("");
        lines.Add("Oportunidades do recorte");
        foreach (var row in report.Rows)
        {
            lines.Add($"{row.Code} · {Date(row.Day)} · {row.Title} · {row.Client}");
            lines.Add($"{row.State} · {row.Origin} · {row.Responsible} · Proposta registrada · {(row.HasProposal ? "Sim" : "Não")}");
            if (report.Finance && row.NegotiationAmount.HasValue) lines.Add($"{Money(row.NegotiationAmount)} · {row.AmountSource}");
        }
        return PdfReport.Create(SolarSales.RadarTitle, lines);
    }
}
