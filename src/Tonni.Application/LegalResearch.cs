using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;
using static Tonni.Application.ExpansionDirectory;

namespace Tonni.Application;

public sealed record ResearchParty(Guid Id,string Name,string? Document);
public sealed record ResearchMatter(Guid Id,string Name,string Number,ResearchParty Client);
public sealed record ResearchHit(string Kind,Guid Id,string Title,string Detail);
public sealed record VehicleReturn(Guid Id,Guid Process,Guid Client,string Origin,string Reference,DateOnly Day,
    ResearchVehicle[] Vehicles,bool Manual);
public sealed record VehicleEntry(Guid Operation,Guid Process,string Document,string Mode,bool Confirmed,
    string Origin="",string Reference="",string Date="",string Vehicles="",bool Empty=false);

public sealed class LegalResearch(ExpansionDirectory d,LegalResearchSource source)
{
    private const string Returns="consulta-veiculos";
    public static readonly string[] States="AC AL AP AM BA CE DF ES GO MA MT MS MG PA PB PR PE PI RJ RN RS RO RR SC SP SE TO".Split(' ');
    public static bool CanRead(AllowedUnit unit)=>unit.Active && unit.Can(Permission.Clients) && unit.Can(Permission.Operations);
    public bool CanRegister=>CanRead(d.Access.Unit) && d.Access.Unit.Administrator;
    public string? Provider=>CanRegister && source.Branch==d.Access.BranchId ? source.Name : null;

    private void CheckAccess()
    {
        if(d.Slug!="advocacia" || !CanRead(d.Access.Unit))throw new AccessDenied();
        d.Resolve("clientes");
        d.Resolve("processos");
    }

    private async Task<ExpansionRecord[]> RowsAsync(string kind,CancellationToken ct)
    {
        d.Resolve(kind);
        return await d.Scope(kind).AsNoTracking().Where(x=>!x.Archived).OrderBy(x=>x.Name).ThenBy(x=>x.Id).ToArrayAsync(ct);
    }

    internal static string? Document(string? term) =>
        BrazilianTaxDocument.Normalize(term) is { } id && BrazilianTaxDocument.HasValidCheckDigits(id) ? id : null;

    private static ResearchParty Party(ExpansionRecord r) => new(r.Id,r.Name,Document(Read(r).GetValueOrDefault("documento")));
    public async Task<ResearchMatter[]> MattersAsync(CancellationToken ct)
    {
        CheckAccess();
        var clients=(await RowsAsync("clientes",ct)).Select(Party).ToDictionary(c=>c.Id.ToString());
        var matters=new List<ResearchMatter>();
        foreach(var r in await RowsAsync("processos",ct))
        {
            var info=Read(r);
            if(clients.TryGetValue(info.GetValueOrDefault("cliente",""),out var client))
                matters.Add(new(r.Id,r.Name,info.GetValueOrDefault("cnj",""),client));
        }
        return matters.ToArray();
    }

    internal static ResearchQuery Parse(string type,string term,string state)
    {
        term=term.Trim();
        if(!LegalResearchSource.Field(term,120))throw new InvalidData("Preencha o termo de pesquisa com até 120 caracteres.");
        switch(type)
        {
            case "nome" when term.Count(char.IsLetter)>=2: return new(type,term);
            case "nome": throw new InvalidData("Informe pelo menos duas letras do nome.");
            case "documento":return new(type,Document(term)??throw new InvalidData("Informe um CPF ou CNPJ válido."));
            case "oab":
                state=state.Trim().ToUpperInvariant();
                var code=ExpansionWorkflow.Registration(term);
                if(code.Length>24 || !code.Any(char.IsAsciiDigit) || !States.Contains(state)
                    || term.Any(c=>!char.IsAsciiLetterOrDigit(c) && c is not ('-' or ' ' or '.' or '/')))
                    throw new InvalidData("Confira o número de inscrição na OAB e selecione a UF.");
                return new(type,code,state);
            default:throw new InvalidData("Escolha a pesquisa por nome, CPF/CNPJ ou OAB.");
        }
    }

    public async Task<ResearchReply> ExternalAsync(Guid operation,string type,string term,string state,bool confirmed,CancellationToken ct)
    {
        CheckAccess();
        if(Provider==null)throw new AccessDenied();
        if(!confirmed)throw new InvalidData("Confirme a finalidade e o envio à fonte indicada.");
        return await source.FetchAsync(d.Access.BranchId,operation,Parse(type,term,state),ct);
    }

