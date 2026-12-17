using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed partial class ExpansionWorkflow
{
    private async Task<List<ExpansionRecord>> OtherLawRowsAsync(ExpansionRecord row, CancellationToken ct) =>
        await directory.Scope(row.Kind).AsNoTracking().Where(r=>!r.Archived && r.Id!=row.Id).ToListAsync(ct);

    internal static string Registration(string number) =>
        string.Concat(number.Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant();

    private static void CheckStateCode(Dictionary<string,string> data)
    {
        if(!data.TryGetValue("uf",out var state))return;
        data["uf"]=state.ToUpperInvariant();
        Need(data["uf"].Length==2 && data["uf"].All(char.IsAsciiLetter),"Informe a sigla da UF com duas letras.");
    }

    private async Task SavePracticeAsync(ExpansionRecord row,Dictionary<string,string> data,bool editing,CancellationToken ct)
    {
        switch(row.Kind)
        {
            case "clientes":
                data.TryAdd("etapa","Triagem");
                data.TryAdd("situacao","Ativo");
                break;
            case "projetos":
                if(data.ContainsKey("processo"))
                {
                    directory.Access.Require(Permission.Clients);
                    await AssociateClientAsync(data,ct);
                }
                row.State=data["status"];
                break;
            case "conversas":
                var previous=editing?Read(row):new Dictionary<string,string>();
                if(previous.TryGetValue("origem",out var parent))
                {
                    Need(previous["projeto"]==data["projeto"],"A resposta deve permanecer no projeto da conversa.");
                    data["origem"]=parent;
                }
                if(editing && previous.GetValueOrDefault("projeto")!=data["projeto"])
                    Need(!await directory.Scope("conversas").AnyAsync(r=>!r.Archived && r.Data.Contains(row.Id.ToString()),ct),
                        "Uma conversa com respostas não pode mudar de projeto.");
                data["data"]=Value(previous,"data",Today());
                data.TryAdd("categoria","Mensagem");
                break;
            case "equipe":
                CheckStateCode(data);
                Need(Value(data,"funcao")!="Outra" || data.ContainsKey("outraFuncao"),"Informe a outra função.");
                if(Value(data,"funcao")!="Outra")data.Remove("outraFuncao");
                data.TryAdd("status","Ativo");
                row.State=data["status"];
                break;
            case "advogados":
                CheckStateCode(data);
                var number=Registration(data["oab"]);
                Need(number.Any(char.IsAsciiDigit) && number.Length<=24,"Confira o número da OAB.");
                Need(!(await OtherLawRowsAsync(row,ct)).Select(Read).Any(other=>
                    other["uf"]==data["uf"] && Registration(other["oab"])==number),"A inscrição já está cadastrada nesta UF.");
                if(editing && (data["status"]!="Ativo" || Read(row)["uf"]!=data["uf"] || Registration(Read(row)["oab"])!=number))
                    Need(!await directory.Scope("monitoramentos").AnyAsync(r=>!r.Archived && r.State!="Encerrado"
                        && r.Data.Contains(row.Id.ToString()),ct),"Há monitoramentos vinculados. Encerre ou reatribua antes de alterar a inscrição.");
                row.State=data["status"];
                break;
            case "monitoramentos":
                await CheckWatchAsync(data,ct);
                break;
            case "avisos":
                CheckBulletin(data);
                break;
            case "config-escritorio":
            case "menu-escritorio":
                if(data["status"]=="Ativo")
                    Need(!(await OtherLawRowsAsync(row,ct)).Where(x=>x.State=="Ativo")
                        .Any(x=>row.Kind=="config-escritorio" || Value(Read(x),"perfil")==Value(data,"perfil")),
                        "Edite ou desative a configuração já ativa para este perfil ou filial.");
                row.State=data["status"];
                break;
            case "variaveis-escritorio":
                Need(!(await OtherLawRowsAsync(row,ct)).Any(x=>string.Equals(x.Name,row.Name,StringComparison.OrdinalIgnoreCase)),
                    "A variável já existe neste escritório.");
                break;
            case "config-fechamento":
                var rules=LawMonth.Rules(data);
                Need(rules.Select(x=>x["padrao"]).Distinct(StringComparer.OrdinalIgnoreCase).Count()==rules.Length,
                    "Não repita o mesmo trecho em duas regras de classificação.");
                row.State=data["status"];
                break;
            case "contas-escritorio":
                if(!editing || Read(row)["inicio"]!=data["inicio"] || Number(Read(row),"inicial")!=Number(data,"inicial"))
                {
                    await CheckLawMonthAsync(data["inicio"],ct);
                    if(editing)
                    {
                        await CheckLawMonthAsync(Read(row)["inicio"],ct);
                        Need(!await directory.Scope("caixa").AnyAsync(x=>!x.Archived && x.State!="Rascunho"
                            && x.Data.Contains(row.Id.ToString()),ct),"A conta já tem movimentos. Preserve a abertura e o saldo inicial.");
                    }
                }
                row.State=data["status"];
                break;
            case "fechamento-escritorio":
                Need(!(await OtherLawRowsAsync(row,ct)).Any(x=>Read(x)["competencia"]==data["competencia"]),
                    "Já existe fechamento para esse mês. Consulte a ficha da competência.");
                await CheckLawMonthAsync(data["competencia"],ct);
                await PrepareStatementAsync(data,ct);
                if(editing && Read(row).TryGetValue("motivo",out var why)) data["motivo"]=why;
                break;
        }
    }

    private async Task CheckWatchAsync(Dictionary<string,string> data,CancellationToken ct)
    {
        await RefAsync("clientes",data,"cliente",ct);
        var lawyer=await RefAsync("advogados",data,"advogado",ct);
        Need(lawyer.State=="Ativo","Escolha um advogado ativo.");
        if(data.ContainsKey("processo")) await AssociateClientAsync(data,ct);
    }

    private static void CheckBulletin(Dictionary<string,string> data) =>
        Need(!data.TryGetValue("validade",out var date) || string.CompareOrdinal(date,Today())>=0,"O prazo de exibição já passou.");

    private async Task CheckDuplicateWatchAsync(ExpansionRecord row,Dictionary<string,string> data,CancellationToken ct)
    {
        await CheckWatchAsync(data,ct);
        Need(!(await OtherLawRowsAsync(row,ct)).Where(r=>r.State=="Ativo").Select(Read)
            .Any(x=>new[]{"cliente","processo","advogado","termo"}.All(k=>string.Equals(Value(x,k),Value(data,k),
                StringComparison.OrdinalIgnoreCase))),"Este monitoramento já está ativo para o advogado.");
    }

    private async Task CreateDefaultVariablesAsync(Dictionary<string,string> data,CancellationToken ct)
    {
        var names=(await directory.Scope("variaveis-escritorio").Where(x=>!x.Archived).Select(x=>x.Name)
            .ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var (key,label) in new[]{("pix","Chave Pix"),("banco","Dados para depósito"),("validadeDias","Validade do orçamento"),
            ("regua","Sinalizar cobranças vencidas"),("whatsapp","WhatsApp de avisos"),("email","E-mail para orçamentos")})
        {
            if(names.Contains(key)) continue;
            var value=key=="regua"?(Value(data,key)=="true"?"Sim":"Não"):Value(data,key);
            LawLinked("variaveis-escritorio",key,"Ativo",new(){["nome"]=key,["valorTexto"]=value,["descricao"]=label},"Variável padrão");
        }
    }

    private async Task ActPracticeAsync(ExpansionRecord row,Dictionary<string,string> data,string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        switch(action)
        {
            case "mover-cliente":
                foreach(var key in new[]{"etapa","situacao","responsavel"}) if(fields.TryGetValue(key,out var value)) data[key]=value;
                data.Remove("retorno");
                if(fields.TryGetValue("retorno",out var next))data["retorno"]=next;
                break;
            case "lembrar-projeto":
                data["lembrete"]=DateTime.Today.AddDays(14).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
                break;
            case "dispensar-lembrete":
                data.Remove("lembrete");
                break;
            case "resolver-conversa": row.State="Concluída"; break;
            case "retomar-conversa": row.State=data.ContainsKey("origem")?"Publicada":"Ativo"; break;
            case "responder-conversa":
                var name="Resposta · "+row.Name;
                if(name.Length>240)name=name[..240];
                LawLinked("conversas",name,"Publicada",new(fields) {["nome"]=name,["data"]=Today(),["origem"]=row.Id.ToString(),
                    ["projeto"]=data["projeto"],["categoria"]="Mensagem"},"Resposta registrada");
                break;
            case "solicitar-revisao":
                if(row.Kind=="avisos")CheckBulletin(data);
                else await CheckWatchAsync(data,ct);
                data.Remove("decisao");
                row.State="Em análise";
                break;
            case "retirar-pedido":
                data["motivo"]=fields["motivo"];
                row.State="Rascunho";
                break;
            case "recusar-pedido":
                data["decisao"]=Today();
                data["motivo"]=fields["motivo"];
                row.State="Recusado";
                break;
            case "aprovar-pedido":
                if(row.Kind=="avisos")CheckBulletin(data);
                else await CheckDuplicateWatchAsync(row,data,ct);
                row.State=row.Kind=="avisos"?"Publicado":"Ativo";
                data["decisao"]=Today();
                break;
            case "pausar-monitoramento":
            case "encerrar-monitoramento":
            case "encerrar-aviso":
                data["motivo"]=fields["motivo"];
                row.State=action=="pausar-monitoramento"?"Pausado":"Encerrado";
                break;
            case "retomar-monitoramento":
                await CheckDuplicateWatchAsync(row,data,ct);
                row.State="Ativo";
                break;
            case "criar-padroes":
                await CreateDefaultVariablesAsync(data,ct);
                break;
            case "fechar-mes":
            case "reabrir-mes":
                await ToggleLawMonthAsync(row,data,action,fields,ct);
                break;
            default: throw new InvalidData("Operação indisponível.");
        }
    }
}
