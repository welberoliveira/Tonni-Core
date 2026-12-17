using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record AutomationSource(Guid Id,string Kind,string Name,int Version);
public sealed record ReviewMessage(string Author,string Event,string Body,DateTimeOffset Created,string? Previous=null);

public static class LegalAutomation
{
    public const string Runs="execucoes-escritorio", Queue="revisoes-escritorio", Flows="fluxos-escritorio",
        Apps="apps-escritorio", Routines="rotinas-escritorio", Agents="agentes-escritorio", Skills="habilidades-escritorio",
        Data="conjuntos-escritorio", Tables="tabelas-escritorio", Context="contextos-escritorio", Library="bases-escritorio",
        Pending="Em revisão";
    internal static readonly string[] ReviewActions=["comentar-execucao","ajustar-execucao","aprovar-execucao","recusar-execucao"];
    public static bool Supports(string key)=>key is Runs or Queue or Flows or Apps or Routines or Agents or Skills or Data or Tables or Context or Library;
    public static string[] States(string key)=>key switch {
        Queue=>[Pending], Runs=>[Pending,"Aprovada","Recusada"], _=>["Ativo","Inativo"]
    };
    public static List<AutomationSource> Sources(IReadOnlyDictionary<string,string> data)=>
        JsonSerializer.Deserialize<List<AutomationSource>>(data.GetValueOrDefault("fontes","[]"))??[];
    public static List<ReviewMessage> Messages(IReadOnlyDictionary<string,string> data)=>
        JsonSerializer.Deserialize<List<ReviewMessage>>(data.GetValueOrDefault("conversa","[]"))??[];
    public static List<Dictionary<string,string>> Rows(IReadOnlyDictionary<string,string> data,string table)=>
        JsonSerializer.Deserialize<List<Dictionary<string,string>>>(data.GetValueOrDefault(table,"[]"))??[];
    public static string Guide(string key)=>key switch {
        Agents=>"Defina o responsável e as fontes que podem ser usadas na proposta. A equipe com acesso a clientes pode consultar essas referências.",
        Library or Context=>"Somente o texto autorizado entra no modelo. O arquivo fica disponível para consulta manual.",
        Data=>"Cadastre até 30 valores. Use chaves sem espaços, como cidade. No modelo, use {{dados:cidade}}.",
        Tables=>"Use uma chave única por regra, como revisao. A regra define o prazo em dias corridos e a prioridade da tarefa.",
        Skills=>"Crie uma tarefa ou uma minuta com os marcadores abaixo. Cada proposta precisa de revisão antes de produzir efeito.",
        Flows=>"Combine um agente e uma habilidade. Para tarefas, escolha a tabela e a chave da regra. Para minutas, deixe ambas em branco.",
        Routines=>"Abra uma rotina vencida para preparar a proposta. O próximo vencimento avança pelo intervalo definido. Não há execução em segundo plano.",
        Apps=>"Escolha um aplicativo, selecione o projeto e descreva o pedido. Os modelos são processados no escritório, sem envio externo.",
        Queue=>"Abra uma proposta para conversar, ajustar e decidir. A aprovação da administração libera a minuta ou cria uma única tarefa.",
        _=>"Consulte o resultado, as fontes usadas e a conversa de cada execução. Execuções concluídas ficam disponíveis para consulta."
    };
    public static readonly string[] Tokens=["pedido","projeto","responsavel","agente","base","contexto","data"];
}

internal sealed partial class ExpansionWorkflow
{
    private static readonly Regex LegalKey=new(@"^[a-zA-Z][a-zA-Z0-9_-]{0,39}$",RegexOptions.CultureInvariant);
    private static readonly Regex LegalMarker=new(@"\{\{([^{}]+)\}\}",RegexOptions.CultureInvariant);

