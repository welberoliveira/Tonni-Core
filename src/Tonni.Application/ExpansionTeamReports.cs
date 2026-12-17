using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record TeamFilter(string Month="",string Person="",string Status="",string Role="",string Type="",string Origin="",
    string Start="",string End="",string Mode="",string Group="",string Search="",string Days="");
public sealed record TeamReport(string Key,TeamFilter Filter,ExpansionOption[] People,ExpansionOption[] Types,string[] Roles,
    Dictionary<string,string> Totals,List<TransportSection> Sections);

public static class ExpansionTeamReports
{
    private static readonly CultureInfo Br=CultureInfo.GetCultureInfo("pt-BR");
    private static string Iso(DateOnly d)=>d.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    private static string Day(string date)=>DateOnly.TryParseExact(date,"yyyy-MM-dd",out var d)?d.ToString("dd/MM/yyyy",Br):"—";
    private static string Money(decimal value)=>value.ToString("C2",Br);
    private sealed record Item(ExpansionRecord Row,Dictionary<string,string> Data)
    {
        public string this[string key]=>Data.GetValueOrDefault(key)??"";
        public string Id=>Row.Id.ToString();
        public string State=>Row.State;
        public string Path=>Row.Kind+"/"+Id;
        public decimal Number(string key)=>decimal.TryParse(this[key],NumberStyles.Number,CultureInfo.InvariantCulture,out var v)?v:0;
        public decimal Amount=>Number("valor");
    }

    public static bool Supports(string key)=>key is "painel-equipe" or "painel-comissoes" or "extrato-equipe";

