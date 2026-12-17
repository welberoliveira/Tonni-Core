using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record AccountingFilter(string? Company = null, string? Start = null, string? End = null,
    string? Bank = null, string? Account = null, string? Type = null, string? Status = null, string? Search = null, string? Year = null,
    string? Month = null,string? Months = null);

public sealed record AccountingLine(string[] Cells, string? Kind = null, Guid? Id = null, bool Editable = false);
public sealed record AccountingMetric(string Label, decimal Value);
public sealed class AccountingView(string key, AccountingFilter filter)
{
    public string Key => key;
    public AccountingFilter Filter => filter;
    public string[] Columns { get; set; } = [];
    public List<AccountingLine> Lines { get; } = [];
    public List<AccountingMetric> Totals { get; } = [];
    public List<ExpansionReportRow> Report { get; } = [];
    public AccountingPanel? Panel { get; set; }
    public IReadOnlyList<ExpansionOption> Companies { get; set; } = [];
    public IReadOnlyList<ExpansionOption> Banks { get; set; } = [];
    public IReadOnlyList<ExpansionOption> Accounts { get; set; } = [];
    public string[] Types { get; set; } = [];
    public string[] Statuses { get; set; } = [];
    public string Help { get; set; } = "";
}

public static partial class ExpansionAccountingViews
{
    private sealed record Item(ExpansionRecord Row, Dictionary<string,string> Fields)
    {
        public string this[string field] => Fields.GetValueOrDefault(field) ?? "";
        public string Id => Row.Id.ToString();
        public decimal Amount(string field = "valor") => decimal.TryParse(this[field],NumberStyles.Number,CultureInfo.InvariantCulture,out var n) ? n : 0;
    }

    private static readonly CultureInfo Brazil = CultureInfo.GetCultureInfo("pt-BR");
    public static string Money(decimal number) => number.ToString("C2",Brazil);
    private static string Date(string value) => DateOnly.TryParseExact(value,"yyyy-MM-dd",CultureInfo.InvariantCulture,
        DateTimeStyles.None,out var day) ? day.ToString("dd/MM/yyyy",Brazil) : "—";
    private static bool Is(string? filter,string value) => string.IsNullOrWhiteSpace(filter) || filter == value;
    private static bool After(string date,string? limit) => !string.IsNullOrWhiteSpace(limit) && string.CompareOrdinal(date,limit) > 0;
    private static bool Before(string date,string? limit) => !string.IsNullOrWhiteSpace(limit) && string.CompareOrdinal(date,limit) < 0;
    private static bool Matches(string? query, params string[] values) => string.IsNullOrWhiteSpace(query)
        || values.Any(value => Brazil.CompareInfo.IndexOf(value,query.Trim(),CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreCase) >= 0);

    public static bool Supported(string key) => key is "terceiros" or "financeiro" or "contas-bancarias" or "conciliacao" or "lancamentos" or "painel-contabil"
        or "relatorio-impostos" or "encerramento" or "diario" or "razao" or "dre" or "balancete" or "balanco" or "relatorios-contabeis";

    private static async Task<Item[]> LoadAsync(ExpansionDirectory directory,string kind,CancellationToken ct)
    {
        var rows = await directory.Scope(kind).AsNoTracking().Where(row => !row.Archived).ToListAsync(ct);
        return rows.Select(r => new Item(r,ExpansionDirectory.Read(r))).ToArray();
    }

    public static string ReferenceLabel(string key,string name,Dictionary<string,string> fields) => key switch
    {
        "contas" => fields.GetValueOrDefault("codigo") + " · " + name,
        "contas-bancarias" => string.Join(" · ",new[] {name,fields.GetValueOrDefault("agencia"),fields.GetValueOrDefault("numero")}
            .Where(x => !string.IsNullOrWhiteSpace(x))),
        "empresas" => name + " · " + fields.GetValueOrDefault("cnpj"),
        "financeiro" or "conciliacao" => name + " · " + fields.GetValueOrDefault("tipo") + " · " + Date(fields.GetValueOrDefault("data") ?? ""),
        _ => name
    };

    public static async Task<IReadOnlyList<ExpansionOption>> MatchesAsync(ExpansionDirectory directory,ExpansionDetail detail,CancellationToken ct)
    {
        if (directory.Slug != "contabilidade") throw new MissingRecord();
        directory.Resolve("financeiro");
        var current = detail.Fields;
        var entries = await LoadAsync(directory,"financeiro",ct);
        return entries.Where(item => item.Row.State == "Liquidado" && item["conciliacao"] == ""
                && item["empresa"] == current["empresa"] && item.Amount()-item.Amount("compensado") == decimal.Parse(current["valor"],CultureInfo.InvariantCulture)
                && item["tipo"] == (current.GetValueOrDefault("tipo") == "Débito" ? "A pagar" : "A receber"))
            .OrderBy(item => item["liquidacao"]).Select(item => new ExpansionOption(item.Id,
                item.Row.Name + " · " + Date(item["liquidacao"]) + " · " + Money(item.Amount()-item.Amount("compensado")))).ToArray();
    }

