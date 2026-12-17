using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WarehouseColumn(string Key,string Label,bool Required);
public sealed record WarehouseImportLine(int Line,string Name,string Note,string? Error);
public sealed record WarehousePreview(string Kind,string FileName,string? Depositor,WarehouseImportLine[] Lines,
    string? Ticket,int Records);

public sealed partial class ExpansionDirectory
{
    public static readonly string[] WarehouseTargets=["produtos","depositantes","fornecedores","transportadoras","armazens","enderecos","pedidos"];
    private sealed record WarehouseSource(int Line,Dictionary<string,string> Data);
    private sealed record WarehouseTicket(string Kind,string Name,Guid? Depositor,WarehouseSource[] Source,string Signature);
    private sealed record WarehouseDraft(int Line,Dictionary<string,string> Fields,string Note,int Version);
    private const int WarehouseLimit=200;

    public WarehouseColumn[] WarehouseColumns(string target)
    {
        if (Slug!="logistica" || !WarehouseTargets.Contains(target)) throw new MissingRecord();
        Resolve("importar-planilha");
        var resource=Resolve(target);
        if(target=="pedidos")
        {
            Resolve("depositantes");
            return [
                new("nome","Referência do pedido",true),new("sku","SKU do produto",true),new("lote","Número do lote, opcional",false),
                new("quantidade","Unidades inteiras",true),new("data","Data programada",true),
                new("obs","Observações",false),new("conferenciaSaida","Conferência cega de saída",false)
            ];
        }
        return resource.Fields.Where(f=>!f.Calculated && f.Kind!="file")
            .Select(f=>new WarehouseColumn(f.Key,f.Key=="armazem"?"Código do armazém":f.Label,f.Required)).ToArray();
    }

    public byte[] WarehouseTemplate(string target,bool excel)
    {
        var headers=WarehouseColumns(target).Select(c=>c.Key).ToArray();
        return excel?SpreadsheetExport.Write("Importação",headers,headers.Select(_=>24).ToArray(),[]):
            Encoding.UTF8.GetBytes("\uFEFF"+string.Join(';',headers)+"\r\n");
    }

    private ITimeLimitedDataProtector WarehouseProtector(IDataProtectionProvider keys) =>
        keys.CreateProtector("Tonni.Logistica.Planilhas.v1",Access.CompanyId.ToString(),Access.BranchId.ToString(),Access.User.Id.ToString())
            .ToTimeLimitedDataProtector();

