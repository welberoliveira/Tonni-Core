using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;
using static Tonni.Application.ExpansionDirectory;

namespace Tonni.Application;

public sealed record OfficeInviteInput(string Action="",string Name="",string Subject="",string Text="",Guid? Message=null,
    Guid? Operation=null,string Category="mensagem",string Email="",string Month="");
public sealed record OfficeMessage(Guid Id,string Subject,string Body,string Sender,string State,string Reply,string Sent);
public sealed record OfficeSharedItem(string Type,string Name,string Date,string Status,string Amount);
public sealed record OfficePortal(string Company,string Target,string State,string Deadline,string[] Rights,
    IReadOnlyDictionary<string,string> Topics,OfficeMessage[] Messages,OfficeSharedItem[] Report,bool ReadReport,bool AllowXml=false,byte[]? XmlArchive=null);
internal sealed record ClientImport(string Name,string Document,string Email,string Regime);
public static partial class AccountingInvitations
{
    public const string Key="convites-contabeis", Inbox="mensagens-contabeis", Import="importar-carteira";
    internal static string Now()=>DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy HH:mm",CultureInfo.InvariantCulture);
    internal static string Document(string raw)
    {
        var text=string.Concat(raw.Where(char.IsAsciiDigit));
        if(text.Length!=14 || raw.Any(c=>!char.IsAsciiDigit(c)&&!" ./-".Contains(c)))
            throw new InvalidData("Informe os 14 dígitos do CNPJ.");
        return text;
    }
    internal static bool Valid(string? value)=>DateOnly.TryParseExact(value,"yyyy-MM-dd",out var date)
        && date>=ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
    internal static void Issue(Dictionary<string,string> values)
    {
        if(!Valid(values.GetValueOrDefault("validade")))throw new InvalidData("Use uma validade a partir de hoje.");
        values["chavePortal"]=Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        values["enviado"]=Now();
        values.Remove("aceito");
        values.Remove("assinante");
    }
    internal static bool Live(ExpansionRecord link,Dictionary<string,string> fields)=>
        !link.Archived && link.State is "Aceito" or "Aguardando aceite" && fields.GetValueOrDefault("chavePortal")?.Length==48 &&
        Valid(fields.GetValueOrDefault("validade"));
    public static async Task<string?> TicketAsync(ExpansionDirectory d,Guid id,CancellationToken ct)
    {
        if(d.Slug!="contabilidade")throw new MissingRecord();
        d.Resolve(Key);
        var link=await d.Scope(Key).AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(link==null)return null;
        var fields=Read(link);
        return Live(link,fields)?id.ToString("N")+"."+fields["chavePortal"]:null;
    }

    internal static async Task<ClientImport[]> ParseAsync(ExpansionUpload file,CancellationToken ct)
    {
        if(file.Content.Length is 0 or >98304 || !file.Name.EndsWith(".csv",StringComparison.OrdinalIgnoreCase))
            throw new InvalidData("Escolha um CSV de até 96 KB.");
        using var stream=new MemoryStream(file.Content,false);
        var (rows,_)=await ImportSheet.ReadAsync(new(file.Name,stream,file.Content.Length),100,98304,ct);
        if(rows.Count is <2 or >101 || rows.Any(x=>x.Error!=null || x.Cells.Count!=4 || x.Cells.Values.Any(c=>c.Formula)))
            throw new InvalidData("Confira as quatro colunas e informe de 1 a 100 empresas, sem fórmulas.");
        var keys=rows[0].Cells.Keys.Order().ToArray();
        if(!keys.Select(k=>ImportSheet.Key(rows[0].Cells[k].Value)).SequenceEqual(new[]{"NOME","CNPJ","EMAIL","REGIME"}))
            throw new InvalidData("Use as colunas nome, cnpj, email e regime, nessa ordem.");
        var seen=new HashSet<string>();
        return rows.Skip(1).Select((line,index)=>{
            string Cell(int n)=>line.Cells.TryGetValue(keys[n],out var value)?value.Value.Trim():"";
            var entry=new ClientImport(Cell(0),Document(Cell(1)),Cell(2),Cell(3));
            if(entry.Name.Length is <1 or >240 || entry.Name.Any(char.IsControl) || !seen.Add(entry.Document)
                || entry.Email.Length>254 || !MailAddress.TryCreate(entry.Email,out var mail) || mail.Address!=entry.Email ||
                entry.Regime is not ("Simples Nacional" or "Lucro Presumido" or "Lucro Real"))
                throw new InvalidData($"Confira o nome, CNPJ único, e-mail e regime na linha {index+2}.");
            return entry;
        }).ToArray();
    }

