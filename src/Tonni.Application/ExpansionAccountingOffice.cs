using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;
using static Tonni.Application.AccountingInvitations;

namespace Tonni.Application;

public sealed record OfficePreferences(string DateFormat,int Decimals,string Regime,int PageSize)
{
    public static OfficePreferences Standard=>new("DD/MM/AAAA",2,"Simples Nacional",30);
    private static readonly CultureInfo Br=CultureInfo.GetCultureInfo("pt-BR");
    public string Date(DateOnly date)=>date.ToString(DateFormat switch{
        "AAAA-MM-DD"=>"yyyy-MM-dd","MM/DD/AAAA"=>"MM/dd/yyyy",_=>"dd/MM/yyyy"},Br);
    public string Currency(decimal value)=>value.ToString("C"+Decimals,Br);
    public static async Task<OfficePreferences> LoadAsync(ExpansionDirectory d,CancellationToken ct)
    {
        if(d.Slug!="contabilidade")throw new MissingRecord();
        var row=await d.Scope("preferencias-contabeis").AsNoTracking().SingleOrDefaultAsync(x=>!x.Archived && x.State=="Ativo",ct);
        if(row==null)return Standard;
        var fields=ExpansionDirectory.Read(row);
        return new(fields["dataPadrao"],int.Parse(fields["casas"],CultureInfo.InvariantCulture),fields["regime"],
            int.Parse(fields["itens"],CultureInfo.InvariantCulture));
    }
}

public sealed record OfficeSearch(string? Company=null,string? Status=null,string? Profile=null)
{
    public static bool Supported(string key)=>key is AccountingInvitations.Key or Inbox or "catalogo-contabil" or "encontros";
    public async Task<IQueryable<ExpansionRecord>> ApplyAsync(IQueryable<ExpansionRecord> query,string? term,CancellationToken ct)
    {
        if(!string.IsNullOrEmpty(Status))query=query.Where(r=>r.State==Status);
        if(!string.IsNullOrEmpty(Company))
        {
            if(!Guid.TryParse(Company,out var id))throw new InvalidData("Selecione uma empresa da filial.");
            var company=id.ToString();
            query=query.Where(r=>r.Data.Contains(company));
        }
        if(string.IsNullOrWhiteSpace(term) && string.IsNullOrEmpty(Company) && string.IsNullOrEmpty(Profile))return query;
        var choices=await query.ToListAsync(ct);
        var ids=choices.Where(r=>{
            var f=ExpansionDirectory.Read(r);
            return (string.IsNullOrEmpty(Company)||f.GetValueOrDefault("empresa")==Company) &&
                (string.IsNullOrEmpty(Profile)||f.GetValueOrDefault("perfil")==Profile) &&
                (string.IsNullOrWhiteSpace(term) || new[]{"nome","cnpj","email","texto","resposta","codigo","categoria","servico","ncm","lote"}
                    .Any(k=>f.GetValueOrDefault(k,"").Contains(term,StringComparison.CurrentCultureIgnoreCase)));
        }).Select(r=>r.Id).ToArray();
        return query.Where(r=>ids.Contains(r.Id));
    }
}

internal sealed partial class ExpansionWorkflow
{
    internal async Task PrepareClientImportAsync(ExpansionRecord row,Dictionary<string,string> data,bool editing,
        IReadOnlyList<ExpansionUpload> files,CancellationToken ct)
    {
        Need(Valid(data["validade"]),"Informe uma validade a partir de hoje.");
        if(editing)
        {
            Need(files.Count==0,"Para trocar a carteira, crie uma nova prévia.");
            foreach(var field in new[]{"linhas","previa","carteira"})data[field]=Read(row)[field];
            return;
        }
        Need(files.Count==1,"Anexe uma única planilha.");
        var rows=await ParseAsync(files[0],ct);
        await CheckNewClientsAsync(rows,ct);
        data["linhas"]=Format(rows.Length);
        data["previa"]=string.Join(Environment.NewLine,rows.Select(x=>$"{x.Name} · {x.Document} · {x.Email} · {x.Regime}"));
        data["carteira"]=JsonSerializer.Serialize(rows);
    }

    private async Task CheckNewClientsAsync(ClientImport[] rows,CancellationToken ct)
    {
        var active=await directory.Scope("empresas").AsNoTracking().Where(x=>!x.Archived).ToArrayAsync(ct);
        var documents=active.Select(x=>string.Concat(Value(Read(x),"cnpj").Where(char.IsAsciiDigit))).ToHashSet();
        Need(!rows.Any(x=>documents.Contains(x.Document)),"A carteira contém um CNPJ já cadastrado. Use o convite individual para empresas existentes.");
    }

