using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public static class OfficeInvoices
{
    public const string Issuers = "emitentes-notas", Notes = "notas-escritorio", Board = "central-emissao";
    public static bool Supports(string key) => key is Issuers or Notes or Board;
    public static readonly string[] States = ["Pendente","Conferida","XML conferido","Emitida","Cancelada","Erro"];
    internal static decimal Amount(Dictionary<string,string> data,string key) =>
        decimal.Parse(data.GetValueOrDefault(key,"0"),CultureInfo.InvariantCulture);
    internal static bool Digits(string value,int length) => value.Length==length && value.All(char.IsAsciiDigit);
    internal static string Document(string value,bool company=false)
    {
        var code=BrazilianTaxDocument.Normalize(value);
        if(code==null || company && code.Length!=14 || !BrazilianTaxDocument.HasValidCheckDigits(code))
            throw new InvalidData(company?"Confira o CNPJ do emitente.":"Corrija o CPF ou CNPJ no cadastro do destinatário.");
        return code;
    }

    internal static NfeLine[] Items(Dictionary<string,string> data)
    {
        var rows=JsonSerializer.Deserialize<List<Dictionary<string,string>>>(data.GetValueOrDefault("itensNota","[]"))??[];
        return rows.Select(r=>{
            var quantity=Amount(r,"quantidade");
            var price=Amount(r,"unitario");
            return new NfeLine(r["codigo"],quantity,price,decimal.Round(quantity*price,2,MidpointRounding.AwayFromZero));
        }).ToArray();
    }

    internal static void CheckItems(Dictionary<string,string> data,bool complete)
    {
        var goods=data["tipo"] is "NF-e" or "NFC-e";
        var items=Items(data);
        var shipping=Amount(data,"frete");
        if(!goods && (items.Length>0 || shipping>0 || data.ContainsKey("modalidade")))
            throw new InvalidData("Use produtos e transporte apenas em uma nota de mercadorias.");
        if(goods && complete && (items.Length==0 || !data.ContainsKey("modalidade")))
            throw new InvalidData("Inclua os produtos e selecione a modalidade do frete antes de conferir.");
        if(data.GetValueOrDefault("modalidade")=="Sem transporte" && shipping>0)
            throw new InvalidData("Retire o valor do frete ou selecione uma modalidade de transporte.");
        if(items.Length>0 && (items.Any(r=>r.Total<=0) || items.Sum(r=>r.Total)+shipping-Amount(data,"desconto")!=Amount(data,"valor")))
            throw new InvalidData("O valor líquido deve ser igual ao total dos produtos mais o frete menos o desconto.");
        if(!goods && complete && !data.ContainsKey("descricao"))
            throw new InvalidData("Descreva o serviço ou a operação antes de conferir.");
    }
}

