using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public static class WarehouseInvoice
{
    public const string Key="importacoes-nfe";
    public const int Limit=NfeXml.Limit;
    public const int MaxLines=50;
    public const string Review="Em revisão";
    public const string Counting="Em conferência";
    public const string Rejected="Recusada";
    public const string Posted="Recebida";

    internal static string Unit(string value)=>value.Trim().TrimEnd('.').ToUpperInvariant();
    internal static string TaxId(string value)=>new(value.Where(char.IsAsciiDigit).ToArray());
}

public sealed record InvoiceEntry(Guid Id,string Key,string File,string Issuer,string Uploaded,string State,int Version,
    string Depositor,string Environment,Guid? Receipt);
public sealed record InvoiceReview(InvoiceEntry Entry,Guid FileId,DateOnly Issued,decimal Total,string Protocol,
    string Recipient,WorkshopInboundInvoiceLine[] Items,ExpansionOption[] Products,Dictionary<int,string> Suggested);
public sealed record InvoiceList(InvoiceEntry[] Entries,int Current,int Size,int Total,string Search,string Status);

public sealed partial class ExpansionDirectory
{
    private ExpansionResource InvoicePermission()
    {
        if(product.Slug!="logistica")throw new MissingRecord();
        return Resolve(WarehouseInvoice.Key);
    }

    private static InvoiceEntry EntryForInvoice(ExpansionRecord row)
    {
        var data=Read(row);
        return new(row.Id,row.Name,data["arquivo"],data["emitente"],data["envio"],row.State,row.Version,
            data["nomeDepositante"],data["ambiente"],Guid.TryParse(data.GetValueOrDefault("conferencia"),out var id)?id:null);
    }

    public async Task<InvoiceList> InvoicesAsync(string? search,string? status,int page,int size,CancellationToken ct)
    {
        InvoicePermission();
        var term=search?.Trim()??"";
        if(term.Length>150)throw new InvalidData("Use até 150 caracteres na pesquisa.");
        if(size is not (25 or 50 or 100))size=25;
        var rows=Scope(WarehouseInvoice.Key).AsNoTracking().Where(r=>!r.Archived);
        if(term.Length>0)rows=rows.Where(r=>r.Name.Contains(term) || r.Data.Contains(term));
        if(!string.IsNullOrWhiteSpace(status))rows=rows.Where(r=>r.State==status);
        var count=await rows.CountAsync(ct);
        page=Math.Clamp(page,1,Math.Max(1,(count+size-1)/size));
        var items=await rows.OrderByDescending(r=>r.Changed).ThenBy(r=>r.Id).Skip((page-1)*size).Take(size).ToListAsync(ct);
        return new(items.Select(EntryForInvoice).ToArray(),page,size,count,term,status??"");
    }

    public async Task<Guid> FindInvoiceAsync(string? key,CancellationToken ct)
    {
        InvoicePermission();
        key=key?.Trim()??"";
        if(!NfeXml.ValidKey(key))throw new InvalidData("Informe uma chave de 44 dígitos com verificador válido.");
        return await Scope(WarehouseInvoice.Key).AsNoTracking().Where(r=>!r.Archived && r.Name==key)
            .Select(r=>(Guid?)r.Id).SingleOrDefaultAsync(ct)
            ??throw new InvalidData("NF-e não encontrada nesta filial. Importe o XML processado para incluir a nota.");
    }

    private async Task<ExpansionRecord> InvoiceRecipientAsync(Guid depositor,string recipient,CancellationToken ct)
    {
        var owner=await GetAsync("depositantes",depositor,ct);
        if(WarehouseInvoice.TaxId(Read(owner).GetValueOrDefault("documento")??"")!=recipient)
            throw new InvalidData("O CNPJ do destinatário da NF-e precisa coincidir com o documento do depositante.");
        return owner;
    }

    private async Task<(Guid Id,WorkshopInboundInvoiceDocument Doc)> OriginalInvoiceAsync(ExpansionRecord row,CancellationToken ct)
    {
        var original=await db.ExpansionFiles.AsNoTracking().SingleOrDefaultAsync(f=>f.CompanyId==access.CompanyId
            && f.BranchId==access.BranchId && f.RecordId==row.Id && f.Field=="xml",ct)??throw new MissingRecord();
        var doc=WorkshopInboundInvoiceXml.Read(original.Content);
        if(doc.Key!=row.Name)throw new InvalidData("O arquivo original não corresponde à chave desta importação.");
        return (original.Id,doc);
    }