    public async Task<WarehousePreview> PreviewWarehouseAsync(string target,Guid? depositor,Upload upload,IDataProtectionProvider keys,CancellationToken ct)
    {
        var schema=WarehouseColumns(target);
        if(target!="pedidos") depositor=null;
        var name=Path.GetFileName(upload.Name.Replace('\\','/'));
        if (name.Length is 0 or >180 || name.Any(char.IsControl)) throw new InvalidData("Confira o nome da planilha.");
        if (upload.Length is <1 or >UploadLimit) throw new InvalidData("Selecione uma planilha de até 3 MB.");
        using var bytes=new MemoryStream();
        await upload.Content.CopyToAsync(bytes,ct);
        if (bytes.Length!=upload.Length || !await files.CleanAsync(bytes.ToArray(),ct))
            throw new InvalidData("A verificação recusou a planilha.");
        bytes.Position=0;
        var filename=Path.GetExtension(name).Equals(".txt",StringComparison.OrdinalIgnoreCase)?"dados.csv":name;
        var (rows,epoch)=await ImportSheet.ReadAsync(new(filename,bytes,bytes.Length),WarehouseLimit,UploadLimit,ct);
        if (rows.Count is <2 or >WarehouseLimit+1) throw new InvalidData("Inclua um cabeçalho e de 1 a 200 linhas de dados.");
        var header=rows[0];
        var columns=new Dictionary<int,string>();
        if (header.Error!=null || header.Cells.Values.Any(c=>c.Formula)) throw new InvalidData("Confira o cabeçalho da planilha.");
        foreach (var (index,cell) in header.Cells)
        {
            var text=ImportSheet.Key(cell.Value);
            if(text=="") continue;
            var field=schema.FirstOrDefault(f=>ImportSheet.Key(f.Key)==text || ImportSheet.Key(f.Label)==text);
            if (field is null || columns.ContainsValue(field.Key)) throw new InvalidData("Coluna desconhecida ou repetida. Confira o modelo de "+target+".");
            columns[index]=field.Key;
        }
        foreach (var f in schema.Where(c=>c.Required && !columns.ContainsValue(c.Key)))
            throw new InvalidData("Inclua a coluna "+f.Key+".");
        var source=new List<WarehouseSource>();
        var types=Resolve(target).Fields.ToDictionary(f=>f.Key);
        foreach(var row in rows.Skip(1))
        {
            if(row.Error!=null) throw new InvalidData($"Linha {row.Line}. {row.Error}");
            var data=new Dictionary<string,string>();
            foreach(var (index,cell) in row.Cells)
            {
                if (cell.Formula) throw new InvalidData($"Linha {row.Line}. Substitua as fórmulas pelos valores.");
                var value=cell.Value.Trim();
                if (value=="") continue;
                if (!columns.TryGetValue(index,out var key)) throw new InvalidData($"Linha {row.Line}. Há um valor sem cabeçalho.");
                var field=types.GetValueOrDefault(key);
                if (field?.Kind=="date")
                    value=ImportSheet.Date(value,cell.Numeric,epoch)?.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)??value;
                else if(field?.Kind=="number") value=value.Replace(',','.');
                else if(field?.Kind=="checkbox") value=ImportSheet.Key(value) switch {
                    "SIM" or "TRUE" or "1"=>"true", "NAO" or "FALSE" or "0"=>"false", _=>value
                };
                else if(field?.Options is { Length: >0 } options)
                    value=options.FirstOrDefault(o=>ImportSheet.Key(o.Value)==ImportSheet.Key(value))?.Value??value;
                data.Add(key,value);
            }
            source.Add(new(row.Line,data));
        }
        var ticket=new WarehouseTicket(target,name,depositor,source.ToArray(),"");
        var plan=await WarehousePlanAsync(ticket,ct);
        var payload=JsonSerializer.Serialize(ticket with { Signature=plan.Signature });
        if (payload.Length>650000) throw new InvalidData("Divida a planilha em arquivos menores para a conferência.");
        var token=plan.Errors.Count==0 ? WarehouseProtector(keys).Protect(payload,TimeSpan.FromMinutes(20)) : null;
        var lines=source.Select(row=>new WarehouseImportLine(row.Line,row.Data.GetValueOrDefault("nome")??"—",
            string.Join(" • ",plan.Drafts.Where(r=>r.Line==row.Line).Select(r=>r.Note)),plan.Errors.GetValueOrDefault(row.Line))).ToArray();
        return new(target,name,plan.Depositor,lines,token,plan.Drafts.Count);
    }

    public async Task<(string Kind,int Count)> ConfirmWarehouseAsync(string token,IDataProtectionProvider keys,CancellationToken ct)
    {
        if (Slug!="logistica") throw new MissingRecord();
        WarehouseTicket ticket;
        try
        {
            var payload=WarehouseProtector(keys).Unprotect(token);
            ticket=JsonSerializer.Deserialize<WarehouseTicket>(payload)??throw new CryptographicException();
        }
        catch (Exception error) when (error is CryptographicException or FormatException or JsonException or ArgumentNullException)
        { throw new InvalidData("A prévia expirou ou pertence a outro acesso. Confira a planilha novamente."); }
        WarehouseColumns(ticket.Kind);
        var operation=Guid.NewGuid();
        await PrepareWriteAsync(Resolve(ticket.Kind),new(operation,0,null),ct);
        var hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{ticket.Kind,ticket.Depositor,
            Rows=ticket.Source.Select(r=>r.Data.OrderBy(f=>f.Key,StringComparer.Ordinal).ToArray())})));
        if (await Db.ExpansionEvents.AnyAsync(e=>e.CompanyId==Access.CompanyId && e.BranchId==Access.BranchId &&
            e.Action=="Importar planilha" && e.Fingerprint==hash,ct))
            throw new InvalidData("Esta planilha já foi importada nesta filial.");
        var plan=await WarehousePlanAsync(ticket,ct);
        if (plan.Errors.Count!=0 || plan.Signature!=ticket.Signature)
            throw new ConcurrentEdit("O cadastro ou o saldo mudou. Confira a planilha outra vez antes de importar.");
        foreach (var entry in plan.Drafts)
        {
            var data=entry.Fields;
            var name=data["nome"];
            var state=ticket.Kind=="pedidos"?"Aguardando separação":data.GetValueOrDefault("status")??"Ativo";
            var row=NewRecord(ticket.Kind,name.Length>240?name[..240]:name,state);
            data["origemImportacao"]=ticket.Name;
            Write(row,data);
            RecordEvent(row,"Importar planilha",operation,hash);
            operation=Guid.NewGuid();
        }
        await Db.SaveChangesAsync(ct);
        return (ticket.Kind,plan.Drafts.Count);
    }

    private sealed class WarehousePlan
    {
        public List<WarehouseDraft> Drafts { get; }=[];
        public Dictionary<int,string> Errors { get; }=[];
        public string? Depositor { get; set; }
        public string Signature => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{Depositor,Drafts})));
    }

    private async Task<WarehousePlan> WarehousePlanAsync(WarehouseTicket ticket,CancellationToken ct)
    {
        var plan=new WarehousePlan();
        var kind=ticket.Kind;
        var resource=Resolve(kind);
        if (kind=="pedidos")
        {
            await PlanOrdersAsync(ticket,plan,resource,ct);
            return plan;
        }
        var existing=(await Scope(kind).AsNoTracking().Where(r=>!r.Archived).ToListAsync(ct)).Select(Read).ToArray();
        var codes=existing.Select(data=>BusinessKey(kind,data)).ToHashSet();
        var barcodes=existing.Select(data=>data.GetValueOrDefault("ean")??"").ToHashSet();
        var stores=kind=="enderecos" ? (await Scope("armazens").AsNoTracking().Where(r=>r.State=="Ativo" && !r.Archived)
            .ToListAsync(ct)).ToDictionary(r=>WarehouseKey(Read(r)["codigo"])) : [];
        foreach (var line in ticket.Source)
        {
            try
            {
                var fields=new Dictionary<string,string>(line.Data);
                var version=0;
                if (kind=="enderecos")
                {
                    if(!stores.TryGetValue(WarehouseKey(fields.GetValueOrDefault("armazem")??""),out var store))
                        throw new InvalidData("Informe um código de armazém ativo da filial.");
                    fields["armazem"]=store.Id.ToString();
                    version=store.Version;
                }
                var data=await ValidateAsync(resource.Fields,fields,ct);
                if (WarehouseMaster(kind)) NormalizeWarehouseMaster(kind,data);
                else RequireName(data["nome"]);
                CheckUnique(kind,data,codes,barcodes);
                var note=string.Join(" · ",line.Data.Where(x=>x.Key!="nome").Select(x=>x.Key+" = "+x.Value));
                plan.Drafts.Add(new(line.Line,data,note,version));
            }
            catch(InvalidData error) { plan.Errors[line.Line]=error.Message; }
        }
        return plan;
    }

    private async Task PlanOrdersAsync(WarehouseTicket ticket,WarehousePlan plan,ExpansionResource resource,CancellationToken ct)
    {
        var owner=await Scope("depositantes").AsNoTracking().SingleOrDefaultAsync(r=>r.Id==ticket.Depositor && !r.Archived,ct)
            ?? throw new InvalidData("Selecione um depositante desta filial.");
        plan.Depositor=owner.Name;
        var id=owner.Id.ToString();
        var products=(await Scope("produtos").AsNoTracking().Where(r=>!r.Archived && r.State=="Ativo").ToListAsync(ct))
            .Select(r=>(Row:r,Data:Read(r))).ToDictionary(p=>WarehouseKey(p.Data["sku"]));
        var stock=(await Scope("lotes").AsNoTracking().Where(r=>!r.Archived && r.State=="Alocado" && r.Data.Contains(id)).ToListAsync(ct))
            .Select(row=>(Row:row,Data:Read(row))).Where(x=>x.Data.GetValueOrDefault("depositante")==id && x.Data.ContainsKey("produto")).ToArray();
        var free=stock.ToDictionary(l=>l.Row.Id,l=>DecimalValue(l.Data,"saldo"));
        var byProduct=stock.ToLookup(l=>l.Data["produto"]);
        var today=DateOnly.FromDateTime(DateTime.Today);
        var schema=resource.Fields.Where(f=>f.Key!="lote").ToArray();
        foreach(var line in ticket.Source)
        {
            try
            {
                var order=await ValidateAsync(schema,line.Data,ct);
                var sku=WarehouseKey(line.Data.GetValueOrDefault("sku")??"");
                if (!products.TryGetValue(sku,out var product)) throw new InvalidData("SKU ausente ou inativo na filial.");
                var lotNumber=WarehouseKey(line.Data.GetValueOrDefault("lote")??"");
                var day=DateOnly.ParseExact(order["data"],"yyyy-MM-dd",CultureInfo.InvariantCulture);
                var strategy=product.Data["ordem"];
                var candidates=byProduct[product.Row.Id.ToString()].Where(x=>
                    (lotNumber=="" || WarehouseKey(x.Data["lote"])==lotNumber) && free[x.Row.Id]>0 &&
                    SuitableForPicking(product.Data,x.Data,day>today?day:today))
                    .OrderBy(x=>strategy=="FEFO"?x.Data.GetValueOrDefault("validade"):x.Data.GetValueOrDefault("data"),StringComparer.Ordinal)
                    .ThenBy(x=>x.Data.GetValueOrDefault("data"),StringComparer.Ordinal).ThenBy(x=>x.Row.Id).ToArray();
                var remaining=DecimalValue(order,"quantidade");
                if (remaining>candidates.Sum(l=>decimal.Floor(free[l.Row.Id])))
                    throw new InvalidData("Saldo livre insuficiente para este SKU, lote, data e depositante.");
                var parts=new List<WarehouseDraft>();
                foreach (var lot in candidates)
                {
                    var amount=Math.Min(decimal.Floor(free[lot.Row.Id]),remaining);
                    if (amount<=0) continue;
                    var units=amount.ToString("0",CultureInfo.InvariantCulture);
                    var fields=new Dictionary<string,string>(order) { ["lote"]=lot.Row.Id.ToString(),["quantidade"]=units };
                    parts.Add(new(line.Line,fields,$"{sku} · {strategy} · {units} un. · Lote {lot.Data["lote"]} · {lot.Data.GetValueOrDefault("local")}",lot.Row.Version));
                    remaining-=amount;
                    if (remaining==0) break;
                }
                for(var i=0;i<parts.Count;i++)
                {
                    var fields=parts[i].Fields;
                    fields["nome"]=RequireName(order["nome"]+(parts.Count>1?$" · {i+1}/{parts.Count}":""));
                }
                foreach (var part in parts) free[Guid.Parse(part.Fields["lote"])]-=DecimalValue(part.Fields,"quantidade");
                plan.Drafts.AddRange(parts);
                if (plan.Drafts.Count>500) throw new InvalidData("A divisão por lotes excedeu 500 pedidos. Reduza a planilha.");
            }
            catch(InvalidData error) { plan.Errors[line.Line]=error.Message; }
        }
    }
}