internal sealed partial class ExpansionWorkflow
{
    private async Task SaveOfficeIssuerAsync(ExpansionRecord row,Dictionary<string,string> data,bool editing,CancellationToken ct)
    {
        string F(string key)=>Value(data,key);
        var tax=OfficeInvoices.Document(F("cnpj"),true);
        data["cnpj"]=tax;
        if(Slug=="contabilidade")
        {
            var company=await RefAsync("empresas",data,"empresa",ct);
            Need(tax==BrazilianTaxDocument.Normalize(Value(Read(company),"cnpj")),"O CNPJ deve ser o da empresa selecionada.");
        }
        Need(OfficeInvoices.Digits(F("municipio"),7),"Use os sete dígitos do código do município.");
        Need(F("codigoServico")=="" || OfficeInvoices.Digits(F("codigoServico"),6),"Use os seis dígitos do serviço.");
        Need(F("cep")=="" || OfficeInvoices.Digits(F("cep").Replace("-",""),8),"Confira o CEP do emitente.");
        Need(F("serie")=="" || F("serie").Length<=3 && F("serie").All(char.IsAsciiDigit),"Use até três dígitos na série da NF-e.");
        if(F("serie")!="")data["serie"]=int.Parse(F("serie"),CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
        Need(F("modo")!="MEI" || F("regime")=="MEI","Para o emissor MEI, selecione o regime MEI.");
        Need(F("modo")!="Homologação" || F("ambiente")=="Homologação","O modo de teste exige o ambiente de homologação.");
        Need(F("modo")!="Gateway" || F("gateway")!="","Informe a URL base do gateway.");
        foreach(var key in new[]{"gateway","prefeitura"})
            if(F(key)!="")
            {
                var url=new Uri(F(key));
                Need(url.Scheme==Uri.UriSchemeHttps && !url.IsLoopback && url.Query=="" && url.Fragment==""
                    && url.HostNameType==UriHostNameType.Dns,"Use uma URL pública HTTPS sem credenciais, parâmetros ou fragmento.");
            }
        Need(F("mensal")!="true" || F("contador")!="","Informe o e-mail do contador para o envio mensal.");
        if(editing)
        {
            var previous=Read(row);
            if(new[]{"cnpj","empresa","ambiente","serie"}.Any(key=>Value(previous,key)!=F(key)))
                Need(!await directory.Scope(OfficeInvoices.Notes).AnyAsync(n=>!n.Archived && n.Data.Contains(row.Id.ToString()),ct),
                    "Este emitente já possui notas. Mantenha a empresa, CNPJ, série e ambiente ou cadastre outro perfil.");
        }
        var existing=await directory.Scope(OfficeInvoices.Issuers).AsNoTracking()
            .Where(x=>!x.Archived && x.Id!=row.Id && x.Data.Contains(tax)).ToListAsync(ct);
        Need(!existing.Select(Read).Any(conf=>new[]{"cnpj","ambiente","serie"}.All(key=>Value(conf,key)==F(key))),
            "Este CNPJ já tem um perfil no ambiente e série selecionados.");
    }

    private async Task BindOfficeNoteAsync(Dictionary<string,string> data,bool checking,CancellationToken ct)
    {
        var profile=await RefAsync(OfficeInvoices.Issuers,data,"emitente",ct);
        var fields=Read(profile);
        var client=await RefAsync(Slug=="contabilidade"?"terceiros":"clientes",data,"cliente",ct);
        var recipient=Read(client);
        var companyVersion=0;
        if(Slug=="contabilidade")
        {
            var company=await RefAsync("empresas",data,"empresa",ct);
            companyVersion=company.Version;
            Need(fields["empresa"]==data["empresa"] && Value(recipient,"empresa")==data["empresa"],
                "O emitente e o destinatário devem pertencer à mesma empresa da carteira.");
            Need(BrazilianTaxDocument.Normalize(Value(Read(company),"cnpj"))==fields["cnpj"],"O CNPJ da empresa mudou. Revise o emitente.");
        }
        OfficeInvoices.CheckItems(data,checking);
        var revision=$"{profile.Version}/{client.Version}/{companyVersion}";
        if(checking && data.ContainsKey("versaoConferida"))
            Need(data["versaoConferida"]==revision,"Os cadastros mudaram. Volte ao rascunho e confira a nota novamente.");
        data["emissor"]=profile.Name;
        data["cnpjEmissor"]=fields["cnpj"];
        data["ambiente"]=fields["ambiente"];
        data["destinatario"]=client.Name;
        data["documentoCliente"]=Value(recipient,"documento");
        data["serie"]=data["tipo"] is "NF-e" or "NFC-e"?Value(fields,"serie"):"";
        if(!checking)return;
        data["documentoCliente"]=OfficeInvoices.Document(data["documentoCliente"]);
        if(data["tipo"]=="NFS-e")
        {
            Need(Value(fields,"municipal")!="" && Value(fields,"item")!="" && fields.ContainsKey("codigoServico")
                && fields.ContainsKey("iss"),"Complete a inscrição municipal, item, código do serviço e ISS do emitente.");
            Need(Value(fields,"clienteEmail")!="true" || Value(recipient,"email")!="","Informe um e-mail de cliente para preparar a NFS-e.");
        }
        if(data["tipo"] is "NF-e" or "NFC-e")
            Need(Value(fields,"ie")!="" && data["serie"]!="","Confira a inscrição estadual e a série do estabelecimento.");
        data["versaoConferida"]=revision;
        data["perfilConferido"]=JsonSerializer.Serialize(fields);
        data["emailConferido"]=Value(recipient,"email");
    }

    internal Task RecheckOfficeNoteAsync(Dictionary<string,string> data,CancellationToken ct)=>BindOfficeNoteAsync(data,true,ct);

    private async Task ActOfficeNoteAsync(ExpansionRecord row, Dictionary<string,string> data,string action,
        Dictionary<string,string> input,CancellationToken ct)
    {
        switch(action)
        {
            case "conferir-nota":
                await BindOfficeNoteAsync(data,true,ct);
                row.State="Conferida";
                data.Remove("motivo");
                break;
            case "revisar-nota":
            case "erro-nota":
                foreach(var key in new[]{"versaoConferida","perfilConferido","emailConferido","xmlId","xmlHash"})
                    data.Remove(key);
                if(action=="erro-nota")data["motivo"]=input["motivo"];
                row.State=action=="erro-nota"?"Erro":"Pendente";
                break;
            case "retorno-nota":
                await BindOfficeNoteAsync(data,true,ct);
                var number=input["numero"];
                Need(number.Length<=30 && number.All(char.IsAsciiDigit) && number.Any(ch=>ch!='0'),"Use um número de documento positivo de até 30 dígitos.");
                Need(!Earlier(input["emitidaEm"],data["data"]) && !Earlier(Today(),input["emitidaEm"]),
                    "A emissão deve estar entre a data da operação e hoje.");
                if(data["tipo"]=="NF-e" && data.TryGetValue("xmlId",out var keyXml))
                    Need(keyXml.Substring(25,9).TrimStart('0')==number.TrimStart('0'),"O número diverge do XML conferido.");
                var cnpj=data["cnpjEmissor"];
                var issued=await directory.Scope(OfficeInvoices.Notes).AsNoTracking()
                    .Where(r=>!r.Archived && (r.State=="Emitida" || r.State=="Cancelada") && r.Data.Contains(cnpj)).ToArrayAsync(ct);
                Need(!issued.Select(Read).Any(note=>new[]{"cnpjEmissor","ambiente","tipo","serie"}.All(k=>Value(note,k)==Value(data,k)) &&
                    (Value(note,"numero").TrimStart('0')==number.TrimStart('0') || Value(note,"protocolo")==input["protocolo"])),
                    "Já existe uma nota com esse número ou protocolo, inclusive entre as canceladas.");
                data["numero"]=number;
                data["protocolo"]=input["protocolo"];
                data["emitidaEm"]=input["emitidaEm"];
                row.State="Emitida";
                break;
            case "cancelamento-nota":
                Need(input["cancelamento"]!=data["protocolo"],"Informe o protocolo do cancelamento, diferente do de emissão.");
                data["cancelamento"]=input["cancelamento"];
                data["motivo"]=input["motivo"];
                row.State="Cancelada";
                break;
            default:throw new InvalidData("Ação de nota indisponível.");
        }
        data["situacao"]=row.State;
    }
}
