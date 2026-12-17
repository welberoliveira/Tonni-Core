using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record LogisticsChange(string Field,string Before,string After);
public sealed record LogisticsAttachment(Guid Id,Guid RecordId,string Page,string Record,string File,string Type,int Bytes);
public sealed record LogisticsHistory(Guid Id,Guid RecordId,string Page,string Record,string Action,string Actor,
    DateTimeOffset Date,int Version,string State,LogisticsChange[]? Changes);
public sealed record LogisticsOfficePage(string Key,string Search,string Kind,string From,string To,int Current,int Count,long Bytes,
    Dictionary<string,string> Sections,LogisticsHistory[] Events,LogisticsAttachment[] Files)
{
    public const int Size=30;
    public string[] Columns=>Key=="arquivos-logistica"?["Rotina","Registro","Arquivo","Tipo","Bytes"]:
        ["Data","Filial","Usuário","Rotina","Registro","Ação","Versão","Situação","Campo","Anterior","Novo"];
    public IEnumerable<string[]> Export(string branch)
    {
        foreach(var file in Files)yield return [Sections[file.Page],file.Record,file.File,file.Type,file.Bytes.ToString()];
        foreach(var entry in Events)
        {
            var fields=entry.Changes is {Length:>0}?entry.Changes:
                [new LogisticsChange(entry.Changes==null?"Sem comparação histórica":"Sem diferença nos campos exibidos","","")];
            foreach(var diff in fields)yield return [
                entry.Date.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy HH:mm:ss",CultureInfo.InvariantCulture),
                branch,entry.Actor,Sections[entry.Page],entry.Record,entry.Action,entry.Version.ToString(),entry.State,
                diff.Field,diff.Before,diff.After];
        }
    }
}

public sealed partial class ExpansionDirectory
{
    // Cópia histórica interna, sem participação nos saldos ou nos vínculos editáveis.
    private const string DiffKind="historico-operacional";
    private void CaptureLogisticsEvent(ExpansionRecord row,ExpansionEvent item)
    {
        if(product.Slug!="logistica")return;
        var resource=Module.Source(row.Kind);
        if(resource==null)return;
        var entry=db.Entry(row);
        var added=entry.State==EntityState.Added;
        var before=added?new Dictionary<string,string>():
            JsonSerializer.Deserialize<Dictionary<string,string>>(entry.Property(r=>r.Data).OriginalValue)??[];
        var after=Read(row);
        var changes=new List<LogisticsChange>();
        void Add(string label,string? oldValue,string? newValue,bool hide=false)
        {
            if(oldValue==newValue)return;
            string Format(string? value)=>string.IsNullOrEmpty(value)?"—":hide?"Protegido":value;
            changes.Add(new(label,Format(oldValue),Format(newValue)));
        }
        if(!resource.Fields.Any(f=>f.Key=="nome"))
            Add("Registro",added?null:entry.Property(r=>r.Name).OriginalValue,row.Name);
        Add("Situação",added?null:entry.Property(r=>r.State).OriginalValue,row.State);
        if(row.Archived)Add("Arquivado","Não","Sim");
        foreach(var field in resource.Fields)
        {
            if(field.Kind=="file" || field.Key is "status" or "senha" or "pin" or "chavePortal")continue;
            bool mask=field.Kind is "email" or "tel" or "password" or "textarea" ||
                field.Key is "documento" or "cpf" or "cnpj" or "cnh" or "endereco" or "logradouro" or "cep" or "destinatario" or "chavePix";
            Add(field.Label,before.GetValueOrDefault(field.Key),after.GetValueOrDefault(field.Key),mask);
        }
        foreach(var group in resource.Groups??[])Add(group.Label,before.GetValueOrDefault(group.Key),after.GetValueOrDefault(group.Key),true);
        if(row.Kind=="lotes")
            foreach(var (key,label) in new[]{("fisico","Saldo físico"),("reservado","Reserva"),("saldo","Saldo livre")})
                Add(label,before.GetValueOrDefault(key),after.GetValueOrDefault(key));
        // Compartilha o ID do evento na outra tabela. Mantém a leitura disponível após o arquivamento da origem.
        db.ExpansionRecords.Add(new ExpansionRecord{
            Id=item.Id,CompanyId=row.CompanyId,BranchId=row.BranchId,Kind=DiffKind,Name=row.Name,State=row.State,
            AuthorId=item.AuthorId,Changed=item.Created,Archived=true,
            Data=JsonSerializer.Serialize(new Dictionary<string,string>{{"campos",JsonSerializer.Serialize(changes)}})
        });
    }

