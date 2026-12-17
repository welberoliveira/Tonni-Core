using System.Globalization;
using System.Text;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

internal static class WorkshopManagementReportFiles
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    public const string AbcCriterion = "O faturamento líquido considera as vendas confirmadas de cada código de estoque, " +
        "com desconto proporcional e estornos na data do cancelamento. As classes usam os valores líquidos positivos de toda a filial. " +
        "A classe A vai até o grupo que alcança 80%, a classe B até o que alcança 95% e a classe C cobre o restante. " +
        "Produtos empatados ficam na mesma classe.";
    public const string DreCriterion = "O relatório usa a confirmação da venda, a emissão dos títulos ativos e a data dos lançamentos avulsos. " +
        "Estornos de balcão entram na data do cancelamento. As baixas e os pagamentos de parcelas não mudam o resultado por competência.";
    public const string DreStockCriterion = "As contas a pagar vinculadas a compras de estoque aparecem em separado. " +
        "As saídas usam o custo registrado no movimento e o estorno de balcão recupera o valor da saída original. " +
        "Enquanto houver custos de materiais a conferir, o resultado usa os valores disponíveis e a margem após materiais fica pendente.";

    public static bool Export(string? format) => format switch
    {
        "csv" or "pdf" => true,
        null => false,
        _ => throw new InvalidData("Selecione CSV ou PDF para exportar.")
    };

    public static string ContentType(string format) => format == "csv" ? "text/csv; charset=utf-8" : "application/pdf";
    public static string Number(decimal value) => value.ToString("0.00", Portuguese);
    public static string Quantity(decimal value) => value.ToString("0.###", Portuguese);
    public static string Percent(decimal? value) => value?.ToString("P2", Portuguese) ?? "—";
    public static string Month(DateOnly? value) => value?.ToString("MM/yyyy", Portuguese) ?? "Total do período";

    public static byte[] Assistances(AssistanceReport report, string format, string company)
    {
        string Day(DateOnly? day) => day?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "—";
        if (format == "csv")
        {
            string[] columns = report.ShowContacts
                ? ["Cliente", "Telefones", "Cidade", "Série", "Extintor", "Próxima assistência", "Origem", "Situação"]
                : ["Cliente", "Série", "Extintor", "Próxima assistência", "Origem", "Situação"];
            return Csv(columns, report.Rows.Select(row =>
            {
                string[] common = [row.Serial, row.Equipment, Day(row.Day), row.Source, row.Status];
                string[] fields = report.ShowContacts
                    ? [row.Client, string.Join(" · ", row.Phones), row.City ?? "", .. common]
                    : [row.Client, .. common];
                return fields.Select(Ui.CsvCell).ToArray();
            }));
        }

        var status = ExtinguisherAssistanceReport.Statuses.Single(option => option.Key == report.Status).Label;
        var lines = new List<string> { $"{company} · {report.BranchName}", $"Consulta em {Day(report.Reference)} · {report.Total} assistências",
            $"Início: {Day(report.From)} · Fim: {Day(report.To)} · Situação: {status}" };
        if (report.Search is not null) lines.Add($"Busca: {report.Search}");
        foreach (var row in report.Rows)
        {
            lines.Add("");
            lines.Add($"{row.Client} · {row.Serial} · {row.Equipment}");
            if (report.ShowContacts && (row.City != null || row.Phones.Count != 0))
                lines.Add(string.Join(" · ", new[] { row.City }.Concat(row.Phones).Where(value => !string.IsNullOrEmpty(value))));
            lines.Add($"{Day(row.Day)} · {row.Source} · {row.Status}");
        }
        return PdfReport.Create(ExtinguisherAssistanceReport.Title, lines);
    }

    public static byte[] CustomerAssets(CustomerAssetReport report, string format, string company)
    {
        string Day(DateOnly? day) => day?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "—";
        if (format == "csv")
        {
            string[] common = ["Situação do cliente", "Série", "Extintor", "Local de instalação", "Última entrada no recorte", "Situação do extintor"];
            string[] columns = report.ShowContacts ? ["Cliente", "Telefones", "Endereço do cliente", "Cidade", .. common] : ["Cliente", .. common];
            return Csv(columns, report.Rows.Select(row =>
            {
                string[] equipment = [row.CustomerActive ? "Ativo" : "Arquivado", row.Serial, row.Equipment, row.Site, Day(row.LastIntake), row.Status];
                string[] fields = report.ShowContacts
                    ? [row.Client, string.Join(" · ", row.Phones), row.Address ?? "", row.City ?? "", .. equipment]
                    : [row.Client, .. equipment];
                return fields.Select(Ui.CsvCell).ToArray();
            }));
        }

        var status = ExtinguisherCustomerAssets.Statuses.Single(option => option.Key == report.Status).Label;
        var lines = new List<string> { $"{company} · {report.BranchName} · {report.Total} ativos",
            $"Entrada de {Day(report.From)} a {Day(report.To)} · Situação do extintor: {status}" };
        if (report.Search is not null) lines.Add($"Busca: {report.Search}");
        foreach (var row in report.Rows)
        {
            lines.Add("");
            lines.Add(row.CustomerActive ? row.Client : $"{row.Client} (arquivado)");
            lines.Add($"{row.Serial} · {row.Equipment} · {row.Site}");
            if (report.ShowContacts)
            {
                var location = string.Join(" · ", new[] { row.Address, row.City }.Concat(row.Phones).Where(value => !string.IsNullOrWhiteSpace(value)));
                if (location.Length > 0) lines.Add(location);
            }
            lines.Add($"{row.Status} · Última entrada no recorte: {Day(row.LastIntake)}");
        }
        return PdfReport.Create(ExtinguisherCustomerAssets.Title, lines);
    }

    public static byte[] Abc(WorkshopAbcReport report, string format, AllowedUnit unit)
    {
        if (format == "csv")
            return Csv(["Código", "Produto", "Classe", "Quantidade vendida", "Quantidade estornada", "Faturamento bruto (R$)", "Desconto (R$)",
                "Estorno de venda (R$)", "Faturamento líquido (R$)", "Participação", "Participação acumulada"],
                report.Rows.Select(row => new[] { Ui.CsvCell(row.Code), Ui.CsvCell(row.Product), Ui.CsvCell(row.Class),
                    Quantity(row.Sold), Quantity(row.Returned), Number(row.Gross), Number(row.Discount), Number(row.Refund), Number(row.Net),
                    row.Share.HasValue ? Percent(row.Share) : "", row.Cumulative.HasValue ? Percent(row.Cumulative) : "" }));
        var header = new[] { unit.Company + " · " + unit.Branch, $"{report.From:dd/MM/yyyy} a {report.To:dd/MM/yyyy}",
            AbcCriterion, $"Busca: {(report.Search.Length == 0 ? "Todos" : report.Search)} · Classe: {report.Class ?? "Todas"}",
            $"Faturamento líquido da filial: {Ui.Money(report.Net)} · Produtos no recorte: {report.Matches}", "" };
        return PdfReport.Create(WorkshopManagementReports.AbcTitle, header.Concat(report.Rows.Select(row =>
            $"{row.Code} · {row.Product} · {row.Class}\nVendida: {Quantity(row.Sold)} · Estornada: {Quantity(row.Returned)} · " +
            $"Líquido: {Ui.Money(row.Net)} · Participação: {Percent(row.Share)} · Acumulada: {Percent(row.Cumulative)}")));
    }

    public static byte[] Dre(WorkshopDreReport report, string format, AllowedUnit unit)
    {
        if (format == "csv")
            return Csv(["Competência", .. DreAmounts(report.Total).Select(item => item.Title), "Saídas de estoque sem custo", "Estornos de estoque sem custo"],
                report.Months.Append(report.Total).Select<WorkshopDreRow, string[]>(row => [Month(row.Month),
                    .. DreAmounts(row).Select(item => item.Value.HasValue ? Number(item.Value.Value) : ""),
                    row.StockIssues.ToString(CultureInfo.InvariantCulture), row.StockReturns.ToString(CultureInfo.InvariantCulture)]));
        var header = new[] { unit.Company + " · " + unit.Branch, $"{report.From:dd/MM/yyyy} a {report.To:dd/MM/yyyy}",
            DreCriterion, DreStockCriterion, "" };
        return PdfReport.Create(WorkshopManagementReports.DreTitle, header.Concat(report.Months.Prepend(report.Total).Select(row =>
            Month(row.Month) + "\n" + string.Join("\n", DreAmounts(row).Select(item => $"{item.Title}: {DisplayAmount(item.Value)}"))
            + $"\nSaídas de estoque sem custo: {row.StockIssues} · Estornos de estoque sem custo: {row.StockReturns}\n")));
    }

    public static string DisplayAmount(decimal? value) => value.HasValue ? Ui.Money(value) : "A apurar";

    public static (string Title, decimal? Value)[] DreAmounts(WorkshopDreRow row) =>
    [
        ("Vendas brutas de balcão", row.CounterGross),
        ("Cobranças de ordens", row.OrderCharges),
        ("Cobranças avulsas", row.OtherCharges),
        ("Faturamento bruto", row.Gross),
        ("Descontos de balcão", -row.CounterDiscount),
        ("Estornos de balcão", -row.CounterRefund),
        ("Receita operacional líquida", row.NetRevenue),
        ("Custo dos materiais vendidos", -row.CounterMaterialCost),
        ("Custo dos materiais da oficina", -row.ServiceMaterialCost),
        ("Custo recuperado em estornos", row.MaterialReturnCredit),
        ("Margem após materiais", row.MarginAfterMaterials),
        ("Outras entradas registradas", row.OtherEntries),
        ("Contas a pagar operacionais", -row.AccountsPayable),
        ("Saídas avulsas", -row.OtherExpenses),
        ("Resultado gerencial apurado", row.RecordedResult),
        ("Compras de estoque em contas a pagar", row.InventoryPurchases)
    ];

    private static byte[] Csv(IEnumerable<string> columns, IEnumerable<string[]> rows)
    {
        var csv = new StringBuilder().AppendJoin(';', columns).Append("\r\n");
        foreach (var row in rows) csv.AppendJoin(';', row).Append("\r\n");
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
    }
}
