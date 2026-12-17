using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record OpticalFilter(string Key, string Label, string Kind, string Value, ExpansionOption[] Options);
public sealed record OpticalCard(string Key, string Label, string Value, string Note, string Url);
public sealed record OpticalPeriod(string Label, decimal Sales, int Count, string Url);
public sealed record OpticalLine(string? Url, string[] Cells);
public sealed record OpticalLink(string Url, string Text);

public sealed class OpticalView(string key, string label, string branch, DateOnly today)
{
    public string Key { get; } = key;
    public string Label { get; } = label;
    public string Branch { get; } = branch;
    public DateOnly Today { get; } = today;
    public OpticalWelcome? Welcome { get; internal set; }
    public List<OpticalFilter> Filters { get; } = [];
    public List<OpticalCard> Cards { get; } = [];
    public List<OpticalPeriod> Periods { get; } = [];
    public List<OpticalLink> Links { get; } = [];
    public decimal Goal { get; internal set; }
    public string[] Columns { get; internal set; } = [];
    public string Hint { get; internal set; } = "";
    public List<OpticalLine> Rows { get; } = [];
}

public static partial class ExpansionOpticalViews
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly string[] Reports = ["relatorio-vendas","produtos-vendidos","produtos-sem-giro",
        "relatorio-estoque","validade-produtos","aniversarios","receitas-vencidas","livro-receitas","relatorio-pagar",
        "relatorio-receber","extrato-financeiro","relatorio-caixas","fluxo-financeiro","resultado","relatorio-comissoes"];

    public static bool Supported(string key) => Reports.Contains(key) || key is "painel-loja" or "otica-exemplo" or "notificacoes"
        or "relatorios" or "producao" or "estoque" or "movimentos" or "vitrine" or "etiquetas" or "pdv";

    private sealed record Entry(Guid Id, string Name, string State, DateOnly Changed, Dictionary<string,string> Data)
    {
        public string Text(string field) => Data.GetValueOrDefault(field) ?? "";
        public decimal Num(string field) => Amount(Text(field));
        public DateOnly? Date(string field) => Parse(Text(field));
        public DateOnly Registered => Date("data") ?? Changed;
        public bool Active => (Data.GetValueOrDefault("status") ?? State)=="Ativo";
        public bool Open => State is "Em aberto" or "Parcial" && Num("saldo")>0;
        public string Link(string key) => key+"/"+Id;
        public List<Dictionary<string,string>> Items(string key) => Data.TryGetValue(key,out var json)
            ? JsonSerializer.Deserialize<List<Dictionary<string,string>>>(json) ?? [] : [];
    }

    private static DateOnly? Parse(string? text) => DateOnly.TryParseExact(text,"yyyy-MM-dd",Invariant,
        DateTimeStyles.None,out var date) ? date : null;
    private static decimal Amount(string? text) => decimal.TryParse(text,NumberStyles.Number,Invariant,out var value)?value:0m;
    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd",Invariant);
    private static string Day(DateOnly? date) => date?.ToString("dd/MM/yyyy",Invariant) ?? "—";
    private static string Money(decimal amount) => amount.ToString("C2",Br);
    private static string Qty(decimal amount) => amount.ToString("0.##",Br);

    private sealed class Store(ExpansionDirectory directory, string key, IReadOnlyDictionary<string,string> args)
    {
        private readonly Dictionary<string,Entry[]> sections = [];
        private readonly Dictionary<string,Entry> index = [];
        public DateOnly Today { get; } = DateOnly.FromDateTime(DateTime.Today);
        public OpticalView View { get; } = new(key,directory.Resolve(key).Label,directory.Access.Unit.Branch,DateOnly.FromDateTime(DateTime.Today));
        public bool Can(string page) => directory.Module.Resource(page) is { } resource &&
            ExpansionDirectory.MayRead(resource,"oticas",directory.Access.Unit);
        public Entry[] All(string source) => sections.GetValueOrDefault(source) ?? [];
        public string Name(string id) => index.GetValueOrDefault(id)?.Name ?? "—";
        public string Value(string field) => args.GetValueOrDefault(field)?.Trim() ?? "";
        public async Task LoadAsync(string[] kinds, CancellationToken ct)
        {
            // As permissões do relatório nunca dão acesso automático à ficha clínica, salarial ou financeira.
            var sources=kinds.Distinct().Where(source=>source!="equipe" && Can(source)).ToArray();
            var records=await directory.Db.ExpansionRecords.AsNoTracking().Where(row=>row.CompanyId==directory.Access.CompanyId
                && row.BranchId==directory.Access.BranchId && !row.Archived && sources.Contains(row.Kind))
                .OrderBy(row=>row.Name).ThenBy(row=>row.Id).ToListAsync(ct);
            foreach (var group in records.GroupBy(row=>row.Kind))
                sections[group.Key]=group.Select(row=>new Entry(row.Id,row.Name,row.State,DateOnly.FromDateTime(row.Changed.LocalDateTime),
                    ExpansionDirectory.Read(row))).ToArray();
            if (kinds.Contains("equipe"))
            {
                var employees=directory.Scope("equipe").AsNoTracking().Where(row=>!row.Archived);
                if (key=="relatorio-comissoes")
                {
                    var people=await employees.ToListAsync(ct);
                    sections["equipe"]=people.Select(row=>new Entry(row.Id,row.Name,row.State,default,
                        new() { ["comissao"]=ExpansionDirectory.Read(row).GetValueOrDefault("comissao")??"0" })).ToArray();
                }
                else
                {
                    var people=await employees.Select(row=>new {row.Id,row.Name,row.State}).ToListAsync(ct);
                    sections["equipe"]=people.Select(row=>new Entry(row.Id,row.Name,row.State,default,[])).ToArray();
                }
            }
            foreach (var item in sections.Values.SelectMany(list=>list)) index[item.Id.ToString()]=item;
        }
        public string Input(string name,string label,string kind="search",string fallback="")
        {
            var text=Value(name);
            if (text.Length>120) throw new InvalidData("Use até 120 caracteres por filtro.");
            if (text.Length==0) text=fallback;
            View.Filters.Add(new(name,label,kind,text,[]));
            return text;
        }
        public string Select(string name,string label,IEnumerable<ExpansionOption> values)
        {
            var options=values.ToArray();
            var value=Value(name);
            if (value!="" && !options.Any(o=>o.Value==value)) throw new InvalidData("Confira o filtro de "+label+".");
            View.Filters.Add(new(name,label,"select",value,options));
            return value;
        }
        public string Choice(string name,string label,params string[] values) =>
            Select(name,label,values.Select(option=>new ExpansionOption(option,option)));
        public string Reference(string name,string label,string source) =>
            Select(name,label,All(source).OrderBy(e=>e.Name).Select(e=>new ExpansionOption(e.Id.ToString(),e.Name)));
        public DateOnly Month()
        {
            var raw=Input("mes","Competência","month",Today.ToString("yyyy-MM",Invariant));
            if (Parse(raw+"-01") is not { Year: >= 1901 and <= 9998 } result)
                throw new InvalidData("Confira o mês de referência.");
            return result;
        }
        public (DateOnly? From,DateOnly? To) Range(DateOnly? start=null,DateOnly? end=null)
        {
            var raw=Input("de","De","date",start.HasValue?Iso(start.Value):"");
            var last=Input("ate","Até","date",end.HasValue?Iso(end.Value):"");
            var from=Parse(raw);
            var to=Parse(last);
            if (raw!="" && from is null || last!="" && to is null || from>to)
                throw new InvalidData("Confira o intervalo de datas.");
            return (from,to);
        }
        public void Link(string page,string? label=null)
        {
            if (Can(page)) View.Links.Add(new(page,label ?? directory.Module.Resource(page)!.Label));
        }
        public void Row(string? url,params string[] fields) => View.Rows.Add(new(url,fields));
        public void Card(string id,string title,string value,string note,string url) =>
            View.Cards.Add(new(id,title,value,note,url));
        public bool Matches(params string[] fields)
        {
            var q=Value("q");
            return q.Length==0 || fields.Any(field=>Br.CompareInfo.IndexOf(field,q,CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)>=0);
        }
    }

    private static bool InPeriod(DateOnly? day,(DateOnly? From, DateOnly? To) period) =>
        day.HasValue && (!period.From.HasValue || day>=period.From) && (!period.To.HasValue || day<=period.To);

    public static async Task<OpticalView> ReadAsync(ExpansionDirectory directory,string key,IReadOnlyDictionary<string,string> args,CancellationToken ct)
    {
        if (directory.Slug!="oticas" || !Supported(key)) throw new MissingRecord();
        var s=new Store(directory,key,args);
        switch (key)
        {
            case "otica-exemplo":
                Example(s);
                break;
            case "painel-loja":
            case "notificacoes":
                await s.LoadAsync(["vendas","metas","clientes","receitas","receber","pagar","produtos","estoque","ordens-servico","pos-venda","agenda","tarefas"],ct);
                Dashboard(s);
                if(key=="painel-loja")Welcome(s,await OpticalSetup.CurrentAsync(directory,ct));
                break;
            case "relatorios":
                foreach (var report in Reports) s.Link(report);
                s.View.Hint="Consulte, filtre e exporte as informações da unidade selecionada.";
                break;
            case "aniversarios":
            case "receitas-vencidas":
            case "livro-receitas":
            case "producao":
                string[] sources = key switch
                {
                    "aniversarios"=>["clientes"],
                    "receitas-vencidas"=>["clientes","receitas"],
                    "livro-receitas"=>["ordens-servico","clientes","receitas"],
                    _=>["ordens-servico","clientes","laboratorios"]
                };
                await s.LoadAsync(sources,ct);
                Appointments(s);
                break;
            case "relatorio-vendas":
            case "produtos-vendidos":
            case "produtos-sem-giro":
            case "relatorio-comissoes":
                await s.LoadAsync(key switch {
                    "relatorio-vendas"=>["vendas","equipe"],
                    "relatorio-comissoes"=>["vendas","equipe","equipes-comissao","regras-comissao","caixa","receber","produtos"],
                    _=>["vendas","produtos","grupos-produto","estoque"]
                },ct);
                SalesReport(s);
                break;
            case "relatorio-pagar":
            case "relatorio-receber":
            case "relatorio-caixas":
            case "extrato-financeiro":
            case "fluxo-financeiro":
            case "resultado":
                await s.LoadAsync(key switch {
                    "relatorio-pagar"=>["pagar","fornecedores","contas","plano-contas","tipos-documento"],
                    "relatorio-receber"=>["receber","clientes","contas","plano-contas","cobrancas-bancarias"],
                    "relatorio-caixas" or "extrato-financeiro"=>["caixa","sessoes-caixa","contas","plano-contas"],
                    _=>["caixa","receber","pagar","contas","plano-contas"]
                },ct);
                Finance(s);
                break;
            default:
                await s.LoadAsync(["produtos","estoque","movimentos","grupos-produto","fornecedores"],ct);
                Inventory(s);
                break;
        }
        return s.View;
    }
}