    private async Task<ExpansionRecord> CurrentInvitationAsync(Dictionary<string,string> data,CancellationToken ct)
    {
        var invite=await RefAsync(AccountingInvitations.Key,data,"convite",ct);
        var link=Read(invite);
        Need(invite.State=="Aceito" && Live(invite,link) && link["empresa"]==data["empresa"],
            "Selecione um vínculo aceito e válido para a mesma empresa.");
        return invite;
    }

    private async Task SaveOfficeAsync(ExpansionRecord row,Dictionary<string,string> data,bool editing,CancellationToken ct)
    {
        switch(row.Kind)
        {
            case "empresas" when editing:
                if(Value(Read(row),"cnpj")!=data["cnpj"] && await InUseAsync("fiscal","empresa",row.Id,ct))
                    Need(Document(data["cnpj"])==Document(Read(row)["cnpj"]),"Não troque o CNPJ de uma empresa com notas fiscais.");
                if(Value(Read(row),"cnpj")!=data["cnpj"] && await InUseAsync(AccountingInvitations.Key,"empresa",row.Id,ct))
                {
                    var key=row.Id.ToString();
                    Need(!await directory.Scope(AccountingInvitations.Key).AnyAsync(x=>!x.Archived && x.Data.Contains(key) &&
                        (x.State=="Aceito" || x.State=="Aguardando aceite"),ct),"Revogue os acessos desta empresa antes de trocar o CNPJ.");
                }
                break;
            case AccountingInvitations.Key:
                var company=await RefAsync("empresas",data,"empresa",ct);
                data["cnpj"]=Document(Read(company)["cnpj"]);
                if(data.ContainsKey("escritorio"))data["escritorio"]=Document(data["escritorio"]);
                Need(Valid(data["validade"]),"Use uma validade a partir de hoje.");
                Need(Value(data,"xmls")!="true" || Value(data,"consulta")=="true" && Value(data,"destino")=="Contador",
                    "Para compartilhar XMLs, selecione Contador e autorize a consulta de notas.");
                break;
            case Inbox:
                await CurrentInvitationAsync(data,ct);
                data["origem"]="Escritório";
                break;
            case "preferencias-contabeis":
                if(data["status"]=="Ativo")
                    Need(!await directory.Scope(row.Kind).AnyAsync(x=>!x.Archived && x.Id!=row.Id && x.State=="Ativo",ct),
                        "Edite a preferência já ativa nesta filial.");
                row.State=data["status"];
                break;
        }
    }

    private async Task ActOfficeAsync(ExpansionRecord row,Dictionary<string,string> data,string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        switch(action)
        {
            case "revogar-convite":
                row.State=row.State=="Aceito"?"Revogado":"Cancelado";
                data["motivo"]=fields["motivo"];
                data.Remove("chavePortal");
                return;
            case "renovar-convite" or "emitir-convite":
                var owner=await RefAsync("empresas",data,"empresa",ct);
                Need(Document(Read(owner)["cnpj"])==data["cnpj"],"O CNPJ mudou. Atualize o convite.");
                if(action=="renovar-convite")data["validade"]=fields["validade"];
                Issue(data);
                row.State="Aguardando aceite";
                return;
            case "gerar-convites":
                Need(Valid(data["validade"]),"Atualize a validade antes de importar.");
                var clients=JsonSerializer.Deserialize<ClientImport[]>(data["carteira"])??[];
                Need(clients.Length>0,"Não há clientes para importar.");
                await CheckNewClientsAsync(clients,ct);
                foreach(var entry in clients)
                {
                    var firm=Add("empresas",entry.Name,"Ativo",new(){
                        ["nome"]=entry.Name,["cnpj"]=entry.Document,["regime"]=entry.Regime,["email"]=entry.Email
                    });
                    directory.RecordLinkedEvent(firm,"Importação da carteira");
                    var grant=new Dictionary<string,string>{
                        ["nome"]=entry.Name,["cnpj"]=entry.Document,["empresa"]=firm.Id.ToString(),["email"]=entry.Email,
                        ["destino"]="Empresa cliente",["validade"]=data["validade"],["lote"]=data["nome"],["importacao"]=row.Id.ToString()
                    };
                    Issue(grant);
                    var invite=Add(AccountingInvitations.Key,entry.Name,"Aguardando aceite",grant);
                    directory.RecordLinkedEvent(invite,"Convite pela carteira");
                }
                row.State="Importada";
                data["gerados"]=Format(clients.Length);
                return;
            default:
                await CurrentInvitationAsync(data,ct);
                if(action=="publicar-mensagem")
                {
                    data["enviado"]=Now();
                    row.State="Enviada";
                    return;
                }
                Need(data["origem"]!="Escritório","Somente o destinatário pode responder.");
                data.TryAdd("leitura",Now());
                if(action=="ler-mensagem")row.State="Lida";
                else
                {
                    data["resposta"]=fields["resposta"];
                    data["respondida"]=Now();
                    row.State="Respondida";
                }
                return;
        }
    }
}