    public async Task<ResearchHit[]> SearchAsync(string type,string term,string state,CancellationToken ct)
    {
        CheckAccess();
        var query=Parse(type,term,state);
        var collation=CultureInfo.GetCultureInfo("pt-BR").CompareInfo;
        bool Match(string? text)=>!string.IsNullOrEmpty(text) && collation.IndexOf(text,query.Term,
            CompareOptions.IgnoreNonSpace|CompareOptions.IgnoreCase)>=0;
        var hits=new List<ResearchHit>();
        var clients=new Dictionary<string,string>();
        var lawyers=new Dictionary<string,string>();
        if(type!="oab")
        {
            foreach(var row in await RowsAsync("clientes",ct))
            {
                var client=Party(row);
                if(type=="nome" ? !Match(client.Name) : client.Document!=query.Term)continue;
                clients.Add(client.Id.ToString(),client.Name);
                hits.Add(new("clientes",client.Id,client.Name,"Cliente"+(client.Document==null?"":" · final "+client.Document[^4..])));
            }
        }
        if(type!="documento")
        {
            foreach(var row in await RowsAsync("advogados",ct))
            {
                var info=Read(row);
                var number=info.GetValueOrDefault("oab","");
                var uf=info.GetValueOrDefault("uf","");
                if(type=="nome" ? !Match(row.Name) : uf!=query.State || ExpansionWorkflow.Registration(number)!=query.Term)continue;
                lawyers.Add(row.Id.ToString(),row.Name);
                hits.Add(new("advogados",row.Id,row.Name,"OAB "+number+" · "+uf));
            }
        }
        // Uma inscrição associada apenas ao cliente não comprova vínculo com cada processo dele.
        var watches=new Dictionary<string,HashSet<string>>();
        if(lawyers.Count!=0)
            foreach(var row in (await RowsAsync("monitoramentos",ct)).Where(r=>r.State=="Ativo"))
            {
                var info=Read(row);
                if(!info.TryGetValue("processo",out var id) || !lawyers.TryGetValue(info["advogado"],out var lawyer))continue;
                if(!watches.ContainsKey(id))watches[id]=[];
                watches[id].Add(lawyer);
            }
        foreach(var row in await RowsAsync("processos",ct))
        {
            var data=Read(row);
            var reasons=new List<string>();
            if(clients.TryGetValue(data["cliente"],out var client))reasons.Add("Cliente "+client);
            if(type=="nome" && Match(data.GetValueOrDefault("partes")))reasons.Add("Nome nas partes");
            if(type=="nome" && Match(data.GetValueOrDefault("responsavel")))reasons.Add("Responsável");
            if(watches.TryGetValue(row.Id.ToString(),out var monitoring))reasons.Add("Monitoramento de "+string.Join(", ",monitoring));
            if(reasons.Count!=0)
                hits.Add(new("processos",row.Id,row.Name,string.Join(" · ",reasons.Append(data.GetValueOrDefault("cnj","")).Where(x=>x!=""))));
        }
        return hits.ToArray();
    }