    public async Task<InvoiceReview> ReviewInvoiceAsync(Guid id,CancellationToken ct)
    {
        InvoicePermission();
        var row=await GetAsync(WarehouseInvoice.Key,id,ct);
        var (file,doc)=await OriginalInvoiceAsync(row,ct);
        var options=new List<ExpansionOption>();
        var codes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        if(row.State==WarehouseInvoice.Review)
        {
            foreach(var productRow in await Scope("produtos").AsNoTracking().Where(p=>!p.Archived && p.State=="Ativo")
                .OrderBy(p=>p.Name).ThenBy(p=>p.Id).ToListAsync(ct))
            {
                var values=Read(productRow);
                var code=values["sku"];
                var unit=values["unidade"];
                var productId=productRow.Id.ToString();
                options.Add(new(productId,$"{code} · {productRow.Name} ({unit})"));
                codes[code+"|"+WarehouseInvoice.Unit(unit)]=productId;
            }
        }
        var suggestions=doc.Items.ToDictionary(i=>i.Number,i=>codes.GetValueOrDefault(i.Code+"|"+WarehouseInvoice.Unit(i.Unit))??"");
        return new(EntryForInvoice(row),file,doc.IssuedOn,doc.Total,doc.Protocol,doc.RecipientCnpj,
            doc.Items.ToArray(),options.ToArray(),suggestions);
    }

