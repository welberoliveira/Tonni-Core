using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;
using static Tonni.Application.ExpansionDirectory;

namespace Tonni.Application;

public sealed record OrderFilter(string? Search=null,string? Start=null,string? End=null,string? Area=null,
    string? Status=null,string? Type=null,string? Mode=null);

public sealed record LogisticsCard(Guid Id,string Kind,string Name,string Code,string Party,string Reference,
    string Type,string Priority,string State,string Deadline,decimal Amount,bool Late)
{
    public string Link=>Kind+"/"+Id;
    public string Label=>Kind switch{"ordens-oficina"=>"Oficina","ordens-transporte"=>"Transporte",_=>"Catálogo"};
    public string[] Cells=>[Code,Name,Label,Party,Reference,Type,Priority,State,Deadline,
        Amount.ToString("C2",CultureInfo.GetCultureInfo("pt-BR")),Late?"Sim":"Não"];
}

public sealed record LogisticsOrderBoard(OrderFilter Filter,Dictionary<string,string> Indicators,List<LogisticsCard> Rows)
{
    private static readonly CultureInfo Br=CultureInfo.GetCultureInfo("pt-BR");
    public bool Catalog=>Filter.Area=="servicos-oficina";
    public string[] Titles=>Catalog?["Código","Serviço","Origem","Aplicação","Unidade","Categoria","Promoção","Situação",
        "Vencimento","Preço atual","Expirada"]:["Comanda","Ordem","Área","Cliente","Placa ou trecho","Tipo","Prioridade","Situação","Previsão","Valor","Em atraso"];
    public static readonly string[] States=["Orçamento","Aguardando aprovação","Aprovada","Reprovada","Em andamento",
        "Aguardando peças","Terminada","Entregue","Faturado","Cancelada","Ativo","Inativo","Excluída"];
    public static readonly string[] Types=["Particular","Garantia","Seguro","Frota","Cortesia","Revenda","Garantia e cortesia",
        "Mecânica","Elétrica","Diagnóstico","Transporte","Outros"];

    private sealed record Person(string Name,string Document);
    private static async Task<Dictionary<string,Person>> NamesAsync(ExpansionDirectory d,string kind,CancellationToken ct)
    {
        var rows=await d.Scope(kind).AsNoTracking().Where(r=>!r.Archived).ToListAsync(ct);
        return rows.ToDictionary(r=>r.Id.ToString(),r=>new Person(r.Name,Read(r).GetValueOrDefault("documento")??""));
    }

    private static bool Matches(ExpansionRecord row,Dictionary<string,string> data,Dictionary<string,Person> clients,
        Dictionary<string,Person> staff,string term)
    {
        if(term=="")return true;
        bool Has(string? s)=>s!=null && Br.CompareInfo.IndexOf(s,term,CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)>=0;
        if(Has(row.Name) || Has(row.State))return true;
        foreach(var key in new[]{"comanda","codigo","area","categoria","placa","marca","origem","destino","contato","entrada","tipo","descricao"})
            if(Has(data.GetValueOrDefault(key))) return true;
        if(Has(LogisticsOrders.Stamp(data.GetValueOrDefault("entrada"))))return true;
        if(clients.TryGetValue(data.GetValueOrDefault("depositante")??"",out var person) &&
            (Has(person.Name) || Has(person.Document) || term.All(char.IsAsciiDigit) && Has(string.Concat(person.Document.Where(char.IsAsciiDigit)))))return true;
        if(Has(staff.GetValueOrDefault(data.GetValueOrDefault("tecnico")??"")?.Name))return true;
        return LogisticsOrders.Lines(data).Any(line=>Has(line.Name));
    }

    internal static async Task<Guid[]> MatchingAsync(ExpansionDirectory d,IQueryable<ExpansionRecord> query,string term,CancellationToken ct)
    {
        d.Resolve("painel-ordens");
        var clients=await NamesAsync(d,"depositantes",ct);
        var staff=await NamesAsync(d,"colaboradores-frota",ct);
        return (await query.ToListAsync(ct)).Where(r=>Matches(r,Read(r),clients,staff,term)).Select(r=>r.Id).ToArray();
    }

