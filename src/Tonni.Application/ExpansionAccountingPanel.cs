using System.Globalization;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record AccountingClient(string Id,string Company,string Document,int Invoices,int OpenTasks,int PendingMovements);
public sealed record AccountingPeriod(string Month,decimal Income,decimal Expense);
public sealed record AccountingActivity(Guid Id,string Description,string Company,string Date,decimal Total);
public sealed record AccountingPanel(IReadOnlyList<AccountingPeriod> Periods,IReadOnlyList<AccountingClient> Clients,
    IReadOnlyList<AccountingMetric> TopAccounts,IReadOnlyList<AccountingActivity> Entries,
    decimal Cash,decimal Incoming,decimal Outgoing,int Overdue);

public static partial class ExpansionAccountingViews
{
    private static AccountingFilter PanelPeriod(AccountingFilter filter)
    {
        var month = string.IsNullOrEmpty(filter.Month) ? DateTime.Today.ToString("yyyy-MM",CultureInfo.InvariantCulture) : filter.Month;
        var count = filter.Months switch
        {
            "1" => 1,"3" => 3,"12" => 12,null or "" or "6" => 6,
            _ => throw new InvalidData("Escolha um período de 1, 3, 6 ou 12 meses.")
        };
        if (!DateOnly.TryParseExact(month+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var end)
            || end.Year is < 2 or > 9998) throw new InvalidData("Escolha um mês final válido.");
        return filter with { Month=month,Months=count.ToString(CultureInfo.InvariantCulture),
            Start=end.AddMonths(1-count).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
            End=end.AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture) };
    }

    private static async Task PanelAsync(ExpansionDirectory directory, AccountingView view, Posting[] postings,
        Dictionary<string,Item> companies,Func<string,string> nature,Func<string,string> accountName,CancellationToken ct)
    {
        var f = view.Filter;
        var from = DateOnly.ParseExact(f.Start!,"yyyy-MM-dd",CultureInfo.InvariantCulture);
        var months = new List<AccountingPeriod>();
        var byMonth = postings.ToLookup(p => p.Period);
        view.Columns = ["Competência","Receitas","Despesas e custos","Resultado"];
        for (int i = 0; i < int.Parse(f.Months!,CultureInfo.InvariantCulture); i++)
        {
            var month = from.AddMonths(i).ToString("yyyy-MM",CultureInfo.InvariantCulture);
            var income = -byMonth[month].Where(p => nature(p.Account) == "Receita").Sum(p => p.Net);
            var expense = byMonth[month].Where(p => nature(p.Account) is "Despesa" or "Custo").Sum(p => p.Net);
            months.Add(new(month,income,expense));
            view.Lines.Add(new([month,Money(income),Money(expense),Money(income-expense)]));
        }
        var revenue = months.Sum(m => m.Income);
        var expenses = months.Sum(m => m.Expense);
        view.Totals.AddRange([new("Receitas",revenue),new("Despesas e custos",expenses),new("Resultado",revenue-expenses)]);
        view.Help = "Movimento por competência. A planilha e o CSV exportam a série mensal do período selecionado.";
        var top = postings.Where(p => p.Period == f.Month).GroupBy(p => p.Account)
            .Select(group => new AccountingMetric(accountName(group.Key),group.Sum(p => p.Credit+p.Debit)))
            .OrderByDescending(item => item.Value).ThenBy(item => item.Label).Take(5).ToArray();
        var entries = postings.Select(p=>p.Entry).DistinctBy(item => item.Row.Id).Reverse().Take(5)
            .Select(item => new AccountingActivity(item.Row.Id,item.Row.Name,companies.GetValueOrDefault(item["empresa"])?.Row.Name ?? "—",
                Date(item["data"]), item.Fields.ContainsKey("totalPartidas") ? item.Amount("totalPartidas") : item.Amount("valorDebito"))).ToArray();

        bool Selected(Item item) => Is(f.Company,item["empresa"]);
        bool InRange(Item item) => !Before(item["data"],f.Start) && !After(item["data"],f.End);
        var bankRows = (await LoadAsync(directory,"contas-bancarias",ct)).Where(Selected).ToArray();
        var accounts = bankRows.Select(item => item.Id).ToHashSet();
        var movements = (await LoadAsync(directory,"conciliacao",ct)).Where(Selected).Where(m => !After(m["data"],f.End)).ToArray();
        var cash = bankRows.Sum(item => item.Amount("inicial")) + movements.Where(m => accounts.Contains(m["contaBancaria"]))
            .Sum(m => m["tipo"] == "Débito" ? -m.Amount() : m["tipo"] == "Crédito" ? m.Amount() : 0);
        var titles = (await LoadAsync(directory,"financeiro",ct)).Where(Selected).Where(item => item.Row.State is not ("Liquidado" or "Compensado") && InRange(item)).ToArray();
        var pending = movements.Where(item => item.Row.State != "Conciliado" && InRange(item)).ToLookup(item => item["empresa"]);
        var obligations = (await LoadAsync(directory,"obrigacoes",ct)).Where(InRange).Where(item => item.Row.State != "Concluído").ToLookup(item => item["empresa"]);
        var invoices = (await LoadAsync(directory,"fiscal",ct)).Where(InRange).ToLookup(item => item["empresa"]);
        var clients = companies.Values.Where(item => Is(f.Company,item.Id)).Select(item =>
            new AccountingClient(item.Id,item.Row.Name,item["cnpj"],invoices[item.Id].Count(),obligations[item.Id].Count(),pending[item.Id].Count())).ToArray();
        var today = DateTime.Today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        view.Panel = new(months,clients,top,entries,cash,
            titles.Where(t => t["tipo"]=="A receber").Sum(t => t.Amount()-t.Amount("compensado")),
            titles.Where(t => t["tipo"]=="A pagar").Sum(t => t.Amount()-t.Amount("compensado")),titles.Count(t=>Before(t["data"],today)));
    }
}