    public async Task<Guid> UploadInvoiceAsync(Guid operation,Guid depositor,ExpansionUpload upload,CancellationToken ct)
    {
        var resource=InvoicePermission();
        var name=Path.GetFileName(upload.Name.Replace('\\','/'));
        if(upload.Field!="xml" || upload.Content.Length is <1 or >WarehouseInvoice.Limit || name.Length is <5 or >200
            || name.Any(char.IsControl) || !name.EndsWith(".xml",StringComparison.OrdinalIgnoreCase))
            throw new InvalidData("Selecione um arquivo XML de NF-e com até 500 kB.");
        var input=new ExpansionInput(operation,0,new(){["depositante"]=depositor.ToString()});
        var fingerprint=Fingerprint("Importar XML",resource.Key,null,input,[upload]);
        await PrepareWriteAsync(resource,input,ct);
        if(await ReplayAsync(operation,fingerprint,ct) is Guid replay)return replay;
        if(!await files.CleanAsync(upload.Content,ct))throw new InvalidData("A verificação recusou o arquivo.");
        var doc=WorkshopInboundInvoiceXml.Read(upload.Content);
        var owner=await InvoiceRecipientAsync(depositor,doc.RecipientCnpj,ct);
        if(await Scope(resource.Key).AnyAsync(n=>!n.Archived && n.Name==doc.Key,ct))
            throw new InvalidData("Esta NF-e já foi importada nesta filial. Busque a chave para abrir o registro original.");
        var previous=await db.ExpansionRecords.AsNoTracking().Where(r=>r.CompanyId==access.CompanyId &&
            r.BranchId==access.BranchId && !r.Archived && (r.Kind=="lotes" || r.Kind==BlindReceipt.Key && r.State!="Recusada")
            && r.Data.Contains(doc.Key)).ToListAsync(ct);
        if(previous.Any(r=>Read(r).GetValueOrDefault("documento")==doc.Key))
            throw new InvalidData("Esta chave já consta em um recebimento ou em uma conferência.");
        var row=NewRecord(resource.Key,doc.Key,WarehouseInvoice.Review);
        var data=new Dictionary<string,string>
        {
            ["nome"]=doc.Key,["arquivo"]=name,["depositante"]=owner.Id.ToString(),["nomeDepositante"]=owner.Name,
            ["emitente"]=doc.SenderName,["destinatario"]=doc.RecipientCnpj,["protocolo"]=doc.Protocol,
            ["total"]=doc.Total.ToString(CultureInfo.InvariantCulture),["itens"]=doc.Items.Count.ToString(CultureInfo.InvariantCulture),
            ["ambiente"]=doc.Environment=="1"?"Produção":"Homologação",
            ["envio"]=DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy HH:mm",CultureInfo.InvariantCulture)
        };
        Write(row,data);
        db.ExpansionFiles.Add(new(){CompanyId=access.CompanyId,BranchId=access.BranchId,RecordId=row.Id,
            Field="xml",Name=name,ContentType="application/octet-stream",Content=upload.Content});
        RecordEvent(row,"Importar XML",operation,fingerprint);
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task<Guid> ProcessInvoiceAsync(Guid id,string action,ExpansionInput input,CancellationToken ct)
    {
        var resource=InvoicePermission();
        await PrepareWriteAsync(resource,input,ct);
        var fingerprint=Fingerprint("NF-e "+action,resource.Key,id,input,[]);
        if(await ReplayAsync(input.Operation,fingerprint,ct) is Guid replay)return replay;
        var row=await GetAsync(resource.Key,id,ct);
        if(row.Version!=input.Version)throw new ConcurrentEdit();
        if(row.State is not (WarehouseInvoice.Review or WarehouseInvoice.Rejected))
            throw new InvalidData("A NF-e já tem uma conferência em andamento ou um recebimento aprovado.");
        var data=Read(row);
        if(action=="descartar")
        {
            if(row.State!=WarehouseInvoice.Review)throw new InvalidData("Reprocesse a nota recusada antes de descartar.");
            row.Archived=true;
            row.State="Descartada";
        }
        else
        {
            var (_,doc)=await OriginalInvoiceAsync(row,ct);
            await InvoiceRecipientAsync(Guid.Parse(data["depositante"]),doc.RecipientCnpj,ct);
            if(action=="reprocessar")
            {
                if(data.Remove("conferencia",out var prior))data["ultimaRecusa"]=prior;
                row.State=WarehouseInvoice.Review;
            }
            else if(action=="conferir" && row.State==WarehouseInvoice.Review)
            {
                if(doc.Environment!="1")throw new InvalidData("O XML de homologação permite somente consulta e revisão.");
                var receipt=await CreateInvoiceReceiptAsync(row,data,doc,input,ct);
                data["conferencia"]=receipt.Id.ToString();
                row.State=WarehouseInvoice.Counting;
            }
            else throw new InvalidData("Ação indisponível nesta etapa da importação.");
        }
        Write(row,data,true);
        RecordEvent(row,action,input.Operation,fingerprint);
        await db.SaveChangesAsync(ct);
        return id;
    }

    // A quantidade e o custo vêm do arquivo assinado. A equipe escolhe somente o SKU e a posição física.
    private async Task<ExpansionRecord> CreateInvoiceReceiptAsync(ExpansionRecord invoice,Dictionary<string,string> data,
        WorkshopInboundInvoiceDocument doc,ExpansionInput input,CancellationToken ct)
    {
        Resolve(BlindReceipt.Key);
        var day=input.Fields?.GetValueOrDefault("data");
        if(!DateOnly.TryParseExact(day,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date)
           || date<doc.IssuedOn || date>DateOnly.FromDateTime(DateTime.Today))
            throw new InvalidData("Use uma data de entrada entre a emissão da nota e hoje.");
        var mappings=input.Grids?.GetValueOrDefault("itens");
        if(doc.Items.Count>WarehouseInvoice.MaxLines || mappings is null || mappings.Count!=doc.Items.Count)
            throw new InvalidData("Confira todos os itens da nota. Uma conferência aceita até 50 linhas.");
        var lines=new List<Dictionary<string,string>>();
        for(var i=0;i<doc.Items.Count;i++)
        {
            var item=doc.Items[i];
            var selection=mappings[i];
            if(selection.GetValueOrDefault("item")!=item.Number.ToString(CultureInfo.InvariantCulture)
                || !Guid.TryParse(selection.GetValueOrDefault("produto"),out var productId))
                throw new InvalidData($"Confira o vínculo do produto no item {item.Number}.");
            if(item.Quantity is <=0 or >999_999_999_999m || item.Quantity!=decimal.Truncate(item.Quantity))
                throw new InvalidData($"O item {item.Number} exige conversão para unidades inteiras antes da contagem.");
            var mapped=await GetAsync("produtos",productId,ct);
            var info=Read(mapped);
            if(mapped.State!="Ativo" || WarehouseInvoice.Unit(info["unidade"])!=WarehouseInvoice.Unit(item.Unit))
                throw new InvalidData($"Selecione um produto ativo com unidade {item.Unit} no item {item.Number}.");
            var lot=selection.GetValueOrDefault("lote")?.Trim()??"";
            if(lot.Length is 0 or >120)throw new InvalidData($"Informe o lote do item {item.Number} com até 120 caracteres.");
            var line=new Dictionary<string,string>{
                ["nome"]=mapped.Name,["produto"]=productId.ToString(),["sku"]=info["sku"],["unidade"]=info["unidade"],
                ["lote"]=lot,["itemNota"]=selection["item"],["quantidade"]=item.Quantity.ToString("0",CultureInfo.InvariantCulture),
                ["custo"]=item.UnitPrice.ToString(CultureInfo.InvariantCulture)
            };
            foreach(var field in new[]{"local","fabricacao","validade","palete"})
            {
                var value=selection.GetValueOrDefault(field)?.Trim()??"";
                if(value.Length==0)continue;
                if(value.Length>240 || field is "fabricacao" or "validade" &&
                    !DateOnly.TryParseExact(value,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _))
                    throw new InvalidData($"Confira as datas, o endereço e o palete do item {item.Number}.");
                line[field]=value;
            }
            if(info.GetValueOrDefault("controlaValidade")=="true" && !line.ContainsKey("validade"))
                throw new InvalidData($"O produto do item {item.Number} exige a validade do lote.");
            lines.Add(line);
        }
        var fields=new Dictionary<string,string>
        {
            ["nome"]="Entrada NF-e "+doc.Key.Substring(25,9)+" · "+doc.Key[^6..],
            ["documento"]=doc.Key,["notaEntrada"]=invoice.Id.ToString(),["depositante"]=data["depositante"],
            ["data"]=day!,["itensEntrada"]=JsonSerializer.Serialize(lines)
        };
        ExpansionWorkflow.PrepareBlindReceipt(fields);
        var receipt=NewRecord(BlindReceipt.Key,fields["nome"],"Aguardando contagem");
        Write(receipt,fields);
        RecordLinkedEvent(receipt,"Liberar NF-e para contagem");
        return receipt;
    }

    internal async Task CompleteInvoiceAsync(ExpansionRecord receipt,Dictionary<string,string> fields,
        Dictionary<string,string>[] lines,bool approve,CancellationToken ct)
    {
        if(!fields.TryGetValue("notaEntrada",out var reference))return;
        InvoicePermission();
        var invoice=await GetAsync(WarehouseInvoice.Key,Guid.Parse(reference),ct);
        var data=Read(invoice);
        if(invoice.State!=WarehouseInvoice.Counting || data.GetValueOrDefault("conferencia")!=receipt.Id.ToString())
            throw new ConcurrentEdit("A nota foi alterada. Reabra a conferência.");
        if(approve)
        {
            await InvoiceRecipientAsync(Guid.Parse(data["depositante"]),data["destinatario"],ct);
            foreach(var line in lines)
            {
                var item=await GetAsync("produtos",Guid.Parse(line["produto"]),ct);
                var current=Read(item);
                if(item.State!="Ativo" || current["sku"]!=line["sku"] || current["unidade"]!=line["unidade"] ||
                    current.GetValueOrDefault("controlaValidade")=="true" && !line.ContainsKey("validade"))
                    throw new InvalidData("Um produto mudou depois do envio. Revise o cadastro ou recuse e reprocesse a NF-e.");
            }
        }
        invoice.State=approve?WarehouseInvoice.Posted:WarehouseInvoice.Rejected;
        Write(invoice,data,true);
        RecordLinkedEvent(invoice,approve?"Receber NF-e":"Recusar NF-e");
    }

    internal async Task CheckManualInvoiceAsync(Dictionary<string,string> data,CancellationToken ct)
    {
        if(data.GetValueOrDefault("documento") is not {Length:44} key || !NfeXml.ValidKey(key))return;
        if(await Scope(WarehouseInvoice.Key).AnyAsync(r=>!r.Archived && r.Name==key,ct))
            throw new InvalidData("Esta chave já consta nas importações de NF-e. Use a conferência vinculada.");
    }
}
