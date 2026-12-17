using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Globalization;
using Tonni.Modules;

namespace Tonni.Application;

public static partial class ExpansionAccountingViews
{
    private sealed record Posting(Item Entry,string Account,decimal Debit,decimal Credit,string Parents,bool Subtotal = false)
    {
        public string Company => Entry["empresa"];
        public string Period => Entry["competencia"];
        public decimal Net => Debit - Credit;
    }

    private static IEnumerable<Posting> Postings(Item item)
    {
        yield return new(item,item["debito"],item.Amount("valorDebito"),0,item["superioresDebito"]);
        yield return new(item,item["credito"],0,item.Amount("valorCredito"),item["superioresCredito"]);
        if (!item.Fields.TryGetValue("partidas",out var json)) yield break;
        foreach (var fields in JsonSerializer.Deserialize<List<Dictionary<string,string>>>(json)!)
        {
            var amount = decimal.Parse(fields["valor"],CultureInfo.InvariantCulture);
            var debit = fields["tipo"] == "Débito";
            yield return new(item,fields["conta"],debit ? amount : 0,debit ? 0 : amount,fields["superiores"]);
        }
    }

    private static async Task LedgerAsync(ExpansionDirectory directory, AccountingView view,
        Dictionary<string,Item> companies, CancellationToken ct)
    {
        var filter = view.Filter;
        var accounts = (await LoadAsync(directory,"contas",ct)).OrderBy(a => a["codigo"]).ToDictionary(t => t.Id);
        view.Accounts = accounts.Values.Where(a => a.Row.State == "Ativo")
            .Select(a => new ExpansionOption(a.Id,ReferenceLabel("contas",a.Row.Name,a.Fields))).ToArray();
        string Nature(string account) => accounts.GetValueOrDefault(account)?["natureza"] ?? "Sem classificação";
        string Label(string account) => accounts.TryGetValue(account,out var found)
            ? ReferenceLabel("contas",found.Row.Name,found.Fields) : "Conta vinculada";
        string Company(string id) => companies.GetValueOrDefault(id)?.Row.Name ?? "Empresa";
        bool Result(Posting p) => Nature(p.Account) is "Receita" or "Despesa" or "Custo";
        bool Opening(Posting p) => Before(p.Entry["data"],filter.Start);
        var query = directory.Scope("lancamentos").AsNoTracking().Where(r => !r.Archived &&
            (r.State == "Estornado" || r.State == "Contabilizado" || r.State == "Contrapartida"));
        if (!string.IsNullOrEmpty(filter.Company)) query = query.Where(r => r.Data.Contains(filter.Company));
        var entries = (await query.ToListAsync(ct)).Select(row => new Item(row,ExpansionDirectory.Read(row)))
            .Where(item => Is(filter.Company,item["empresa"]) && !After(item["data"],filter.End))
            .OrderBy(item => item["data"]).ThenBy(item => item.Row.Changed).ThenBy(item => item.Row.Id).ToArray();
        if (view.Key is "diario" or "lancamentos")
        {
            view.Columns = ["Data","Empresa","Histórico","Documento","Centro","Conta de débito","Conta de crédito","Débito","Crédito","Situação"];
            decimal debit = 0,credit = 0;
            foreach (var item in entries.Where(r => !Before(r["data"],filter.Start)
                && Matches(filter.Search,r.Row.Name,r["documento"],r["centro"])))
            {
                var parts = Postings(item).ToArray();
                var dr = parts.Sum(p => p.Debit);
                var cr = parts.Sum(p => p.Credit);
                string Describe(bool isDebit) => string.Join(" / ",parts.Where(p => (p.Debit > 0) == isDebit)
                    .Select(p => Label(p.Account) + (parts.Length > 2 ? " · " + Money(p.Debit+p.Credit) : "")));
                debit += dr;
                credit += cr;
                view.Report.Add(new(item["data"]+" · "+item.Row.Name,dr,cr,dr-cr));
                view.Lines.Add(new([Date(item["data"]),Company(item["empresa"]),item.Row.Name,item["documento"],item["centro"],
                    Describe(true),Describe(false),Money(dr),Money(cr),item.Row.State],"lancamentos",item.Row.Id));
            }
            view.Totals.AddRange([new("Débitos",debit),new("Créditos",credit),new("Diferença",debit-credit)]);
            return;
        }
        var all = entries.SelectMany(Postings).ToArray();
        var period = all.Where(posting => !Opening(posting)).ToArray();
        switch (view.Key)
        {
            case "painel-contabil":
                await PanelAsync(directory,view,period,companies,Nature,Label,ct);
                return;
            case "razao":
                view.Columns = ["Conta","Empresa","Data","Histórico","Saldo anterior","Débito","Crédito","Saldo"];
                view.Help = "O saldo anterior inclui os movimentos anteriores ao início do período. O saldo segue a convenção débito menos crédito.";
                foreach (var group in all.Where(p => Is(filter.Account,p.Account)).GroupBy(p => (p.Company,p.Account))
                    .OrderBy(g => Company(g.Key.Company)).ThenBy(g => Label(g.Key.Account)))
                {
                    var running = group.Where(Opening).Sum(p => p.Net);
                    var shown = false;
                    foreach (var p in group.Where(p => !Opening(p)))
                    {
                        var previous = running;
                        running += p.Net;
                        view.Lines.Add(new([Label(p.Account),Company(p.Company),Date(p.Entry["data"]),p.Entry.Row.Name,
                            Money(previous),Money(p.Debit),Money(p.Credit),Money(running)],"lancamentos",p.Entry.Row.Id));
                        view.Report.Add(new(Label(p.Account)+" · "+p.Entry.Row.Name,p.Debit,p.Credit,running));
                        shown = true;
                    }
                    if (!shown && running != 0)
                        view.Lines.Add(new([Label(group.Key.Account),Company(group.Key.Company),"—","Saldo anterior",
                            Money(running),Money(0),Money(0),Money(running)]));
                }
                return;
            case "balanco":
                view.Columns = ["Empresa","Grupo","Conta","Saldo inicial","Movimento líquido","Saldo final"];
                view.Help = "Saldos acumulados até a data final. A coluna inicial reúne as operações anteriores ao período. O resultado acumulado ainda não transferido integra o lado do patrimônio.";
                decimal assets = 0,liabilities = 0;
                foreach (var firm in all.GroupBy(p => p.Company))
                {
                    foreach (var group in firm.GroupBy(p => Result(p) ? "" : p.Account).OrderBy(g => Label(g.Key)))
                    {
                        var result = group.Key.Length == 0;
                        var nature = result ? "Resultado acumulado" : Nature(group.Key);
                        var factor = nature == "Ativo" ? 1 : -1;
                        var initial = group.Where(Opening).Sum(p => p.Net)*factor;
                        var balance = group.Sum(p => p.Net)*factor;
                        if (nature == "Ativo") assets += balance;
                        else liabilities += balance;
                        view.Lines.Add(new([Company(firm.Key),nature,result ? "Receitas menos despesas e custos" : Label(group.Key),
                            Money(initial),Money(balance-initial),Money(balance)]));
                    }
                }
                view.Totals.AddRange([new("Ativo",assets),new("Passivo, patrimônio e resultado",liabilities),new("Diferença",assets-liabilities)]);
                return;
            case "encerramento":
                view.Columns = ["Empresa","Exercício","Receitas","Despesas e custos","Resultado","Meses fechados","Situação"];
                view.Help = "O exercício consta como fechado quando as doze competências estão fechadas. A consulta não gera lançamentos de encerramento.";
                var closures = (await LoadAsync(directory,"fechamentos",ct))
                    .Where(c => c.Row.State == "Fechado" && c["competencia"].StartsWith(filter.Year+"-",StringComparison.Ordinal))
                    .ToLookup(c => c["empresa"]);
                var byFirm = period.ToLookup(p => p.Company);
                foreach (var id in companies.Keys.Where(id => Is(filter.Company,id)))
                {
                    var revenue = -byFirm[id].Where(p => Nature(p.Account) == "Receita").Sum(p => p.Net);
                    var expense = byFirm[id].Where(p => Nature(p.Account) is "Despesa" or "Custo").Sum(p => p.Net);
                    var count = closures[id].Select(c => c["competencia"]).Distinct().Count();
                    view.Lines.Add(new([Company(id),filter.Year!,Money(revenue),Money(expense),Money(revenue-expense),
                        count+" / 12",count == 12 ? "Fechado" : "Em aberto"]));
                }
                return;
        }
        var income = view.Key == "dre";
        view.Columns = ["Empresa","Competência","Classificação","Conta","Débito","Crédito",income ? "Resultado" : "Saldo"];
        IEnumerable<Posting> postings;
        if (income)
        {
            postings = period.Where(Result);
            var revenue = -period.Where(p => Nature(p.Account) == "Receita").Sum(p => p.Net);
            var expenses = period.Where(p => Nature(p.Account) is "Despesa" or "Custo").Sum(p => p.Net);
            view.Totals.AddRange([new("Receitas",revenue),new("Despesas e custos",expenses),new("Resultado",revenue-expenses)]);
        }
        else
        {
            postings = period.Concat(period.SelectMany(p => p.Parents.Split(',',StringSplitOptions.RemoveEmptyEntries)
                .Select(parent => p with {Account=parent,Subtotal=true})));
            view.Help = "Movimentos por competência. Os subtotais seguem a hierarquia gravada no lançamento e ficam fora dos totais gerais.";
            view.Totals.AddRange([new("Débitos",period.Sum(p => p.Debit)),new("Créditos",period.Sum(p => p.Credit)),
                new("Diferença",period.Sum(p => p.Net))]);
        }
        foreach (var group in postings.GroupBy(p => (p.Company,p.Period,p.Account,p.Subtotal))
            .OrderBy(g => Company(g.Key.Company)).ThenBy(g => g.Key.Period).ThenBy(g => Label(g.Key.Account)))
        {
            var (firm,month,account,subtotal) = group.Key;
            var debit = group.Sum(p => p.Debit);
            var credit = group.Sum(p => p.Credit);
            var amount = income ? credit-debit : debit-credit;
            var suffix = subtotal ? " (subtotal)" : "";
            view.Lines.Add(new([Company(firm),month,Nature(account),Label(account)+suffix,Money(debit),Money(credit),Money(amount)]));
            view.Report.Add(new(Company(firm)+" · "+month+" · "+accounts.GetValueOrDefault(account)?.Row.Name+suffix,debit,credit,amount));
        }
    }
}