    public static async Task<AccountingView> ReadAsync(ExpansionDirectory directory,string key,AccountingFilter filter,CancellationToken ct)
    {
        if (directory.Slug != "contabilidade" || !Supported(key)) throw new MissingRecord();
        var resource = directory.Resolve(key);
        if (key != "conciliacao") filter = filter with { Bank = null };
        if (key is not ("terceiros" or "conciliacao" or "financeiro")) filter = filter with {Type=null,Status=null};
        if (key is not ("lancamentos" or "diario" or "financeiro" or "contas-bancarias" or "conciliacao" or "terceiros" or "relatorio-impostos"))
            filter = filter with { Search=null };
        if (key is "contas-bancarias" or "terceiros") filter = filter with { Start=null,End=null };
        if (key == "painel-contabil") filter = PanelPeriod(filter);
        if (key == "encerramento")
        {
            var year = string.IsNullOrEmpty(filter.Year) ? DateTime.Today.Year.ToString(CultureInfo.InvariantCulture) : filter.Year;
            if (year.Length != 4 || !year.All(char.IsAsciiDigit)) throw new InvalidData("Informe o ano do exercício.");
            filter = filter with { Year=year,Start=year+"-01-01",End=year+"-12-31" };
        }
        foreach (var date in new[] { filter.Start,filter.End })
            if (!string.IsNullOrEmpty(date) && !DateOnly.TryParseExact(date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _))
                throw new InvalidData("Confira as datas informadas.");
        if (filter.Start?.Length > 0 && After(filter.Start,filter.End)) throw new InvalidData("A data inicial deve anteceder ou coincidir com a final.");
        var view = new AccountingView(key,filter);
        var companies = (await LoadAsync(directory,"empresas",ct)).OrderBy(item => item.Row.Name).ToDictionary(r => r.Id);
        view.Companies = companies.Values.Select(r => new ExpansionOption(r.Id,ReferenceLabel("empresas",r.Row.Name,r.Fields))).ToArray();
        string Company(Item item) => companies.GetValueOrDefault(item["empresa"])?.Row.Name ?? "—";
        bool InPeriod(string date) => !Before(date,filter.Start) && !After(date,filter.End);
        bool Include(Item item) => Is(filter.Company,item["empresa"]) && Is(filter.Type,item["tipo"]);
        void Add(Item item,params string[] cells) => view.Lines.Add(new(cells,key,item.Row.Id,directory.MayManage(resource,ExpansionDirectory.ToSummary(item.Row))));
        if (key == "relatorios-contabeis") return view;
        if (key is "balancete" or "razao" or "diario" or "dre" or "balanco" or "encerramento" or "lancamentos" or "painel-contabil")
        {
            await LedgerAsync(directory,view,companies,ct);
            return view;
        }
        if (key == "relatorio-impostos")
        {
            view.Columns = ["Empresa","Competência","Imposto","Vencimento","Base","Alíquota","Deduções","Apurado","Obrigação"];
            var obligations = (await LoadAsync(directory,"obrigacoes",ct)).ToDictionary(r => r.Id);
            var taxes = (await LoadAsync(directory,"impostos",ct)).Where(t => t.Row.State == "Apurado" && Is(filter.Company,t["empresa"])
                && InPeriod(t["vencimento"]) && Matches(filter.Search,t.Row.Name,Company(t))).OrderBy(t => t["vencimento"]).ToArray();
            foreach (var tax in taxes)
            {
                var task = obligations.GetValueOrDefault(tax["obrigacao"]);
                view.Lines.Add(new([Company(tax),tax["competencia"],tax.Row.Name,Date(tax["vencimento"]),Money(tax.Amount("base")),
                    tax.Amount("aliquota").ToString("0.####",Brazil)+"%",Money(tax.Amount("deducao")),Money(tax.Amount()),task?.Row.State ?? "—"],
                    "impostos",tax.Row.Id));
            }
            view.Totals.Add(new("Total apurado",taxes.Sum(item => item.Amount())));
            view.Help = "Apurações confirmadas por data de vencimento. As bases, alíquotas e deduções são informadas pela equipe.";
            return view;
        }
        if (key == "terceiros")
        {
            view.Types = ["Cliente","Fornecedor","Ambos"];
            view.Columns = ["Nome","CPF ou CNPJ","Tipo","Telefone","Cidade","UF","Empresa"];
            foreach (var item in (await LoadAsync(directory,key,ct)).Where(t => Is(filter.Company,t["empresa"])
                && (Is(filter.Type,t["tipo"]) || t["tipo"] == "Ambos") && Matches(filter.Search,t.Row.Name,t["fantasia"],t["documento"],t["email"]))
                .OrderBy(t => t.Row.Name))
                Add(item,item.Row.Name,item["documento"],item["tipo"],item["telefone"],item["cidade"],item["uf"],Company(item));
            return view;
        }
        if (key == "financeiro")
        {
            view.Types = ["A pagar","A receber"];
            view.Statuses = ["Em aberto","Vencido","Parcial","Compensado","Liquidado"];
            view.Columns = ["Título","Empresa","Terceiro","Tipo","Vencimento","Valor","Situação","Liquidação","Compensado","Saldo"];
            var parties = (await LoadAsync(directory,"terceiros",ct)).ToDictionary(t => t.Id,t => t.Row.Name);
            var today = DateTime.Today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
            var totals = view.Statuses.ToDictionary(state => state,_ => 0m);
            foreach (var item in (await LoadAsync(directory,key,ct)).Where(t => Include(t) && InPeriod(t["data"])).OrderBy(t => t["data"]))
            {
                var party = parties.GetValueOrDefault(item["terceiro"],"—");
                var paid=item.Amount("compensado");
                var outstanding=item.Row.State=="Liquidado"?0:item.Amount()-paid;
                var state = item.Row.State is "Liquidado" or "Compensado" ? item.Row.State :
                    Before(item["data"],today) ? "Vencido" : paid>0?"Parcial":"Em aberto";
                if (!Is(filter.Status,state) || !Matches(filter.Search,item.Row.Name,item["documento"],party,Company(item))) continue;
                Add(item,item.Row.Name,Company(item),party,item["tipo"],Date(item["data"]),Money(item.Amount()),state,Date(item["liquidacao"]),
                    Money(paid),Money(outstanding));
                totals[state] += state=="Liquidado"?item.Amount()-paid:state=="Compensado"?0:outstanding;
                totals["Compensado"]+=paid;
            }
            foreach (var pair in totals) view.Totals.Add(new(pair.Key,pair.Value));
            view.Help = "O período considera o vencimento. Os saldos descontam a compensação. O total liquidado considera apenas o restante pago ou recebido.";
            return view;
        }
        var banks = (await LoadAsync(directory,"contas-bancarias",ct)).Where(b => Is(filter.Company,b["empresa"])).OrderBy(b => b.Row.Name).ToArray();
        var byBank = banks.ToDictionary(t => t.Id);
        string Label(Item bank) => ReferenceLabel("contas-bancarias",bank.Row.Name,bank.Fields);
        view.Banks = banks.Select(b => new ExpansionOption(b.Id,Label(b)+" · "+Company(b))).ToArray();
        var transactions = (await LoadAsync(directory,"conciliacao",ct)).Where(m => Is(filter.Company,m["empresa"]) &&
            Is(filter.Bank,m["contaBancaria"]) && !After(m["data"],filter.End)).OrderBy(m => m["data"]).ThenBy(m => m.Row.Id).ToArray();
        decimal Signed(Item row) => row["tipo"] == "Débito" ? -row.Amount() : row["tipo"] == "Crédito" ? row.Amount() : 0;
        var balances = banks.ToDictionary(b => b.Id,b => b.Amount("inicial"));
        foreach (var movement in transactions)
            if (balances.ContainsKey(movement["contaBancaria"])) balances[movement["contaBancaria"]] += Signed(movement);
        if (key == "contas-bancarias")
        {
            view.Columns = ["Banco","Agência","Conta","Tipo","Empresa","Saldo inicial","Saldo atual"];
            view.Help = "O saldo atual inclui todos os movimentos ativos do extrato, conciliados ou pendentes.";
            foreach (var item in banks.Where(t => Matches(filter.Search,t.Row.Name,t["codigo"],t["agencia"],t["numero"],Company(t))))
                Add(item,item.Row.Name,item["agencia"],item["numero"],item["tipo"],Company(item),Money(item.Amount("inicial")),Money(balances[item.Id]));
            return view;
        }
        view.Columns = ["Movimento","Data","Conta","Empresa","Tipo","Valor","Situação","Identificador"];
        view.Types = ["Crédito","Débito"];
        view.Statuses = ["Pendente","Conciliado"];
        decimal incoming = 0, outgoing = 0;
        foreach (var item in transactions.Where(t => Include(t) && InPeriod(t["data"])))
        {
            var state = item.Row.State == "Conciliado" ? "Conciliado" : "Pendente";
            if (!Is(filter.Status,state) || !Matches(filter.Search,item.Row.Name,item["identificador"],Company(item))) continue;
            var bank = byBank.GetValueOrDefault(item["contaBancaria"]);
            Add(item,item.Row.Name,Date(item["data"]),bank is null ? item["banco"] : Label(bank),Company(item),item["tipo"],
                Money(item.Amount()),state,item["identificador"]);
            if (Signed(item) > 0) incoming += item.Amount();
            if (Signed(item) < 0) outgoing += item.Amount();
        }
        view.Totals.Add(new("Créditos exibidos",incoming));
        view.Totals.Add(new("Débitos exibidos",outgoing));
        if (filter.Bank is { } id && balances.TryGetValue(id,out var balance)) view.Totals.Add(new("Saldo até o fim do período",balance));
        view.Help = "O saldo soma todos os movimentos da conta até a data final. Os filtros de texto, situação e tipo alteram apenas os totais exibidos. Cadastros anteriores sem tipo ficam fora dos saldos.";
        return view;
    }
}
