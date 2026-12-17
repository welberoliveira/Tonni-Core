using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public static class FiscalBooks
{
    public const string Import = "notas-diario", Health = "saude-fiscal", Setup = "prontidao-fiscal";
    public static bool Supports(string key) => key is Import or Health or Setup;

    public static string Month(string? text)
    {
        if (string.IsNullOrEmpty(text)) return ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).ToString("yyyy-MM",CultureInfo.InvariantCulture);
        if (!DateOnly.TryParseExact(text+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _))
            throw new InvalidData("Informe uma competência válida.");
        return text;
    }
}

public sealed record FiscalSelection(Guid Id, int Version);
public sealed record FiscalCandidate(Guid Id,int Version,string Name,string Document,string Date,string Type,
    decimal Amount,Guid? Journal,bool Xml);
public sealed record FiscalBoard(Guid? Firm,string Month,string Type,string Search,ExpansionOption[] Firms,ExpansionOption[] Accounts,
    FiscalCandidate[] Notes,int Total,int Page);
public sealed record FiscalBookPreview(string Ticket,string Firm,string Month,string Debit,string Credit,FiscalCandidate[] Notes);

public sealed partial class ExpansionDirectory
{
    private sealed record FiscalBatch(Guid Operation,Guid Firm,int FirmVersion,string Month,Guid Debit,int DebitVersion,
        Guid Credit,int CreditVersion,FiscalSelection[] Items,DateTimeOffset Expires);
    private sealed record FiscalPlan(FiscalBatch Batch,FiscalBookPreview Preview,ExpansionRecord[] Originals);

    private ExpansionResource CheckFiscalAccess()
    {
        if (product.Slug!="contabilidade") throw new MissingRecord();
        Resolve("empresas");
        Resolve("fiscal");
        Resolve("contas");
        Resolve("lancamentos");
        return Resolve(FiscalBooks.Import);
    }

    private static string JournalAccount(ExpansionRecord row) =>
        ExpansionAccountingViews.ReferenceLabel("contas",row.Name,Read(row));

    private static FiscalCandidate FiscalLine(ExpansionRecord row)
    {
        var f=Read(row);
        return new(row.Id,row.Version,row.Name,f["documento"],f["data"],f["tipo"],
            decimal.Parse(f["valor"],CultureInfo.InvariantCulture),
            Guid.TryParse(f.GetValueOrDefault("lancamentoFiscal"),out var journal)?journal:null,
            f.ContainsKey("chaveNfe"));
    }

    public async Task<FiscalBoard> FiscalNotesAsync(Guid? firm,string? month,string? type,string? search,int page,CancellationToken ct)
    {
        CheckFiscalAccess();
        var period=FiscalBooks.Month(month);
        var term=search?.Trim()??"";
        if (term.Length>100 || type is not (null or "" or "Entrada" or "Saída" or "Serviço"))
            throw new InvalidData("Confira a busca e o tipo da nota.");
        var companies=(await Scope("empresas").AsNoTracking().Where(x=>!x.Archived).OrderBy(x=>x.Name).ThenBy(x=>x.Id).ToListAsync(ct))
            .Select(x=>new ExpansionOption(x.Id.ToString(),x.Name+" · "+Read(x)["cnpj"])).ToArray();
        if (firm==null) return new(null,period,type??"",term,companies,[],[],0,1);
        var company=firm.Value.ToString();
        if (!companies.Any(c=>c.Value==company)) throw new MissingRecord();
        var accounts=(await Scope("contas").AsNoTracking().Where(x=>!x.Archived && x.State=="Ativo").ToListAsync(ct))
            .Select(x=>new ExpansionOption(x.Id.ToString(),JournalAccount(x))).OrderBy(x=>x.Label).ToArray();
        var rows=await Scope("fiscal").AsNoTracking().Where(x=>!x.Archived && x.Data.Contains(company) &&
            x.Data.Contains(period)).ToArrayAsync(ct);
        var notes=rows.Where(x=>Read(x)["empresa"]==company).Select(FiscalLine)
            .Where(x=>x.Date.StartsWith(period+"-",StringComparison.Ordinal) && (string.IsNullOrEmpty(type) || type==x.Type) &&
                (x.Name.Contains(term,StringComparison.OrdinalIgnoreCase) || x.Document.Contains(term,StringComparison.OrdinalIgnoreCase)))
            .OrderBy(x=>x.Journal.HasValue).ThenBy(x=>x.Date).ThenBy(x=>x.Document).ThenBy(x=>x.Id).ToArray();
        page=Math.Clamp(page,1,Math.Max(1,(notes.Length+99)/100));
        return new(firm,period,type??"",term,companies,accounts,notes.Skip((page-1)*100).Take(100).ToArray(),notes.Length,page);
    }

    private async Task EnsureNewFiscalKeyAsync(string firm, string document, Guid? except, CancellationToken ct)
    {
        var matches=await Scope("fiscal").AsNoTracking().Where(n=>!n.Archived && n.Id!=except && n.Data.Contains(document)).ToArrayAsync(ct);
        if(matches.Select(Read).Any(d=>d.GetValueOrDefault("empresa")==firm &&
            (d.GetValueOrDefault("documento")==document || d.GetValueOrDefault("chaveNfe")==document)))
            throw new InvalidData("Esta nota já está cadastrada na empresa. Consulte a chave na competência de emissão.");
    }

