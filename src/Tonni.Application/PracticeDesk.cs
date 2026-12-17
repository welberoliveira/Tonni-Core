using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;
using static Tonni.Application.ExpansionDirectory;

namespace Tonni.Application;

public sealed record OfficeFilter(string? Search=null,string? Tab=null,string? Person=null,string? Stage=null,
    string? Situation=null,string? Project=null,string? Date=null,string? Watch=null);
public sealed record OfficeItem(string Kind,Guid Id,string Name,string Group,string Status,string Owner,string Date,
    string Subject,bool Urgent=false,string? Source=null)
{
    public string Link=>Kind+"/"+Id;
    public string[] Cells=>[Group,Name,Status,Owner,Date,Subject,Urgent?"Sim":"Não",Source??""];
}

public sealed record PracticeDesk(string Key,OfficeFilter Filter,List<OfficeItem> Items,Dictionary<string,int> Counts)
{
    public static readonly string[] Columns=["Grupo","Registro","Situação","Responsável","Data","Vínculo","Urgente","Origem"];
    public static readonly string[] Tabs=["Todos","Urgentes","Resultados de rotinas","Sugestões","Concluídos"];
    public static readonly string[] Stages=["Triagem","Análise","Proposta","Contrato","Acompanhamento","Encerramento"];
    public static readonly string[] Situations=["Potencial","Ativo","Em espera","Inativo"];
    public Dictionary<string,string> Projects {get;}=[];
    public string? Week {get;private set;}
    public bool CanManage {get;private set;}
    public bool Clients {get;private set;}
    public static bool Supports(string key)=> key is "visao-escritorio" or "carteira-clientes" or "painel-conversas"
        or "resumo-semanal" or "caixa-entrada" or "aprovacoes" or "acompanhamento-processos" or "dados-sensiveis" or "planilhas-escritorio";
    internal static bool RequiresAdministrator(string action)=>action is "aprovar-pedido" or "recusar-pedido"
        or "aprovar-execucao" or "recusar-execucao" or "executar-rotina"
        or "retomar-monitoramento" or "encerrar-monitoramento" or "encerrar-aviso" or "reabrir-mes";

    private static readonly CultureInfo Br=CultureInfo.GetCultureInfo("pt-BR");
    private static bool Has(string? s,string term)=>s!=null && Br.CompareInfo.IndexOf(s,term,
        CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace)>=0;

    internal static bool Matches(string key,ExpansionRecord row,string term)
    {
        if(Has(row.Name,term))return true;
        var data=Read(row);
        string[] fields=key switch
        {
            "advogados"=>["email","oab","uf","area"],
            "equipe"=>["email","funcao","outraFuncao","cpf"],
            "clientes"=>["documento","email","telefone","responsavel","etapa","situacao"],
            _=>["texto","categoria"]
        };
        if(fields.Any(k=>Has(data.GetValueOrDefault(k),term)))return true;
        var code=ExpansionWorkflow.Registration(term);
        return key=="advogados" && code.Length>0 &&
            ExpansionWorkflow.Registration(data["oab"]+data["uf"]).Contains(code,StringComparison.Ordinal);
    }

    public static async Task<HashSet<string>> HiddenAsync(ExpansionDirectory d,CancellationToken ct)
    {
        if(d.Slug!="advocacia")return [];
        var profile=d.Access.Unit.Administrator?"Administração":"Operação";
        var choices=(await d.Scope("menu-escritorio").AsNoTracking().Where(x=>!x.Archived && x.State=="Ativo")
            .ToListAsync(ct)).Select(Read).ToArray();
        var data=choices.FirstOrDefault(c=>c["perfil"]==profile)??choices.FirstOrDefault(c=>c["perfil"]=="Todos");
        HashSet<string> hidden=[];
        if(data==null)return hidden;
        void Hide(string key,params string[] pages)
        {
            if(data.GetValueOrDefault(key)=="true")hidden.UnionWith(pages);
        }
        Hide("ocultarFinanceiro",d.Module.Groups.Single(g=>g.Label=="Financeiro").Keys);
        Hide("ocultarPrazos","agenda","painel-prazos");
        Hide("ocultarProjetos","projetos","tarefas","painel-conversas","conversas");
        Hide("ocultarDocumentos","documentos","historico");
        Hide("ocultarPainel","caixa-entrada","carteira-clientes","visao-escritorio","resumo-semanal");
        return hidden;
    }