    public async Task<LogisticsOfficePage> OfficeLogisticsAsync(string key,string? search,string? type,
        string? from,string? to,int? page,bool export,CancellationToken ct)
    {
        if(Slug!="logistica" || key is not ("arquivos-logistica" or "auditoria-logistica"))throw new MissingRecord();
        Resolve(key);
        var files=key=="arquivos-logistica";
        var term=search?.Trim()??"";
        var kind=type??"";
        var index=Math.Clamp(page??1,1,100000);
        if(term.Length>120)throw new InvalidData("A busca aceita até 120 caracteres.");
        var resources=Module.Resources.Where(r=>MayRead(r,Slug,access.Unit) && r.Key!=Permission.DispatchCheck)
            .GroupBy(r=>r.Kind).Select(g=>g.FirstOrDefault(x=>x.Create)??g.First()).ToDictionary(x=>x.Kind);
        var sections=resources.Values.OrderBy(x=>x.Label).ToDictionary(x=>x.Key,x=>x.Label);
        if(kind!=""&&!sections.ContainsKey(kind))throw new InvalidData("Confira a rotina selecionada.");
        var kinds=resources.Where(x=>kind=="" || x.Value.Key==kind).Select(x=>x.Key).ToArray();
        var records=db.ExpansionRecords.AsNoTracking().Where(x=>x.CompanyId==access.CompanyId &&
            x.BranchId==access.BranchId && kinds.Contains(x.Kind));
        if(files)
        {
            var query=from file in db.ExpansionFiles.AsNoTracking()
                      join row in records on file.RecordId equals row.Id
                      where file.CompanyId==access.CompanyId && file.BranchId==access.BranchId && !row.Archived
                          && (term=="" || file.Name.Contains(term) || file.ContentType.Contains(term) || row.Name.Contains(term))
                      orderby row.Changed descending,file.Id
                      select new {file.Id,file.RecordId,row.Kind,Record=row.Name,File=file.Name,file.ContentType,Bytes=file.Content.Length};
            var total=await query.CountAsync(ct);
            var bytes=await query.SumAsync(x=>(long)x.Bytes,ct);
            var result=await (export?query.AsQueryable():query.Skip((index-1)*30).Take(30)).ToListAsync(ct);
            return new(key,term,kind,"","",index,total,bytes,sections,[],
                result.Select(x=>new LogisticsAttachment(x.Id,x.RecordId,resources[x.Kind].Key,x.Record,x.File,x.ContentType,x.Bytes)).ToArray());
        }
        var today=ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        DateOnly Day(string? value,DateOnly defaultDay)=>string.IsNullOrWhiteSpace(value)?defaultDay:
            DateOnly.TryParseExact(value,"yyyy-MM-dd",out var day)?day:throw new InvalidData("Data inválida.");
        var first=Day(from,today.AddDays(-29));
        var last=Day(to,today);
        if(first>last || last==DateOnly.MaxValue || last.DayNumber-first.DayNumber>365)throw new InvalidData("Escolha um período de até 366 dias.");
        DateTimeOffset Utc(DateOnly day)=>new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(-3)).ToUniversalTime();
        var start=Utc(first);
        var end=Utc(last.AddDays(1));
        var events=from e in db.ExpansionEvents.AsNoTracking()
                   join row in records on e.RecordId equals row.Id
                   join user in db.Accounts.AsNoTracking() on e.AuthorId equals user.Id into authors
                   from actor in authors.DefaultIfEmpty()
                   where e.CompanyId==access.CompanyId && e.BranchId==access.BranchId && e.Created>=start && e.Created<end
                       && (term=="" || row.Name.Contains(term) || e.Action.Contains(term) || actor!=null && actor.Name.Contains(term))
                   orderby e.Created descending,e.Id
                   select new {e.Id,e.RecordId,row.Kind,row.Name,e.Action,e.State,e.RecordVersion,e.Created,Actor=actor==null?"Conta indisponível":actor.Name};
        var count=await events.CountAsync(ct);
        var list=await (export?events.AsQueryable():events.Skip((index-1)*30).Take(30)).ToListAsync(ct);
        var ids=list.Select(x=>x.Id).ToArray();
        var details=(await Scope(DiffKind).AsNoTracking().Where(x=>ids.Contains(x.Id)).ToListAsync(ct))
            .ToDictionary(x=>x.Id,x=>JsonSerializer.Deserialize<LogisticsChange[]>(Read(x)["campos"]));
        return new(key,term,kind,first.ToString("yyyy-MM-dd"),last.ToString("yyyy-MM-dd"),index,count,0,sections,
            list.Select(x=>new LogisticsHistory(x.Id,x.RecordId,resources[x.Kind].Key,x.Name,x.Action,x.Actor,x.Created,
                x.RecordVersion,x.State,details.GetValueOrDefault(x.Id))).ToArray(),[]);
    }
}