    public async Task<Guid> ImportBookXmlAsync(Guid operation, Guid firm, ExpansionUpload upload, CancellationToken ct)
    {
        var resource=CheckFiscalAccess();
        var name=Path.GetFileName(upload.Name.Replace('\\','/'));
        if(upload.Field!="xml" || upload.Content.Length is <1 or >NfeXml.Limit || name.Length is <5 or >200
            || name.Any(char.IsControl) || !name.EndsWith(".xml",StringComparison.OrdinalIgnoreCase))
            throw new InvalidData("Selecione o XML processado de uma NF-e com até 500 kB.");
        var input=new ExpansionInput(operation,0,new(){["empresa"]=firm.ToString()});
        await PrepareWriteAsync(resource,input,ct);
        var hash=Fingerprint("XML contábil",resource.Key,firm,input,[upload]);
        if(await ReplayAsync(operation,hash,ct) is Guid replay)return replay;
        var client=await GetAsync("empresas",firm,ct);
        var document=AccountingInvitations.Document(Read(client)["cnpj"]);
        if (!await files.CleanAsync(upload.Content,ct)) throw new InvalidData("A verificação recusou o arquivo.");
        var doc=WorkshopInboundInvoiceXml.Read(upload.Content);
        if (doc.Environment!="1" || doc.Total is <=0 or >999999999999m)
            throw new InvalidData("Use uma NF-e de valor positivo dentro do limite do Diário. XML de homologação não gera registros contábeis.");
        var type=document==doc.RecipientCnpj && document!=doc.SenderCnpj?"Entrada":
            document==doc.SenderCnpj && document!=doc.RecipientCnpj?"Saída":
            throw new InvalidData("A empresa deve ser o emitente ou o destinatário da NF-e. Confira o CNPJ.");
        await EnsureNewFiscalKeyAsync(firm.ToString(),doc.Key,null,ct);
        var title="NF-e "+doc.Key.Substring(25,9).TrimStart('0')+" · "+doc.SenderName;
        var row=NewRecord("fiscal",title,"Ativo");
        Write(row,new(){
            ["empresa"]=firm.ToString(),["nome"]=title,["documento"]=doc.Key,["tipo"]=type,
            ["data"]=doc.IssuedOn.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
            ["valor"]=doc.Total.ToString("0.00",CultureInfo.InvariantCulture),["chaveNfe"]=doc.Key,
            ["protocoloNfe"]=doc.Protocol,["cnpjNfe"]=document,["hashNfe"]=Convert.ToHexString(SHA256.HashData(upload.Content))
        });
        db.ExpansionFiles.Add(new(){CompanyId=access.CompanyId,BranchId=access.BranchId,RecordId=row.Id,
            Name=name,ContentType="application/octet-stream",Field="xml",Content=upload.Content});
        RecordEvent(row,"Importar XML contábil",operation,hash);
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    private IDataProtector FiscalSeal(IDataProtectionProvider provider) =>
        provider.CreateProtector("Tonni.Contabilidade.Diario.v1",access.CompanyId.ToString(),access.BranchId.ToString(),access.User.Id.ToString());

    private async Task<FiscalPlan> ReviewFiscalAsync(Guid operation,Guid firm,string period,Guid debit,Guid credit,
        FiscalSelection[] items, DateTimeOffset expires, CancellationToken ct)
    {
        if (operation==Guid.Empty || items.Length is 0 or >100 || items.Select(n=>n.Id).Distinct().Count()!=items.Length)
            throw new InvalidData("Escolha de 1 a 100 notas diferentes.");
        if (debit==credit || debit==Guid.Empty || credit==Guid.Empty)
            throw new InvalidData("Selecione contas analíticas diferentes para débito e crédito.");
        var company=await GetAsync("empresas",firm,ct);
        var dr=await GetAsync("contas",debit,ct);
        var cr=await GetAsync("contas",credit,ct);
        if (dr.State!="Ativo" || cr.State!="Ativo") throw new InvalidData("Use apenas contas analíticas ativas.");
        var ids=items.Select(i=>i.Id).ToArray();
        var originals=await Scope("fiscal").Where(x=>!x.Archived && ids.Contains(x.Id)).ToDictionaryAsync(x=>x.Id,ct);
        if (originals.Count!=ids.Length) throw new MissingRecord();
        var records=ids.Select(id=>originals[id]).ToArray();
        var lines=records.Select(FiscalLine).ToArray();
        for(var i=0;i<items.Length;i++)
        {
            var note=lines[i];
            var source=Read(records[i]);
            if (source["empresa"]!=firm.ToString() || !note.Date.StartsWith(period+"-",StringComparison.Ordinal)
                || note.Amount is <=0 or >999999999999m || decimal.Round(note.Amount,2)!=note.Amount)
                throw new InvalidData("Confira a empresa, a competência e o valor de cada nota selecionada.");
            if (note.Version!=items[i].Version || note.Journal!=null)
                throw new ConcurrentEdit("Uma nota foi alterada ou já recebeu lançamento. Atualize a seleção.");
            if(note.Xml && source.GetValueOrDefault("cnpjNfe")!=AccountingInvitations.Document(Read(company)["cnpj"]))
                throw new InvalidData("O CNPJ da empresa diverge da nota importada.");
        }
        var batch=new FiscalBatch(operation,firm,company.Version,period,debit,dr.Version,credit,cr.Version,items,expires);
        return new(batch,new("",company.Name,period,JournalAccount(dr),JournalAccount(cr),lines),records);
    }

    private async Task<(ExpansionRecord Row,Dictionary<string,string> Data)> DraftFiscalAsync(FiscalBatch batch,FiscalCandidate line,CancellationToken ct)
    {
        var title=line.Type+" · "+line.Name;
        if (title.Length>225) title=title[..225];
        var value=line.Amount.ToString("0.00",CultureInfo.InvariantCulture);
        var entry=Resolve("lancamentos");
        var data=await ValidateAsync(entry.Fields,new Dictionary<string,string>{
            ["empresa"]=batch.Firm.ToString(),["data"]=line.Date,["competencia"]=batch.Month,
            ["nome"]=title,["documento"]=line.Document,["debito"]=batch.Debit.ToString(),["credito"]=batch.Credit.ToString(),
            ["valorDebito"]=value,["valorCredito"]=value
        },ct);
        var row=Draft(entry.Kind,title,"");
        await new ExpansionWorkflow(this).OnSaveAsync(entry,row,data,false,ct);
        data["notaFiscal"]=line.Id.ToString();
        return (row,data);
    }

    public async Task<FiscalBookPreview> ReviewBookEntriesAsync(Guid firm,string month,Guid debit,Guid credit,
        FiscalSelection[] items,IDataProtectionProvider protection,CancellationToken ct)
    {
        CheckFiscalAccess();
        var plan=await ReviewFiscalAsync(Guid.NewGuid(),firm,FiscalBooks.Month(month),debit,credit,items,DateTimeOffset.UtcNow.AddMinutes(15),ct);
        // A conta, a empresa e a competência são comuns ao lote. Confira o período antes de mostrar o botão de confirmação.
        await DraftFiscalAsync(plan.Batch,plan.Preview.Notes[0],ct);
        return plan.Preview with { Ticket=FiscalSeal(protection).Protect(JsonSerializer.Serialize(plan.Batch)) };
    }

    public async Task<(Guid Firm,string Month,int Count)> PostBookEntriesAsync(string ticket,IDataProtectionProvider protection,CancellationToken ct)
    {
        var resource=CheckFiscalAccess();
        FiscalBatch batch;
        try
        {
            if (string.IsNullOrWhiteSpace(ticket) || ticket.Length>32000) throw new CryptographicException();
            batch=JsonSerializer.Deserialize<FiscalBatch>(FiscalSeal(protection).Unprotect(ticket)) ?? throw new CryptographicException();
        }
        catch (CryptographicException) {throw new InvalidData("Prévia inválida. Selecione novamente as notas da filial.");}
        var input=new ExpansionInput(batch.Operation,0,new(){["previa"]=ticket});
        await PrepareWriteAsync(resource,input,ct);
        var hash=Fingerprint("Importar das NFs",resource.Key,batch.Firm,input,[]);
        var result=(batch.Firm,batch.Month,batch.Items.Length);
        if (await ReplayAsync(batch.Operation,hash,ct)!=null) return result;
        if (batch.Expires<=DateTimeOffset.UtcNow) throw new InvalidData("A prévia expirou. Confira os dados novamente.");
        var plan=await ReviewFiscalAsync(batch.Operation,batch.Firm,batch.Month,batch.Debit,batch.Credit,batch.Items,batch.Expires,ct);
        if (plan.Batch.FirmVersion!=batch.FirmVersion || plan.Batch.DebitVersion!=batch.DebitVersion || plan.Batch.CreditVersion!=batch.CreditVersion)
            throw new ConcurrentEdit("A empresa ou uma conta mudou. Confira a prévia novamente.");
        var prepared=new List<(ExpansionRecord Row,Dictionary<string,string> Data)>();
        foreach(var line in plan.Preview.Notes) prepared.Add(await DraftFiscalAsync(batch,line,ct));
        for(int i=0;i<prepared.Count;i++)
        {
            var (entry,fields)=prepared[i];
            Write(entry,fields);
            db.ExpansionRecords.Add(entry);
            if(i==0) RecordEvent(entry,"Importar das NFs",batch.Operation,hash);
            else RecordLinkedEvent(entry,"Importar das NFs");
            var original=plan.Originals[i];
            var source=Read(original);
            source["lancamentoFiscal"]=entry.Id.ToString();
            Write(original,source,true);
            RecordLinkedEvent(original,"Contabilizar no Diário");
        }
        await db.SaveChangesAsync(ct);
        return result;
    }
}