    private static void CheckLegalModel(string model)
    {
        Need(model.Length<=6000,"Use no máximo 6.000 caracteres no modelo.");
        var tokens=LegalMarker.Matches(model);
        var rest=LegalMarker.Replace(model,"");
        Need(!rest.Contains('{') && !rest.Contains('}') && tokens.Count is >0 and <=60,
            "Confira as chaves e use entre 1 e 60 marcadores.");
        foreach(Match m in tokens)
        {
            var token=m.Groups[1].Value;
            Need(LegalAutomation.Tokens.Contains(token) || token.StartsWith("dados:",StringComparison.Ordinal) &&
                LegalKey.IsMatch(token[6..]),"Marcador desconhecido. Confira os exemplos do modelo.");
        }
    }

    private async Task SaveAutomationAsync(ExpansionRecord row,Dictionary<string,string> data,bool editing,CancellationToken ct)
    {
        if(!directory.Access.Unit.Administrator)throw new AccessDenied();
        if(row.Kind is LegalAutomation.Data or LegalAutomation.Tables)
        {
            var entries=LegalAutomation.Rows(data,row.Kind==LegalAutomation.Tables?"regrasTarefa":"itensConjunto");
            var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Need(entries.Count>0,"Adicione ao menos uma linha.");
            foreach(var entry in entries)
            {
                Need(LegalKey.IsMatch(entry["chave"]) && keys.Add(entry["chave"]),
                    "Use chaves únicas de até 40 caracteres, iniciadas por uma letra e sem espaços.");
                if(row.Kind==LegalAutomation.Data)Need(entry["valor"].Length<=2000,"Cada valor deve ter até 2.000 caracteres.");
            }
            data["quantidade"]=Format(entries.Count);
        }
        if(row.Kind==LegalAutomation.Skills)CheckLegalModel(data["modelo"]);
        if(row.Kind==LegalAutomation.Flows && data["status"]=="Ativo")
            _=await RecipeAsync(data,ct);
        if(row.Kind==LegalAutomation.Agents)Need(data["responsavel"].Length<=150,"Use até 150 caracteres para o responsável.");
        if(editing)
        {
            var old=Read(row);
            if(old.TryGetValue("ultimaExecucao",out var last))data["ultimaExecucao"]=last;
            if(row.Kind==LegalAutomation.Routines && old.TryGetValue("ultima",out var day))
            {
                data["ultima"]=day;
                Need(string.CompareOrdinal(data["proxima"],day)>0,"A próxima data deve ser posterior à última execução.");
            }
        }
        row.State=data["status"];
    }

    private sealed record Recipe(ExpansionRecord Agent,ExpansionRecord Skill,Dictionary<string,string> Values,
        Dictionary<string,string>? Rule,List<ExpansionRecord> Sources);

