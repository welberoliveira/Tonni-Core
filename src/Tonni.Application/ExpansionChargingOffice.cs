using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed partial class ExpansionWorkflow
{
    private async Task<List<ExpansionRecord>> NetworkPeersAsync(ExpansionRecord row,CancellationToken ct) =>
        await directory.Scope(row.Kind).AsNoTracking().Where(x=>!x.Archived && x.Id!=row.Id).ToListAsync(ct);

    private static bool SameNetworkValue(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    private static string OfficeNow()=>DateTimeOffset.UtcNow.ToString("O",CultureInfo.InvariantCulture);
    private static bool NetworkAlias(string alias)=>alias.Length<=64 &&
        alias.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '/');

    private async Task SaveNetworkAsync(ExpansionRecord row,Dictionary<string,string> data,bool editing,CancellationToken ct)
    {
        var old=editing?Read(row):new Dictionary<string,string>();
        data["criadoEm"]=Value(old,"criadoEm",OfficeNow());
        switch(row.Kind)
        {
            case "comunicados":
                data["leituras"]=Value(old,"leituras","0");
                Need(data.ContainsKey("assunto")==data.ContainsKey("dicionario"),"Escolha o dicionário e informe o código do assunto em conjunto.");
                if(data.TryGetValue("assunto",out var code))
                {
                    var dict=await RefAsync("dicionarios-rede",data,"dicionario",ct);
                    var item=ChargingOffice.Rows(Read(dict),"termosRede").SingleOrDefault(x=>x["status"]=="Ativo" && SameNetworkValue(x["codigo"],code));
                    data["rotulo"]=item?["rotulo"]??throw new InvalidData("O assunto não está ativo no dicionário selecionado.");
                }
                break;
            case "retornos-rede":
                data["protocolo"]=row.Id.ToString("N")[..12].ToUpperInvariant();
                break;
            case "versoes-rede":
                Need(Version.TryParse(data["versao"],out var version),"Use uma versão numérica, como 1.2.0.");
                data["versao"]=version!.ToString();
                Need(!(await NetworkPeersAsync(row,ct)).Any(x=>SameNetworkValue(x.Name,row.Name) &&
                    Read(x)["tipo"]==data["tipo"] && Read(x)["versao"]==data["versao"]),"A versão já existe nesta plataforma.");
                break;
            case "parametros-rede":
                data["localidade"]="Brasil · BRL · America/Sao_Paulo";
                if(data["status"]=="Ativo")
                    Need(!(await NetworkPeersAsync(row,ct)).Any(x=>x.State=="Ativo"),"Já há uma configuração ativa na filial. Desative-a ou edite-a.");
                row.State=data["status"];
                break;
            case "meios-rede":
                Need(NetworkAlias(Value(data,"assinatura")) && NetworkAlias(Value(data,"verificacao")),
                    "Informe somente aliases do cofre, sem incluir o material das chaves.");
                if(data.TryGetValue("gateway",out var url))
                {
                    var uri=new Uri(url);
                    Need(uri.Scheme=="https" && uri.Query.Length==0 && uri.Fragment.Length==0,"Use HTTPS sem parâmetros no endereço do provedor.");
                }
                var amounts=ChargingOffice.Rows(data,"opcoesRecarga");
                Need(amounts.Length>0 && amounts.Select(x=>Number(x,"valor")).Distinct().Count()==amounts.Length,
                    "Informe ao menos um valor de pré-pagamento, sem repetições.");
                if(data["status"]=="Ativo")
                {
                    Need(amounts.Any(x=>x["status"]=="Ativo"),"Ative ao menos um valor para oferecer este canal.");
                    Need(!(await NetworkPeersAsync(row,ct)).Any(x=>x.State=="Ativo" && Read(x)["tipo"]==data["tipo"]),
                        "Já há um canal ativo para esse meio na filial.");
                }
                row.State=data["status"];
                break;
            case "dicionarios-rede":
                var entries=ChargingOffice.Rows(data,"termosRede");
                Need(entries.Length>0 && entries.Select(x=>x["codigo"]).Distinct(StringComparer.OrdinalIgnoreCase).Count()==entries.Length,
                    "Cadastre pelo menos um item e use códigos distintos.");
                Need(!(await NetworkPeersAsync(row,ct)).Any(x=>SameNetworkValue(Read(x)["tipo"],data["tipo"])),
                    "Já existe um dicionário com este identificador.");
                data["quantidade"]=entries.Count(x=>x["status"]=="Ativo").ToString(CultureInfo.InvariantCulture);
                data["termosRede"]=JsonSerializer.Serialize(entries.OrderBy(x=>Number(x,"ordem")).ThenBy(x=>x["codigo"],StringComparer.OrdinalIgnoreCase));
                row.State=data["status"];
                break;
            case "menu-rede":
                var path=data["destino"];
                var folder=path.StartsWith("grupo/",StringComparison.Ordinal);
                Need(folder==(data["tipo"]=="Diretório"),"Escolha um grupo para diretórios e uma tela para páginas e atalhos.");
                Need(!(await NetworkPeersAsync(row,ct)).Select(Read).Any(x=>x["perfil"]==data["perfil"] && x["destino"]==path),
                    "Já há uma preferência para este componente e perfil.");
                var source=directory.Module.Resource(path);
                data["permissao"]=folder?"Conforme as telas":source!.AdministrationOnly?"Administração":
                    source.RequiredPermission("recarga") switch { Permission.Finance=>"Financeiro", Permission.Reports=>"Relatórios", _=>"Operação" };
                row.State=data["status"];
                break;
        }
    }

    private async Task ActNetworkAsync(ExpansionRecord row,Dictionary<string,string> data,string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        var now=OfficeNow();
        switch(action)
        {
            case "publicar-comunicado":
                if(data.TryGetValue("assunto",out var code))
                {
                    var dict=await RefAsync("dicionarios-rede",data,"dicionario",ct);
                    Need(dict.State=="Ativo" && ChargingOffice.Rows(Read(dict),"termosRede")
                        .Any(x=>x["status"]=="Ativo" && SameNetworkValue(x["codigo"],code) && x["rotulo"]==data["rotulo"]),
                        "O dicionário mudou. Revise o assunto antes de publicar.");
                }
                row.State="Publicado";
                data["publicadoEm"]=now;
                break;
            case "ler-comunicado":
                data["leituras"]=Format(Number(data,"leituras")+1);
                break;
            case "publicar-versao":
                Need(!(await NetworkPeersAsync(row,ct)).Any(x=>x.State=="Vigente" && SameNetworkValue(x.Name,row.Name) &&
                    Read(x)["tipo"]==data["tipo"]),"Retire a versão vigente antes de publicar a próxima nesta plataforma.");
                data["publicadoEm"]=now;
                row.State="Vigente";
                break;
            case "retirar-versao" or "retirar-comunicado":
                data["motivo"]=fields["motivo"];
                data.Remove("publicadoEm");
                row.State="Rascunho";
                break;
            case "enviar-retorno":
                row.State="Enviado";
                break;
            case "responder-retorno":
                data["resposta"]=fields["resposta"];
                data["respondidoEm"]=now;
                row.State="Respondido";
                break;
            case "reabrir-retorno":
                var trail=Value(data,"historicoRetorno")+data["respondidoEm"]+" · "+data["resposta"]+
                    "\nReabertura em "+now+" · "+fields["motivo"]+"\n";
                Need(trail.Length<=48000,"O histórico atingiu o limite. Abra outro atendimento com este protocolo.");
                data["historicoRetorno"]=trail;
                data["motivo"]=fields["motivo"];
                data.Remove("respondidoEm");
                data.Remove("resposta");
                row.State="Reaberto";
                break;
            default:throw new InvalidData("Operação de atendimento desconhecida.");
        }
    }

    private async Task CheckNetworkCreditAsync(ExpansionRecord row,Dictionary<string,string> data,CancellationToken ct)
    {
        if(Value(data,"tipo")!="Pré-pagamento confirmado")
        {
            Need(!data.ContainsKey("canalRede") && !data.ContainsKey("referenciaExterna"),"Use pré-pagamento confirmado para associar um canal e um comprovante.");
            return;
        }
        Need(data.ContainsKey("canalRede") && data.ContainsKey("referenciaExterna"),"Selecione o canal e informe a referência externa do recebimento.");
        var channel=await RefAsync("meios-rede",data,"canalRede",ct);
        Need(channel.State=="Ativo" && ChargingOffice.Rows(Read(channel),"opcoesRecarga")
            .Any(x=>x["status"]=="Ativo" && Number(x,"valor")==Number(data,"valor")),
            "O canal ou o valor de pré-pagamento não está disponível.");
        Need(!(await NetworkPeersAsync(row,ct)).Select(Read).Any(x=>Value(x,"canalRede")==data["canalRede"]
            && SameNetworkValue(Value(x,"referenciaExterna"),data["referenciaExterna"])),"Esse comprovante já foi usado nesse canal.");
    }

    private async Task SetupChargingSessionAsync(Dictionary<string,string> data,CancellationToken ct)
    {
        var policy=await ChargingOffice.ActiveAsync(directory,ct);
        var manual=data["pagamento"] is "Manual em dinheiro" or "Manual por e-mail";
        if(manual && (!directory.Access.Unit.Administrator || !directory.Access.Unit.Can(Permission.Finance)))throw new AccessDenied();
        if(manual)
        {
            Need(!data.ContainsKey("motorista") && !data.ContainsKey("cartaoRede"),"Na carga manual deixe motorista e cartão em branco.");
            if(data["pagamento"]=="Manual por e-mail")
            {
                Need(data.ContainsKey("emailCarga"),"Informe o e-mail da carteira para a carga manual.");
                var people=await directory.Scope("motoristas").AsNoTracking().Where(x=>!x.Archived && x.State=="Ativo").ToListAsync(ct);
                var found=people.Where(x=>SameNetworkValue(Value(Read(x),"email"),data["emailCarga"])).ToArray();
                Need(found.Length==1,"Não há um único motorista ativo com esse e-mail na filial.");
                data["motorista"]=found[0].Id.ToString();
                data["permitirDebito"]=Value(policy,"permitirDebito","false");
            }
        }
        Need(!data.ContainsKey("emailCarga") || data["pagamento"]=="Manual por e-mail","O e-mail da carteira só é aceito no modo manual por e-mail.");
        data["precoBase"]=data["tarifaContratada"];
        data["fator"]=Value(policy,"fator","0");
        data["taxaRede"]=Value(policy,"somarTaxa")=="true"?Value(policy,"taxa","0"):"0";
        data["tarifaContratada"]=Format(Number(data,"precoBase")+Number(data,"taxaRede"));
    }
}