    public static async Task<LogisticsOrderBoard> ReadAsync(ExpansionDirectory d,OrderFilter filter,CancellationToken ct)
    {
        if(d.Slug!="logistica") throw new MissingRecord();
        d.Resolve("painel-ordens");
        static bool Date(string? value)=>string.IsNullOrEmpty(value) || DateOnly.TryParseExact(value,"yyyy-MM-dd",out _);
        if(!Date(filter.Start) || !Date(filter.End) || !string.IsNullOrEmpty(filter.End) && string.CompareOrdinal(filter.Start,filter.End)>0 ||
            filter.Area is not (null or "" or "ordens-oficina" or "ordens-transporte" or "servicos-oficina") ||
            filter.Mode is not (null or "" or "tabela" or "cartoes" or "kanban") || filter.Search?.Length>120 ||
            !string.IsNullOrEmpty(filter.Status) && !States.Contains(filter.Status) ||
            !string.IsNullOrEmpty(filter.Type) && !Types.Contains(filter.Type))
            throw new InvalidData("Confira o período, a busca, a área e os filtros das ordens.");
        var board=new LogisticsOrderBoard(filter,[],[]);
        var catalog=board.Catalog;
        decimal toBill=0;
        var clients=await NamesAsync(d,"depositantes",ct);
        var staff=await NamesAsync(d,"colaboradores-frota",ct);
        var now=DateTime.Now;
        var deleted=filter.Status=="Excluída";
        string[] kinds=string.IsNullOrEmpty(filter.Area)?["ordens-oficina","ordens-transporte"]:[filter.Area];
        foreach(var kind in kinds)
        {
            d.Resolve(kind);
            var source=await d.Scope(kind).AsNoTracking().Where(r=>r.Archived==deleted).OrderByDescending(r=>r.Changed).ToListAsync(ct);
            foreach(var row in source)
            {
                if(!deleted && !string.IsNullOrEmpty(filter.Status) && row.State!=filter.Status)continue;
                var data=Read(row);
                string Val(string k,string missing="")=>data.GetValueOrDefault(k)??missing;
                decimal Amount(string k)=>decimal.Parse(data[k],CultureInfo.InvariantCulture);
                var day=catalog?row.Changed.LocalDateTime.ToString("yyyy-MM-dd"):data["entrada"][..10];
                if(!string.IsNullOrEmpty(filter.Start) && string.CompareOrdinal(day,filter.Start)<0 ||
                    !string.IsNullOrEmpty(filter.End) && string.CompareOrdinal(day,filter.End)>0)continue;
                var type=Val(catalog?"categoria":"tipo","Outros");
                if(!string.IsNullOrEmpty(filter.Type) && !(filter.Type=="Garantia e cortesia"?type is "Garantia" or "Cortesia":type==filter.Type))continue;
                if(!Matches(row,data,clients,staff,filter.Search?.Trim()??""))continue;
                var status=deleted?"Excluída":row.State;
                if(catalog)
                {
                    var offer=DateOnly.TryParseExact(Val("ate"),"yyyy-MM-dd",out var expiry);
                    var expired=offer && expiry<DateOnly.FromDateTime(now);
                    var current=offer && !expired;
                    board.Rows.Add(new(row.Id,kind,row.Name,data["codigo"],data["area"],data["unidade"],type,
                        current?"Vigente":expired?"Expirada":"—",status,offer?expiry.ToString("dd/MM/yyyy"):"—",
                        Amount(current?"promocao":"preco"),expired));
                    continue;
                }
                if(status=="Entregue" && Val("pagamento")=="Fatura mensal") toBill+=Amount("valor");
                var late=status is not ("Excluída" or "Cancelada" or "Reprovada" or "Entregue" or "Faturado") &&
                    LogisticsOrders.Parse(Val("previsao"),out var due) && due<now;
                var party=clients.GetValueOrDefault(Val("depositante"))?.Name??(data.ContainsKey("depositante")?"Cliente arquivado":"Consumidor final");
                board.Rows.Add(new(row.Id,kind,row.Name,data["comanda"],party,
                    kind=="ordens-transporte"?data["origem"]+" → "+data["destino"]:Val("placa","—"),
                    type,data["prioridade"],status,LogisticsOrders.Stamp(Val("previsao")),Amount("valor"),late));
            }
        }
        var rows=board.Rows;
        var totals=board.Indicators;
        string Money(decimal value)=>value.ToString("C2",Br);
        totals["Total"]=rows.Count.ToString();
        if(catalog)
        {
            totals["Ativos"]=rows.Count(r=>r.State=="Ativo").ToString();
            totals["Mecânica"]=rows.Count(r=>r.Type=="Mecânica").ToString();
            totals["Elétrica"]=rows.Count(r=>r.Type=="Elétrica").ToString();
            totals["Promoções"]=rows.Count(r=>r.Priority=="Vigente").ToString();
            totals["Expiradas"]=rows.Count(r=>r.Late).ToString();
            totals["Valor total"]=Money(rows.Sum(r=>r.Amount));
        }
        else
        {
            totals["Orçamentos"]=rows.Count(r=>r.State is "Orçamento" or "Aguardando aprovação").ToString();
            totals["Em andamento"]=rows.Count(r=>r.State is "Em andamento" or "Aguardando peças").ToString();
            totals["Prontas"]=rows.Count(r=>r.State=="Terminada").ToString();
            totals["Atrasadas"]=rows.Count(r=>r.Late).ToString();
            totals["A faturar"]=Money(toBill);
            totals["Faturado"]=Money(rows.Where(r=>r.State=="Faturado").Sum(r=>r.Amount));
            totals["Entregues e faturadas"]=Money(rows.Where(r=>r.State is "Entregue" or "Faturado").Sum(r=>r.Amount));
        }
        totals["Valor médio"]=Money(rows.Count==0?0:rows.Average(r=>r.Amount));
        return board;
    }
}
