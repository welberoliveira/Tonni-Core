using Microsoft.EntityFrameworkCore;

namespace Tonni.Application;

public sealed partial class RentalManagementReports
{
    private async Task<(RentalReportSection[], string, string?, bool)> DreAsync(RentalReportFilter filter, CancellationToken ct)
    {
        var accrual = await cash.RentalAccrualsAsync(filter.From, filter.To, ct, splitInvestments: true);
        var adjustments = await Local(db.RentalDreAdjustments)
            .Where(row => row.Active && row.Day >= filter.From && row.Day <= filter.To)
            .GroupBy(row => new { row.Kind, row.Direct })
            .Select(group => new { group.Key.Kind, group.Key.Direct, Amount = group.Sum(row => row.Amount) }).ToArrayAsync(ct);
        var groups = accrual.ToLookup(row => row.DreLine);
        decimal Total(string line) => groups[line].Sum(row => row.Amount);
        var grossRevenue = Total(RentalDreLines.OperatingRevenue);
        var deductions = Total(RentalDreLines.Deductions);
        var revenue = grossRevenue - deductions;
        var direct = Total(RentalDreLines.DirectCost) + adjustments.Where(row => row.Direct).Sum(row => row.Amount);
        var gross = revenue - direct;
        var operating = Total(RentalDreLines.OperatingExpense) + adjustments.Where(row => !row.Direct).Sum(row => row.Amount);
        var unclassified = Total(RentalDreLines.Unclassified);
        var earnings = gross - operating - unclassified;
        var depreciation = adjustments.Sum(row => row.Amount);
        var ebitda = earnings + depreciation;
        var financialIncome = Total(RentalDreLines.FinancialIncome);
        var financialExpense = Total(RentalDreLines.FinancialExpense);
        var beforeTax = earnings + financialIncome - financialExpense;
        var taxes = Total(RentalDreLines.ProfitTax);
        var net = beforeTax - taxes;
        var excludedIn = groups[RentalDreLines.Outside].Where(row => !row.Expense).Sum(row => row.Amount);
        var excludedOut = groups[RentalDreLines.Outside].Where(row => row.Expense).Sum(row => row.Amount);
        var investments = Total(RentalDreLines.Investment);
        var sourceBalance = accrual.Sum(row => row.Expense ? -row.Amount : row.Amount);
        var criterion = "Competência pela emissão do título, encerramento da ordem sem cobrança ou data do lançamento. "
            + "Itens recebidos para incorporação ao acervo aparecem na conciliação. Depreciação e amortização usam os ajustes por competência da filial.";
        if (unclassified != 0) criterion += " Margem bruta e EBITDA estão sujeitos à revisão das despesas a classificar.";

        string[] columns = ["Linha", "Valor (R$)"];
        return ([
            new("Demonstração do resultado por competência", ["Linha", "Valor (R$) ou percentual"],
                [new(["Receita operacional bruta", grossRevenue]), new(["Deduções da receita", -deductions]),
                 new(["Receita operacional líquida", revenue]), new(["Custos diretos", -direct]), new(["Resultado bruto", gross]),
                 new(["Margem bruta", revenue > 0 ? (gross / revenue).ToString("P2", Culture) : null]),
                 new(["Despesas operacionais", -operating]), new(["Despesas a classificar", -unclassified]),
                 new(["Resultado operacional", earnings]), new(["Depreciação e amortização incluídas", depreciation]),
                 new(["EBITDA", ebitda]), new(["Receitas financeiras", financialIncome]), new(["Despesas financeiras", -financialExpense]),
                 new(["Resultado antes dos tributos sobre o lucro", beforeTax]), new(["Tributos sobre o lucro", -taxes]), new(["Resultado líquido", net])]),
            new("Composição por origem", ["Classificação", "Origem", "Valor (R$)"],
                accrual.GroupBy(row => new { row.DreLine, row.Group, row.Expense })
                    .Select(group => new RentalReportRow([RentalDreLines.Label(group.Key.DreLine), group.Key.Group,
                        group.Sum(row => row.Expense ? -row.Amount : row.Amount)]))
                    .OrderBy(row => row.Cells[0] as string, StringComparer.Create(Culture, false))
                    .ThenBy(row => row.Cells[1] as string, StringComparer.Create(Culture, false))
                    .Concat(adjustments.OrderBy(row => row.Kind).ThenBy(row => row.Direct)
                        .Select(row => new RentalReportRow([row.Direct ? "Custo direto" : "Despesa operacional", row.Kind, -row.Amount]))).ToArray()),
            new("Conciliação com as origens", columns,
                [new(["Saldo por competência das origens", sourceBalance]), new(["Investimentos em acervo", investments]),
                 new(["Despesas classificadas fora do resultado", excludedOut]), new(["Receitas classificadas fora do resultado", -excludedIn]),
                 new(["Ajustes de depreciação e amortização", -depreciation]), new(["Resultado líquido", net])])
        ], criterion, null, false);
    }
}