    private static void CheckFilters(OfficeFilter f)
    {
        if(f.Search?.Length>120 || f.Person?.Length>120 ||
            !string.IsNullOrEmpty(f.Project) && !Guid.TryParse(f.Project,out _) ||
            !string.IsNullOrEmpty(f.Watch) && !Guid.TryParse(f.Watch,out _) ||
            !string.IsNullOrEmpty(f.Stage) && !Stages.Contains(f.Stage) ||
            !string.IsNullOrEmpty(f.Situation) && !Situations.Contains(f.Situation) ||
            !string.IsNullOrEmpty(f.Date) && (!DateOnly.TryParseExact(f.Date,"yyyy-MM-dd",out var day) || day.Year is <1900 or >9998) ||
            !string.IsNullOrEmpty(f.Tab) && !Tabs.Contains(f.Tab))
            throw new InvalidData("Confira a busca, as datas e os filtros do escritório.");
    }

    public static async Task<PracticeDesk> ReadAsync(ExpansionDirectory d,string key,OfficeFilter filter,CancellationToken ct)
    {
        if(d.Slug!="advocacia" || !Supports(key))throw new MissingRecord();
        d.Resolve(key);
        CheckFilters(filter);
        var desk=new PracticeDesk(key,filter,[],[]){CanManage=d.Access.Unit.Administrator,Clients=d.Access.Unit.Can(Permission.Clients)};
        var criteria=filter.Search?.Trim()??"";
        var owner=filter.Person?.Trim()??"";
        var today=DateOnly.FromDateTime(DateTime.Today);
        var date=string.IsNullOrEmpty(filter.Date)?today:DateOnly.ParseExact(filter.Date,"yyyy-MM-dd",CultureInfo.InvariantCulture);
        var monday=date.AddDays(-(((int)date.DayOfWeek+6)%7));
        var sunday=monday.AddDays(6);
        if(key=="resumo-semanal")desk.Week=monday.ToString("dd/MM/yyyy")+" a "+sunday.ToString("dd/MM/yyyy");
        bool May(string kind)=>d.Module.Resource(kind) is { } r && MayRead(r,d.Slug,d.Access.Unit);
        async Task<List<ExpansionRecord>> Records(string kind)
        {
            if(!May(kind))return [];
            return await d.Scope(kind).AsNoTracking().Where(r=>!r.Archived).OrderByDescending(r=>r.Changed).ThenBy(r=>r.Id).ToListAsync(ct);
        }
        void Add(OfficeItem item,string? body=null)
        {
            if(owner.Length>0 && !Has(item.Owner,owner))return;
            if(criteria.Length>0 && !item.Cells.Any(c=>Has(c,criteria)) && !Has(body,criteria))return;
            if(key=="resumo-semanal" && (!DateOnly.TryParseExact(item.Date,"yyyy-MM-dd",out var value) || value<monday || value>sunday))return;
            if(key=="caixa-entrada")
            {
                bool done=item.Status is "Concluído" or "Concluída" or "Prazo registrado" or "Cancelado" or "Encerrado";
                if(filter.Tab=="Concluídos"?!done:done)return;
                if(filter.Tab=="Urgentes" && !item.Urgent ||
                    filter.Tab=="Resultados de rotinas" && item.Group is not ("Resultado de rotina" or "Publicações") ||
                    filter.Tab=="Sugestões" && item.Group!="Sugestão")return;
            }
            desk.Items.Add(item);
            desk.Counts[item.Group]=desk.Counts.GetValueOrDefault(item.Group)+1;
        }

        if(key=="planilhas-escritorio")
        {
            foreach(var row in await Records("fechamento-escritorio"))
            {
                var v=Read(row);
                Add(new(row.Kind,row.Id,row.Name,"Competências",row.State,v["contador"],v["competencia"],v["email"]));
            }
            desk.Items.Sort((a,b)=>string.CompareOrdinal(b.Date,a.Date));
            return desk;
        }
        if(key=="dados-sensiveis")
        {
            foreach(var kind in new[]{"clientes","processos"})
                foreach(var row in await Records(kind))
                    if(Read(row).ContainsKey("relato"))
                        Add(new(kind,row.Id,row.Name,d.Resolve(kind).Label,"Protegido","",row.Changed.LocalDateTime.ToString("yyyy-MM-dd"),""));
            return desk;
        }
        if(key=="aprovacoes")
        {
            foreach(var kind in new[]{"avisos","monitoramentos"})
                foreach(var row in (await Records(kind)).Where(r=>r.State=="Em análise"))
                    Add(new(kind,row.Id,row.Name,d.Resolve(kind).Label,row.State,"",row.Changed.LocalDateTime.ToString("yyyy-MM-dd"),
                        "Revisar solicitação",Read(row).GetValueOrDefault("urgente")=="true"));
            return desk;
        }
        var clients=await Records("clientes");
        if(key=="carteira-clientes")
        {
            foreach(var row in clients)
            {
                var v=Read(row);
                var stage=v.GetValueOrDefault("etapa","Triagem");
                var situation=v.GetValueOrDefault("situacao","Ativo");
                if(!string.IsNullOrEmpty(filter.Stage) && filter.Stage!=stage ||
                    !string.IsNullOrEmpty(filter.Situation) && filter.Situation!=situation)continue;
                var next=v.GetValueOrDefault("retorno","");
                Add(new(row.Kind,row.Id,row.Name,stage,situation,v.GetValueOrDefault("responsavel",""),next,
                    v.GetValueOrDefault("captacao",""),DateOnly.TryParseExact(next,"yyyy-MM-dd",out var due) && due<=today && situation!="Inativo"),
                    v.GetValueOrDefault("documento"));
            }
            return desk;
        }
        var customer=clients.ToDictionary(x=>x.Id.ToString(),x=>x.Name);
        var processes=(await Records("processos")).ToDictionary(r=>r.Id.ToString());
        var articles=await Records("publicacoes");
        if(key=="acompanhamento-processos")
        {
            var lawyers=(await Records("advogados")).ToDictionary(x=>x.Id.ToString(),x=>x.Name);
            var watches=await Records("monitoramentos");
            foreach(var watch in watches.Where(r=>r.State=="Ativo" && (string.IsNullOrEmpty(filter.Watch)||r.Id.ToString()==filter.Watch)))
            {
                var v=Read(watch);
                var lawyer=lawyers.GetValueOrDefault(v["advogado"],"");
                var name=customer.GetValueOrDefault(v["cliente"],"");
                Add(new(watch.Kind,watch.Id,watch.Name,"Monitoramentos ativos",watch.State,lawyer,v["inicio"],name));
                foreach(var article in articles)
                {
                    var info=Read(article);
                    if(!processes.TryGetValue(info["processo"],out var process) || Read(process)["cliente"]!=v["cliente"] ||
                        v.TryGetValue("processo",out var id) && id!=info["processo"] ||
                        string.CompareOrdinal(info["data"],v["inicio"])<0 ||
                        v.TryGetValue("termo",out var term) && !Has(article.Name,term) && !Has(info["texto"],term))continue;
                    Add(new(article.Kind,article.Id,article.Name,"Publicações encontradas",article.State,lawyer,
                        info["data"],name+" · "+process.Name,article.State!="Prazo registrado",watch.Name),info["texto"]);
                }
            }
            return desk;
        }
        var projects=await Records("projetos");
        foreach(var project in projects)
        {
            desk.Projects[project.Id.ToString()]=project.Name;
            var data=Read(project);
            if(key=="painel-conversas" || project.State=="Concluído" || key=="caixa-entrada" && !data.ContainsKey("lembrete"))continue;
            var when=data.GetValueOrDefault("lembrete",data["data"]);
            Add(new("projetos",project.Id,project.Name,"Projetos",project.State,data["responsavel"],when,
                data.GetValueOrDefault("finalidade",""),DateOnly.TryParseExact(when,"yyyy-MM-dd",out var due) && due<=today));
        }
        foreach(var row in await Records("conversas"))
        {
            var v=Read(row);
            var project=v.GetValueOrDefault("projeto","");
            if(!string.IsNullOrEmpty(filter.Project) && filter.Project!=project)continue;
            Add(new(row.Kind,row.Id,row.Name,v.GetValueOrDefault("categoria","Mensagem"),row.State,"",
                v.GetValueOrDefault("data",row.Changed.LocalDateTime.ToString("yyyy-MM-dd")),desk.Projects.GetValueOrDefault(project,""),
                v.GetValueOrDefault("urgente")=="true"),v.GetValueOrDefault("texto"));
        }
        if(key=="painel-conversas")return desk;
        foreach(var row in await Records("avisos"))
        {
            var v=Read(row);
            if(row.State!="Publicado" || v.TryGetValue("validade",out var end) && string.CompareOrdinal(end,today.ToString("yyyy-MM-dd"))<0)continue;
            Add(new(row.Kind,row.Id,row.Name,"Avisos",row.State,"",v["decisao"],"Comunicado interno",
                v.GetValueOrDefault("urgente")=="true"),v["texto"]);
        }
        foreach(var kind in new[]{"agenda","tarefas","publicacoes"})
        {
            var source=kind=="publicacoes"?articles:await Records(kind);
            foreach(var row in source)
            {
                var v=Read(row);
                var proc=processes.GetValueOrDefault(v.GetValueOrDefault("processo",""));
                var person=v.GetValueOrDefault("responsavel")??(proc==null?"":Read(proc).GetValueOrDefault("responsavel",""));
                var subject=proc?.Name??desk.Projects.GetValueOrDefault(v.GetValueOrDefault("projeto",""),"");
                if(key=="visao-escritorio" && row.State is "Concluído" or "Cancelado" or "Prazo registrado")continue;
                if(!v.TryGetValue("data",out var when))continue;
                var urgent=v.GetValueOrDefault("prioridade")=="Urgente" || kind!="publicacoes"
                    && DateOnly.TryParseExact(when,"yyyy-MM-dd",out var due) && due<=today;
                Add(new(row.Kind,row.Id,row.Name,kind switch{"tarefas"=>"Tarefas","agenda"=>"Agenda",_=>"Publicações"},
                    row.State,person,when,subject,urgent));
            }
        }
        if(key=="visao-escritorio" && May("cobrancas"))
        {
            var configs=await d.Scope("config-escritorio").AsNoTracking().Where(x=>!x.Archived && x.State=="Ativo").ToListAsync(ct);
            if(configs.Any(x=>Read(x).GetValueOrDefault("regua")=="true"))
                foreach(var row in (await Records("cobrancas")).Where(x=>x.State is "Aberto" or "Parcial"))
                {
                    var v=Read(row);
                    if(DateOnly.TryParseExact(v["data"],"yyyy-MM-dd",out var due) && due<today)
                        Add(new(row.Kind,row.Id,row.Name,"Cobranças vencidas",row.State,"",v["data"],"Ação interna",true));
                }
        }
        desk.Items.Sort((a,b)=>a.Urgent!=b.Urgent?b.Urgent.CompareTo(a.Urgent):string.CompareOrdinal(a.Date,b.Date));
        return desk;
    }
}
