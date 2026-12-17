using System.Globalization;
using System.Text;
using Tonni.Application;

namespace Tonni.Web;

internal static class PestFinanceAnalysisOutput
{
    internal const string CsvName = "dedetizacao-analises-financeiras.csv";
    internal const string CsvType = "text/csv; charset=utf-8";
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    internal static string Month(DateOnly day) => day.ToString("MM/yyyy", Portuguese);
    internal static string Quarter(DateOnly day) => $"{(day.Month - 1) / 3 + 1}º tri. {day.Year}";
    internal static string Percent(decimal value) => value.ToString("0.#", Portuguese) + "%";
    internal static decimal? Rate(int? people, int total) => people.HasValue && total > 0 ? people.Value * 100m / total : null;

    public static byte[] Csv(PestFinanceAnalysis report)
    {
        var output = new StringBuilder("\uFEFFSeção;Referência;Indicador;Valor\r\n");
        void Line(string section, string reference, string indicator, string value) =>
            output.AppendJoin(';', Ui.CsvCell(section), Ui.CsvCell(reference), Ui.CsvCell(indicator), value).Append("\r\n");
        void Number(string section, string reference, string indicator, decimal? value) =>
            Line(section, reference, indicator, value?.ToString("0.##", Portuguese) ?? "");

        var selection = Month(report.Month);
        Line("Filtros", selection, "Serviço", Ui.CsvCell(report.Filter.Service ?? ""));
        Line("Filtros", selection, "Região", Ui.CsvCell(report.Filter.Region ?? ""));
        Line("Filtros", selection, "Frequência", Ui.CsvCell(report.Filter.Frequency ?? ""));
        Line("Filtros", selection, "Tipo de local", Ui.CsvCell(report.Filter.SiteType ?? ""));
        Line("Filtros", selection, "Pagamento", Ui.CsvCell(report.Filter.Method ?? ""));
        Line("Filtros", selection, "Posição da inadimplência", Ui.CsvCell(report.PositionDate.ToString("dd/MM/yyyy", Portuguese)));
        foreach (var ticket in report.Tickets)
        {
            Number("Valor médio", ticket.Name, "Pagamentos", ticket.Payments);
            Number("Valor médio", ticket.Name, "Receita das baixas ativas", ticket.Income);
            Number("Valor médio", ticket.Name, "Valor médio por baixa", ticket.Average);
        }
        foreach (var month in report.History)
        {
            Number("Evolução mensal", Month(month.Month), "Receita líquida", month.Income);
            Number("Evolução mensal", Month(month.Month), "Despesa paga líquida", month.Outgoing);
            Number("Evolução mensal", Month(month.Month), "Receita líquida do ano anterior", month.PriorIncome);
        }
        foreach (var row in report.Services)
        {
            Number("Por serviço", row.Name, "Baixas ativas", row.Payments);
            Number("Por serviço", row.Name, "Receita líquida", row.Income);
            Number("Por serviço", row.Name, "Custo previsto", row.Cost);
            Number("Por serviço", row.Name, "Orçamentos sem custo", row.UnknownCosts);
            Number("Por serviço", row.Name, "Resultado estimado", row.Profit);
            Number("Por serviço", row.Name, "Margem estimada (%)", row.Margin);
            Number("Por serviço", row.Name, "Valor médio por baixa", row.Average);
            Number("Por serviço", row.Name, "Participação da receita (%)", row.Share);
            Number("Por serviço", row.Name, "Saldo de parcelas vencidas no mês", row.Overdue);
        }
        foreach (var year in report.Seasonality)
            for (var index = 0; index < year.Months.Length; index++)
                Number("Sazonalidade", Month(new(year.Year, index + 1, 1)), "Receita líquida", year.Months[index]);
        foreach (var cohort in report.Cohorts)
        {
            var reference = Quarter(cohort.Quarter);
            Number("Retenção por safra", reference, "Clientes da safra", cohort.Clients);
            for (var index = 0; index < cohort.Returning.Length; index++)
            {
                Number("Retenção por safra", reference, $"Clientes ativos no trimestre +{index}", cohort.Returning[index]);
                Number("Retenção por safra", reference, $"Retenção no trimestre +{index} (%)", Rate(cohort.Returning[index], cohort.Clients));
            }
        }
        return Encoding.UTF8.GetBytes(output.ToString());
    }
}