    private async Task<Recipe> RecipeAsync(Dictionary<string,string> flow,CancellationToken ct)
    {
        var sources=new List<ExpansionRecord>();
        async Task<ExpansionRecord> Active(string kind,Dictionary<string,string> fields,string key)
        {
            var item=await RefAsync(kind,fields,key,ct);
            Need(item.State=="Ativo","Uma fonte do fluxo está inativa. Revise a configuração antes de executar.");
            sources.Add(item);
            return item;
        }
        var agent=await Active(LegalAutomation.Agents,flow,"agente");
        var skill=await Active(LegalAutomation.Skills,flow,"habilidade");
        var settings=Read(agent);
        var method=Read(skill);
        CheckLegalModel(method["modelo"]);
        var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
            ["agente"]=agent.Name,["responsavel"]=settings["responsavel"]
        };
        foreach(var key in new[]{"base","contexto"})
            if(settings.ContainsKey(key))
            {
                var text=await Active(key=="base"?LegalAutomation.Library:LegalAutomation.Context,settings,key);
                values[key]=Read(text)["conteudo"];
            }
        if(flow.ContainsKey("conjunto"))
        {
            var dataset=await Active(LegalAutomation.Data,flow,"conjunto");
            foreach(var line in LegalAutomation.Rows(Read(dataset),"itensConjunto"))
                values.Add("dados:"+line["chave"],line["valor"]);
        }
        foreach(Match marker in LegalMarker.Matches(method["modelo"]))
        {
            var token=marker.Groups[1].Value;
            Need(token is "pedido" or "projeto" or "data" || values.ContainsKey(token),
                "O modelo exige um valor que falta no fluxo. Confira o marcador "+token+".");
        }
        Dictionary<string,string>? rule=null;
        if(method["tipo"]=="Tarefa")
        {
            Need(flow.ContainsKey("tabela") && flow.ContainsKey("regra"),"Informe a tabela de tarefas e a chave da regra.");
            var table=await Active(LegalAutomation.Tables,flow,"tabela");
            rule=LegalAutomation.Rows(Read(table),"regrasTarefa").SingleOrDefault(r=>string.Equals(r["chave"],flow["regra"],StringComparison.OrdinalIgnoreCase));
            Need(rule!=null,"A tabela selecionada não contém a chave informada.");
        }
        else Need(!flow.ContainsKey("tabela") && !flow.ContainsKey("regra"),"Remova a regra de tarefa para preparar uma minuta.");
        return new(agent,skill,values,rule,sources);
    }

    // A versão da ficha que inicia uma proposta também avança por simples uso.
    // Compare o conteúdo relevante para não invalidar duas propostas independentes do mesmo fluxo.
    private static string RecipeFingerprint(IEnumerable<ExpansionRecord> sources)
    {
        var snapshots=sources.Select(x=>new {
            x.Id,x.Kind,x.Name,x.State,
            Fields=Read(x).Where(field=>field.Key is not ("ultimaExecucao" or "proxima" or "ultima")).OrderBy(field=>field.Key,StringComparer.Ordinal)
        });
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(snapshots)));
    }

    private async Task ActAutomationAsync(ExpansionRecord row,Dictionary<string,string> data,string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        if(row.Kind==LegalAutomation.Runs)
        {
            await ReviewAutomationAsync(row,data,action,fields,ct);
            return;
        }
        var routine=row.Kind==LegalAutomation.Routines;
        var input=routine?data:fields;
        var now=DateOnly.FromDateTime(DateTime.Today);
        var day=now.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        string? next=null;
        if(routine)
        {
            var scheduled=DateOnly.ParseExact(data["proxima"],"yyyy-MM-dd",CultureInfo.InvariantCulture);
            Need(scheduled<=now && Value(data,"ultima")!=day,"Esta rotina ainda não venceu ou já foi executada hoje.");
            var step=(int)Number(data,"intervalo");
            // Preserve o dia do ciclo. Atrasos de vários períodos geram apenas uma proposta.
            next=scheduled.AddDays(((now.DayNumber-scheduled.DayNumber)/step+1)*step).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        }
        var project=await RefAsync("projetos",input,"projeto",ct);
        Need(project.State is "Em andamento" or "Em revisão","Selecione um projeto em andamento ou em revisão.");
        var flow=row.Kind==LegalAutomation.Flows?row:await RefAsync(LegalAutomation.Flows,data,"fluxo",ct);
        Need(flow.State=="Ativo","Reative o fluxo ou escolha outro aplicativo.");
        var recipe=await RecipeAsync(Read(flow),ct);
        var method=Read(recipe.Skill);
        recipe.Sources.Add(project);
        recipe.Sources.Add(flow);
        if(flow.Id!=row.Id)recipe.Sources.Add(row);
        var terms=recipe.Values;
        terms["projeto"]=project.Name;
        terms["pedido"]=input["pedido"];
        terms["data"]=now.ToString("dd/MM/yyyy",CultureInfo.InvariantCulture);
        var text=LegalMarker.Replace(method["modelo"],m=>terms[m.Groups[1].Value]);
        Need(text.Length<=12000,"A proposta ultrapassou 12.000 caracteres. Reduza o modelo ou as fontes.");
        var name=method["tipo"]+" · "+project.Name+" · "+flow.Name;
        if(name.Length>225) name=name[..225].TrimEnd();
        var info=new Dictionary<string,string>{
            ["nome"]=name,["origem"]=row.Id.ToString(),["origemTipo"]=row.Kind,["origemNome"]=row.Name,
            ["projeto"]=project.Id.ToString(),["projetoNome"]=project.Name,["fluxo"]=flow.Id.ToString(),["fluxoNome"]=flow.Name,
            ["agenteNome"]=recipe.Agent.Name,["responsavel"]=terms["responsavel"],["tipo"]=method["tipo"],
            ["proposta"]=text,["pedido"]=terms["pedido"],["orientacoes"]=Read(recipe.Agent)["orientacoes"],
            ["solicitante"]=directory.Access.User.Name,["data"]=day,
            ["provas"]=RecipeFingerprint(recipe.Sources),["fontes"]=JsonSerializer.Serialize(recipe.Sources.Select(x=>
                new AutomationSource(x.Id,x.Kind,x.Name,x.Version))),
            ["conversa"]=JsonSerializer.Serialize(new[]{new ReviewMessage(directory.Access.User.Name,"Pedido",terms["pedido"],DateTimeOffset.UtcNow)})
        };
        if(recipe.Rule is { } rule)
        {
            info["prioridade"]=rule["prioridade"];
            info["prazoFinal"]=now.AddDays((int)Number(rule,"prazo")).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        }
        var execution=Add(LegalAutomation.Runs,name,LegalAutomation.Pending,info);
        directory.RecordLinkedEvent(execution,"Proposta preparada");
        data["ultimaExecucao"]=execution.Id.ToString();
        if(next!=null)
        {
            data["ultima"]=day;
            data["proxima"]=next;
        }
    }

    private async Task ReviewAutomationAsync(ExpansionRecord row,Dictionary<string,string> data,string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        var messages=LegalAutomation.Messages(data);
        var author=directory.Access.User.Name;
        var when=DateTimeOffset.UtcNow;
        if(action is "comentar-execucao" or "ajustar-execucao")
            Need(messages.Count<50,"Limite de 50 mensagens. Conclua a revisão ou inicie uma nova proposta.");
        switch(action)
        {
            case "comentar-execucao":
                messages.Add(new(author,"Comentário",fields["mensagem"],when));
                break;
            case "ajustar-execucao":
                Need(fields["revisao"]!=data["proposta"],"Altere o texto da proposta antes de enviar a revisão.");
                messages.Add(new(author,"Ajuste",fields["mensagem"],when,data["proposta"]));
                data["proposta"]=fields["revisao"];
                break;
            case "recusar-execucao":
                row.State="Recusada";
                messages.Add(new(author,"Recusa",fields["mensagem"],when));
                break;
            case "aprovar-execucao":
                Need(Value(fields,"confirmar")=="true","Confirme a revisão do conteúdo.");
                var sources=new List<ExpansionRecord>();
                foreach(var origin in LegalAutomation.Sources(data))
                    sources.Add(await directory.GetAsync(origin.Kind,origin.Id,ct));
                Need(sources.Count>0 && data["provas"]==RecipeFingerprint(sources),
                    "O projeto ou as fontes foram alterados. Recuse a proposta e gere uma nova revisão.");
                if(data["tipo"]=="Tarefa")
                {
                    directory.Resolve("tarefas");
                    var taskName="Revisão · "+data["projetoNome"];
                    if(taskName.Length>240)taskName=taskName[..240].TrimEnd();
                    var task=Add("tarefas",taskName,"Ativo",new(){
                        ["nome"]=taskName,["projeto"]=data["projeto"],["data"]=data["prazoFinal"],
                        ["responsavel"]=data["responsavel"],["prioridade"]=data["prioridade"],
                        ["obs"]=data["proposta"],["execucao"]=row.Id.ToString()
                    });
                    directory.RecordLinkedEvent(task,"Criada após revisão");
                    data["tarefa"]=task.Id.ToString();
                }
                row.State="Aprovada";
                messages.Add(new(author,"Aprovação",data["tipo"]=="Tarefa"?"Tarefa criada no projeto.":"Minuta disponível para download.",when));
                break;
            default: throw new InvalidData("Operação de revisão inválida.");
        }
        data["conversa"]=JsonSerializer.Serialize(messages);
    }
}