    public static async Task<TeamReport> ReadAsync(ExpansionDirectory d,string key,TeamFilter input,CancellationToken ct)
    {
        if(d.Slug!="logistica" || !Supports(key)) throw new MissingRecord();
        d.Resolve(key);
        var today=DateOnly.FromDateTime(DateTime.Today);
        var f=input with {Month=input.Month==""?Iso(today)[..7]:input.Month,Search=input.Search.Trim(),
            Mode=input.Mode==""?"Mês":input.Mode,Days=input.Days==""?"30":input.Days,Group=input.Group==""?"Mês":input.Group};
        if(!DateOnly.TryParseExact(f.Month+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var month)
            || month.Year<2 || f.Search.Length>120 || f.Mode is not ("Mês" or "Intervalo" or "Ano" or "Todo o histórico")
            || f.Group is not ("Mês" or "Tipo" or "Pessoa" or "Situação") || f.Days is not ("7" or "30" or "90" or "Todas")
            || f.Status is not ("" or "Pendente" or "Aprovada" or "Paga" or "Cancelada" or "Estornada")
            || f.Origin is not ("" or "Emissão" or "Recebimento" or "Avulsa")) throw new InvalidData("Confira os filtros do relatório da equipe.");
        var start=Iso(month);
        var end=Iso(month.AddDays(DateTime.DaysInMonth(month.Year,month.Month)-1));
        if(f.Mode=="Ano"){ start=f.Month[..4]+"-01-01"; end=f.Month[..4]+"-12-31"; }
        if(f.Mode=="Todo o histórico"){start="0001-01-01";end="9999-12-31";}
        if(f.Mode=="Intervalo")
        {
            if(!DateOnly.TryParseExact(f.Start,"yyyy-MM-dd",out var from) || !DateOnly.TryParseExact(f.End,"yyyy-MM-dd",out var to) || from>to)
                throw new InvalidData("Confira início e fim do intervalo.");
            start=f.Start;
            end=f.End;
        }
        bool Within(string date)=>string.CompareOrdinal(date,start)>=0 && string.CompareOrdinal(date,end)<=0;
        async Task<Item[]> Load(string kind)=>(await d.Scope(kind).AsNoTracking().Where(r=>!r.Archived)
            .OrderBy(r=>r.Name).ThenBy(r=>r.Id).ToListAsync(ct)).Select(r=>new Item(r,ExpansionDirectory.Read(r))).ToArray();
        var staff=await Load("colaboradores-frota");
        var types=key=="painel-comissoes"?await Load("tipos-comissao"):[];
        var people=staff.ToDictionary(p=>p.Id);
        var roles=d.Resolve("colaboradores-frota").Fields.Single(x=>x.Key=="papel").Options!.Select(o=>o.Value).ToArray();
        if(f.Person!="" && !people.ContainsKey(f.Person) || f.Type!="" && types.All(t=>t.Id!=f.Type) ||
            f.Role!="" && !roles.Contains(f.Role)) throw new InvalidData("Confira a pessoa, o papel ou o tipo na filial.");
        bool Match(string value)=>value.Contains(f.Search,StringComparison.OrdinalIgnoreCase);
        bool Person(Item p)=> (f.Person=="" || f.Person==p.Id) && Match(string.Join(" ",p.Row.Name,p["codigo"],p["documento"],p["telefone"]));
        string Name(Item r)=>people.GetValueOrDefault(r["colaborador"])?.Row.Name??"—";
        var chosen=staff.Where(Person).ToArray();
        var ids=chosen.Select(p=>p.Id).ToHashSet();
        var report=new TeamReport(key,f,staff.Select(p=>new ExpansionOption(p.Id,p.Row.Name+" · "+p["codigo"])).ToArray(),
            types.Select(t=>new ExpansionOption(t.Id,t.Row.Name)).ToArray(),roles,[],[]);
        var totals=report.Totals;
        void Add(string title,string[] columns,IEnumerable<TransportRow> rows)=>report.Sections.Add(new(title,columns,rows.ToArray()));
        if(key=="painel-equipe")
        {
            var selected=chosen.Where(p=>f.Role=="" || p["papel"]==f.Role).ToArray();
            var duration=f.Days=="Todas"?0:int.Parse(f.Days,CultureInfo.InvariantCulture);
            var cutoff=duration==0?"0001-01-01":Iso(today.AddDays(1-duration));
            var earlier=duration==0?cutoff:Iso(today.AddDays(1-2*duration));
            var included=selected.Select(p=>p.Id).ToHashSet();
            var reviews=(await Load("avaliacoes-equipe")).Where(a=>included.Contains(a["colaborador"]) &&
                string.CompareOrdinal(a["data"],earlier)>=0).ToArray();
            var current=reviews.Where(a=>string.CompareOrdinal(a["data"],cutoff)>=0).ToArray();
            var byPerson=current.ToLookup(a=>a["colaborador"]);
            var previous=reviews.Where(a=>string.CompareOrdinal(a["data"],cutoff)<0).ToLookup(a=>a["colaborador"]);
            string Score(Item[] rows)=>rows.Length==0?"—":
                (100m*(rows.Count(a=>a.Number("nota")>=9)-rows.Count(a=>a.Number("nota")<=6))/rows.Length).ToString("N0",Br);
            totals["Colaboradores"]=selected.Length.ToString();
            foreach(var state in new[]{"Ativo","Férias","Afastado","Inativo"})
                totals[state]=selected.Count(p=>p.State==state).ToString();
            totals["Ingressos do mês"]=selected.Count(p=>p["admissao"].StartsWith(f.Month,StringComparison.Ordinal)).ToString();
            totals["Aniversários do mês"]=selected.Count(p=>p["nascimento"].Length==10 && p["nascimento"].Substring(5,2)==f.Month[5..]).ToString();
            totals["Documentos vencidos"]=selected.Count(p=>p["validade"]!="" && string.CompareOrdinal(p["validade"],Iso(today))<0).ToString();
            totals["Avaliações"]=current.Length.ToString();
            totals["NPS"]=Score(current);
            var ranking=selected.Select(p=>new {Person=p,Ratings=byPerson[p.Id].ToArray(),Previous=previous[p.Id].ToArray()})
                .Where(r=>r.Ratings.Length>0).OrderByDescending(r=>r.Ratings.Average(a=>a.Number("nota"))).ThenByDescending(r=>r.Ratings.Length);
            Add("Classificação da equipe",["Colaborador","Papel","Média","Avaliações","NPS","Variação da média"],ranking.Select(r=>{
                var avg=r.Ratings.Average(a=>a.Number("nota"));
                var trend=r.Previous.Length==0?"—":(avg-r.Previous.Average(a=>a.Number("nota"))).ToString("+0.00;-0.00;0.00",Br);
                return new TransportRow([r.Person.Row.Name,r.Person["papel"],avg.ToString("N2",Br),r.Ratings.Length.ToString(),
                    Score(r.Ratings),trend],r.Person.Path);
            }));
            Add("Avaliações",["Referência","Colaborador","Data","Nota"],current.OrderByDescending(a=>a["data"])
                .Select(a=>new TransportRow([a.Row.Name,Name(a),Day(a["data"]),a["nota"]],a.Path)));
            Add("Equipe",["Nome","Matrícula","Papel","Ingresso","Validade","Situação"],selected.Select(p=>
                new TransportRow([p.Row.Name,p["codigo"],p["papel"],Day(p["admissao"]),Day(p["validade"]),p.State],p.Path)));
            return report;
        }
        if(key=="extrato-equipe")
        {
            var carriers=(await Load("transportadoras")).ToDictionary(t=>t.Id,t=>t.Row.Name);
            var advances=(await Load("vales-frota")).Where(a=>ids.Contains(a["colaborador"]) && Within(a["data"])).ToArray();
            var settlements=(await Load("acertos-equipe")).Where(a=>ids.Contains(a["colaborador"]) && Within(a["fim"])).ToArray();
            var partners=f.Person==""?(await Load("pagamentos-parceiros")).Where(a=>Within(a["vencimento"]) &&
                Match(a.Row.Name+" "+a["referencia"]+" "+carriers.GetValueOrDefault(a["transportadora"]))).ToArray():[];
            totals["Vales em aberto"]=Money(advances.Where(a=>a.State=="Liberado").Sum(a=>a.Amount));
            totals["Acertos a pagar"]=Money(settlements.Where(a=>a.State=="Fechado" && a.Amount>0).Sum(a=>a.Amount));
            totals["A devolver à empresa"]=Money(-settlements.Where(a=>a.State=="Fechado" && a.Amount<0).Sum(a=>a.Amount));
            if(f.Person=="") totals["Parceiros a pagar"]=Money(partners.Where(a=>a.State=="Pendente").Sum(a=>a.Amount));
            Add("Adiantamentos",["Vale","Colaborador","Data","Referência","Situação","Valor","Acerto"],advances.Select(a=>
                new TransportRow([a.Row.Name,Name(a),Day(a["data"]),a["referencia"],a.State,Money(a.Amount),a["acertoNome"]],a.Path)));
            Add("Acertos da equipe",["Acerto","Colaborador","Início","Fim","Comissões","Vales","Saldo","Situação","Baixa"],settlements.Select(a=>
                new TransportRow([a.Row.Name,Name(a),Day(a["inicio"]),Day(a["fim"]),Money(a.Number("bruto")),Money(a.Number("vales")),
                    Money(a.Amount),a.State,Day(a["pagamento"])],a.Path)));
            if(f.Person=="") Add("Transportadoras parceiras",["Pagamento","Parceiro","Referência","Vencimento","Valor","Situação","Baixa"],
                partners.Select(a=>new TransportRow([a.Row.Name,carriers.GetValueOrDefault(a["transportadora"])??"—",a["referencia"],
                    Day(a["vencimento"]),Money(a.Amount),a.State,Day(a["pagamento"])],a.Path)));
            return report;
        }

        var history=(await Load("comissoes-frota")).Where(a=>ids.Contains(a["colaborador"]) &&
            (f.Role=="" || f.Role==a["papel"]) && (f.Status=="" || f.Status==a.State) &&
            (f.Type=="" || f.Type==a["tipoComissao"]) && (f.Origin=="" || f.Origin==a["origem"]))
            .OrderByDescending(a=>a["data"]).ThenByDescending(a=>a.Row.Changed).ToArray();
        var rows=history.Where(a=>Within(a["data"])).ToArray();
        var active=rows.Where(a=>a.State is not ("Cancelada" or "Estornada")).ToArray();
        var total=active.Sum(a=>a.Amount);
        totals["Comissões vigentes"]=Money(total);
        foreach(var state in new[]{"Pendente","Aprovada","Paga","Cancelada","Estornada"})
            totals[state]=Money(rows.Where(a=>a.State==state).Sum(a=>a.Amount));
        totals["Disponível para acerto"]=Money(active.Where(a=>a.State=="Aprovada" && a["acerto"]=="").Sum(a=>a.Amount));
        string Group(Item a)=>f.Group switch{
            "Pessoa"=>a["colaborador"],"Situação"=>a.State,"Tipo"=>a["tipoComissao"],_=>a["data"][..7]};
        string Caption(Item a)=>f.Group switch{
            "Pessoa"=>Name(a),"Tipo"=>a["tipoNome"],_=>Group(a)};
        Add("Consolidado por "+f.Group.ToLower(Br),[f.Group,"Quantidade","Total","Média"],
            rows.GroupBy(Group).OrderBy(g=>Caption(g.First())).Select(g=>new TransportRow(
                [Caption(g.First()),g.Count().ToString(),Money(g.Sum(a=>a.Amount)),Money(g.Average(a=>a.Amount))])));
        TransportRow PersonLine(IGrouping<string,Item> g)
        {
            var sum=g.Sum(a=>a.Amount);
            return new([Name(g.First()),g.Count().ToString(),Money(sum),Money(g.Average(a=>a.Amount)),total==0?"—":(sum/total).ToString("P1",Br)],
                "colaboradores-frota/"+g.Key);
        }
        var rankingRows=active.GroupBy(a=>a["colaborador"]).OrderByDescending(g=>g.Sum(a=>a.Amount)).Select(PersonLine).ToArray();
        string[] cols=["Pessoa","Quantidade","Total","Média","Participação"];
        Add("Dez maiores comissões por pessoa",cols,rankingRows.Take(10));
        Add("Todas as pessoas com comissões vigentes",cols,rankingRows);
        var months=history.Where(a=>a.State is not ("Estornada" or "Cancelada")).ToLookup(a=>a["data"][..7]);
        Add("Evolução das comissões vigentes",["Mês","Quantidade","Total"],Enumerable.Range(0,f.Mode=="Ano"?12:6).Select(i=>{
            var m=f.Mode=="Ano"?new DateOnly(month.Year,i+1,1):month.AddMonths(i-5);
            var period=months[Iso(m)[..7]];
            return new TransportRow([m.ToString("MM/yyyy",Br),period.Count().ToString(),Money(period.Sum(a=>a.Amount))]);
        }));
        Add("Por tipo",["Tipo","Quantidade","Total"],rows.GroupBy(a=>a["tipoComissao"]).Select(g=>new TransportRow(
            [g.First()["tipoNome"],g.Count().ToString(),Money(g.Sum(a=>a.Amount))])));
        Add("Por situação",["Situação","Quantidade","Total"],rows.GroupBy(a=>a.State).Select(g=>new TransportRow(
            [g.Key,g.Count().ToString(),Money(g.Sum(a=>a.Amount))])));
        Add("Comissões detalhadas",["Comissão","Data","Colaborador","Papel","Tipo","Origem","Base","Valor","Situação","Acerto"],
            rows.Select(a=>new TransportRow([a.Row.Name,Day(a["data"]),a["pessoa"],a["papel"],a["tipoNome"],a["origem"],
                Money(a.Number("base")),Money(a.Amount),a.State,a["acertoNome"]],a.Path)));
        return report;
    }
}