    private static readonly Dictionary<string,string> Requests=new(){
        ["mensagem"]="Mensagem",["nfe"]="Solicitar NF-e",["nfce"]="Solicitar NFC-e",["nfse"]="Solicitar NFS-e",
        ["cancelar"]="Solicitar cancelamento",["editar"]="Solicitar alteração cadastral"
    };
    private static bool Matches(ExpansionRecord row,string token)
    {
        var values=Read(row);
        return Live(row,values) && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(token[33..]),
            Encoding.ASCII.GetBytes(values["chavePortal"]));
    }
    private static void ExternalEvent(TonniDb db,ExpansionRecord row,string action,Dictionary<string,string> fields,bool created=false)
    {
        if(!created)row.Version++;
        row.Changed=DateTimeOffset.UtcNow;
        row.Data=JsonSerializer.Serialize(fields);
        db.ExpansionEvents.Add(new ExpansionEvent{
            CompanyId=row.CompanyId,BranchId=row.BranchId,AuthorId=Guid.Empty,RecordId=row.Id,OperationId=Guid.NewGuid(),
            Action="Portal · "+action,State=row.State,RecordVersion=row.Version,Fingerprint="",Created=row.Changed
        });
    }

    public static async Task<OfficePortal?> VisitAsync(TonniDb db,string? ticket,OfficeInviteInput input,CancellationToken ct)
    {
        if(db.ProductSlug!="contabilidade" || ticket is not {Length:81} || ticket[32]!='.' ||
            !Guid.TryParseExact(ticket[..32],"N",out var id) || !ticket[33..].All(char.IsAsciiHexDigit))return null;
        if(db.Database.CurrentTransaction==null)throw new InvalidOperationException("O portal exige uma transação.");
        var links=db.ExpansionRecords.IgnoreQueryFilters().Where(x=>x.Kind==Key && x.Id==id && !x.Archived);
        var initial=await links.AsNoTracking().SingleOrDefaultAsync(ct);
        if(initial==null || !Matches(initial,ticket) || !await DbScope.LockCompanyAsync(db,initial.CompanyId,ct,true)
            || !await DbScope.LockActiveBranchAsync(db,initial.CompanyId,initial.BranchId,ct))return null;
        var access=await links.SingleOrDefaultAsync(x=>x.CompanyId==initial.CompanyId && x.BranchId==initial.BranchId,ct);
        if(access==null || !Matches(access,ticket))return null;
        var values=Read(access);
        if(!Guid.TryParse(values.GetValueOrDefault("empresa"),out var firmId))return null;
        var scope=db.ExpansionRecords.IgnoreQueryFilters().Where(r=>r.CompanyId==initial.CompanyId && r.BranchId==initial.BranchId && !r.Archived);
        var firm=await scope.AsNoTracking().SingleOrDefaultAsync(r=>r.Id==firmId && r.Kind=="empresas",ct);
        if(firm==null || Document(Read(firm)["cnpj"])!=values["cnpj"])return null;
        var topics=Requests.Where(p=>p.Key=="mensagem" || values.GetValueOrDefault(p.Key)=="true").ToDictionary();
        bool report=values.GetValueOrDefault("consulta")=="true";
        var rights=topics.Values.ToList();
        if(report)rights.Add("Consultar notas, obrigações e relatório");
        bool xml=report && values["destino"]=="Contador" && values.GetValueOrDefault("xmls")=="true";
        if(xml)rights.Add("Baixar XMLs de NF-e por competência");
        OfficePortal Result(OfficeMessage[] messages,OfficeSharedItem[] items)=>new(firm.Name,values["destino"],access.State,
            values["validade"],rights.ToArray(),topics,messages,items,access.State=="Aceito" && report,access.State=="Aceito" && xml);
        if(access.State=="Aguardando aceite")
        {
            if(input.Action=="recusar")
            {
                access.State="Recusado";
                values.Remove("chavePortal");
                ExternalEvent(db,access,"Convite recusado",values);
                await db.SaveChangesAsync(ct);
                return Result([],[]);
            }
            if(input.Action!="aceitar")return Result([],[]);
            if(input.Name.Trim().Length is <2 or >120 || input.Name.Any(char.IsControl))throw new InvalidData("Informe seu nome para aceitar.");
            access.State="Aceito";
            values["assinante"]=input.Name.Trim();
            values["aceito"]=Now();
            ExternalEvent(db,access,"Convite aceito",values);
        }
        string linkId=id.ToString(),company=firmId.ToString();
        if(input.Action=="baixar-xml")
        {
            if(access.State!="Aceito" || !xml || !string.Equals(input.Email.Trim(),values["email"],StringComparison.OrdinalIgnoreCase))
                throw new InvalidData("Verifique o e-mail autorizado e a permissão para baixar XMLs.");
            var bytes=await DownloadXmlAsync(db,access,company,values["cnpj"],scope,input.Month,ct);
            return Result([],[]) with {XmlArchive=bytes};
        }
        var rows=(await scope.Where(r=>r.Kind==Inbox && r.State!="Rascunho" && r.Data.Contains(linkId))
            .OrderByDescending(r=>r.Changed).ThenBy(r=>r.Id).ToListAsync(ct)).Where(r=>{
                var data=Read(r);
                return data.GetValueOrDefault("convite")==linkId && data.GetValueOrDefault("empresa")==company;
            }).ToList();
        if(input.Action=="enviar")
        {
            var subject=input.Subject.Trim();
            var body=input.Text.Trim();
            if(input.Operation is not Guid op || op==Guid.Empty || !topics.TryGetValue(input.Category,out var category)
                || subject.Length is <1 or >160 || subject.Any(char.IsControl) || body.Length is <1 or >6000)
                throw new InvalidData("Confira o assunto, o tipo autorizado e o texto da mensagem.");
            var prior=rows.Select(Read).FirstOrDefault(d=>d.GetValueOrDefault("envio")==op.ToString());
            var name=input.Category=="mensagem"?subject:category+" · "+subject;
            if(prior!=null && (prior["nome"]!=name || prior["texto"]!=body))throw new InvalidData("Reabra o formulário para uma nova mensagem.");
            if(prior==null)
            {
                var msg=new ExpansionRecord{CompanyId=access.CompanyId,BranchId=access.BranchId,Kind=Inbox,Name=name,
                    State="Não lida",AuthorId=Guid.Empty};
                db.ExpansionRecords.Add(msg);
                ExternalEvent(db,msg,"Nova mensagem",new(){
                    ["nome"]=name,["texto"]=body,["origem"]=values["destino"],["enviado"]=Now(),
                    ["empresa"]=company,["convite"]=linkId,["envio"]=op.ToString()
                },true);
                rows.Insert(0,msg);
            }
        }
        if(input.Action is "ler" or "responder")
        {
            var message=rows.SingleOrDefault(x=>x.Id==input.Message)??throw new InvalidData("Mensagem indisponível.");
            var data=Read(message);
            if(data["origem"]!="Escritório" || message.State=="Respondida")throw new InvalidData("Esta mensagem não aguarda uma resposta.");
            if(input.Action=="responder")
            {
                if(input.Text.Trim().Length is <1 or >6000)throw new InvalidData("Informe uma resposta de até 6.000 caracteres.");
                data["resposta"]=input.Text.Trim();
                data["respondida"]=Now();
                message.State="Respondida";
            }
            else message.State="Lida";
            data.TryAdd("leitura",Now());
            ExternalEvent(db,message,message.State,data);
        }
        await db.SaveChangesAsync(ct);
        List<OfficeSharedItem> items=[];
        if(report)
        {
            var docs=await scope.AsNoTracking().Where(x=>(x.Kind=="fiscal" || x.Kind=="obrigacoes") && x.Data.Contains(company))
                .OrderByDescending(x=>x.Changed).ToListAsync(ct);
            foreach(var row in docs)
            {
                var d=Read(row);
                if(d.GetValueOrDefault("empresa")!=company)continue;
                items.Add(new(row.Kind=="fiscal"?"Nota · "+d.GetValueOrDefault("tipo"):"Obrigação",row.Name,d.GetValueOrDefault("data",""),
                    row.State,decimal.TryParse(d.GetValueOrDefault("valor"),NumberStyles.Number,CultureInfo.InvariantCulture,out var amount)?
                    amount.ToString("C2",CultureInfo.GetCultureInfo("pt-BR")):"—"));
            }
        }
        return Result(rows.Select(r=>{
            var d=Read(r);
            return new OfficeMessage(r.Id,r.Name,d["texto"],d["origem"],r.State,d.GetValueOrDefault("resposta",""),d["enviado"]);
        }).ToArray(),items.ToArray());
    }
}