    private static string Digest(Guid owner,string document)=>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(owner.ToString("N")+":"+document)));
    private async Task<(Guid Client,string Doc)> CheckMatterAsync(Guid process,string term,CancellationToken ct)
    {
        var p=await d.Scope("processos").AsNoTracking().SingleOrDefaultAsync(x=>x.Id==process && !x.Archived,ct)
            ?? throw new MissingRecord();
        var owner=Guid.Parse(Read(p)["cliente"]);
        var client=await d.Scope("clientes").AsNoTracking().SingleOrDefaultAsync(x=>x.Id==owner && !x.Archived,ct)
            ?? throw new MissingRecord();
        var id=Party(client).Document??throw new InvalidData("Atualize o documento no cadastro do cliente antes de consultar.");
        if(id!=Document(term))throw new InvalidData("O CPF ou CNPJ informado não corresponde ao cliente do processo.");
        return (owner,id);
    }

    private static ResearchVehicle[] Manual(VehicleEntry entry)
    {
        var lines=entry.Vehicles.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        if(entry.Empty!=(lines.Length==0))throw new InvalidData("Informe os veículos ou marque que a fonte não encontrou nenhum.");
        return LegalResearchSource.CheckVehicles(lines.Select(line=>{
            var fields=line.Split(';',2);
            return new ResearchVehicle(fields[0],fields.Length==2?fields[1]:"");
        }));
    }

    public async Task<Guid?> ConsultAsync(VehicleEntry entry,CancellationToken ct)
    {
        CheckAccess();
        if(!CanRegister)throw new AccessDenied();
        var (client,id)=await CheckMatterAsync(entry.Process,entry.Document,ct);
        if(entry.Mode=="historico")return null;
        if(!entry.Confirmed || entry.Operation==Guid.Empty)throw new InvalidData("Confirme a autorização e a finalidade da consulta.");
        var doc=Digest(client,id);
        var previous=await d.Scope(Returns).AsNoTracking().SingleOrDefaultAsync(r=>r.Id==entry.Operation,ct);
        if(previous!=null)
        {
            var prior=Read(previous);
            if(!previous.Archived && previous.AuthorId==d.Access.User.Id && prior["processo"]==entry.Process.ToString()
                && prior["documento"]==doc && prior["modo"]==entry.Mode && prior["pedido"]==Fingerprint(entry))return previous.Id;
            throw new InvalidData("Esta consulta já foi usada. Abra uma nova consulta.");
        }
        var origin=entry.Origin.Trim();
        var reference=entry.Reference.Trim();
        var day=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
        ResearchVehicle[] vehicles;
        if(entry.Mode=="fonte")
        {
            origin=Provider??throw new AccessDenied();
            var result=await source.FetchAsync(d.Access.BranchId,entry.Operation,new("veiculos",id),ct);
            reference=result.Reference;
            vehicles=result.Vehicles!;
            if((await CheckMatterAsync(entry.Process,entry.Document,ct))!=(client,id))throw new InvalidData("O vínculo com o cliente mudou.");
        }
        else if(entry.Mode=="registro")
        {
            if(!LegalResearchSource.Field(origin,80)|| !LegalResearchSource.Field(reference,100)
                || !DateOnly.TryParseExact(entry.Date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var received)
                || received>day)throw new InvalidData("Confira a fonte, o protocolo e a data do retorno. A data não pode ser futura.");
            day=received;
            vehicles=Manual(entry);
        }
        else throw new InvalidData("Selecione como consultar.");
        var record=new ExpansionRecord{Id=entry.Operation,CompanyId=d.Access.CompanyId,BranchId=d.Access.BranchId,
            AuthorId=d.Access.User.Id,Kind=Returns,Name="Consulta de veículos",State="Registrada"};
        d.Db.ExpansionRecords.Add(record);
        d.Write(record,new(){["cliente"]=client.ToString(),["processo"]=entry.Process.ToString(),["documento"]=doc,
            ["pedido"]=Fingerprint(entry),["origem"]=origin,["protocolo"]=reference,["modo"]=entry.Mode,
            ["data"]=day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),["veiculos"]=JsonSerializer.Serialize(vehicles)});
        d.RecordLinkedEvent(record,entry.Mode=="registro"?"Retorno informado":"Consulta à fonte");
        await d.Db.SaveChangesAsync(ct);
        return record.Id;
    }

    private static string Fingerprint(VehicleEntry request)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));

    public async Task<VehicleReturn[]> HistoryAsync(ResearchMatter[] matters,Guid? client,Guid? process,CancellationToken ct)
    {
        CheckAccess();
        if(!CanRegister)throw new AccessDenied();
        var allowed=matters.Where(p=>(!client.HasValue || client==p.Client.Id) && (!process.HasValue || process==p.Id)
            && p.Client.Document!=null).ToDictionary(p=>p.Id.ToString());
        var returns=new List<VehicleReturn>();
        foreach(var row in await d.Scope(Returns).AsNoTracking().Where(r=>!r.Archived).ToListAsync(ct))
        {
            var data=Read(row);
            if(!allowed.TryGetValue(data["processo"],out var matter) || matter.Client.Id.ToString()!=data["cliente"]
                || Digest(matter.Client.Id,matter.Client.Document!)!=data["documento"])continue;
            returns.Add(new(row.Id,matter.Id,matter.Client.Id,data["origem"],data["protocolo"],
                DateOnly.ParseExact(data["data"],"yyyy-MM-dd",CultureInfo.InvariantCulture),
                JsonSerializer.Deserialize<ResearchVehicle[]>(data["veiculos"])!,data["modo"]=="registro"));
        }
        return returns.OrderByDescending(x=>x.Day).ThenBy(x=>x.Id).ToArray();
    }

    public async Task WithdrawAsync(Guid id,CancellationToken ct)
    {
        CheckAccess();
        if(!CanRegister)throw new AccessDenied();
        var row=await d.GetAsync(Returns,id,ct);
        row.State="Retirada";
        row.Archived=true;
        d.Write(row,Read(row),true);
        d.RecordLinkedEvent(row,"Retirada do histórico");
        await d.Db.SaveChangesAsync(ct);
    }
}
