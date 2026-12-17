using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record AccountingCandidate(string Id,string Company,string Name,string Kind,string Party,string Source,
    string Date,string Due,string Document,string Balance);

public sealed partial class ExpansionDirectory
{
    public async Task<AccountingCandidate[]> SettlementChoicesAsync(CancellationToken ct)
    {
        if(Slug!="contabilidade")throw new MissingRecord();
        Resolve("encontros");
        Resolve("financeiro");
        Resolve("terceiros");
        var parties=await Scope("terceiros").AsNoTracking().Where(x=>!x.Archived).ToDictionaryAsync(x=>x.Id.ToString(),x=>x.Name,ct);
        var titles=await Scope("financeiro").AsNoTracking().Where(x=>!x.Archived && (x.State=="Em aberto"||x.State=="Parcial"))
            .OrderBy(x=>x.Name).ThenBy(x=>x.Id).ToListAsync(ct);
        return titles.Select(x=>{
            var f=Read(x);
            return new AccountingCandidate(x.Id.ToString(),f["empresa"],x.Name,f["tipo"],
                parties.GetValueOrDefault(f.GetValueOrDefault("terceiro",""),"Sem terceiro"),
                f.GetValueOrDefault("origem","Financeiro"),f.GetValueOrDefault("emissao",f["data"]),f["data"],
                f.GetValueOrDefault("documento",""),f.GetValueOrDefault("saldo",f["valor"]));
        }).OrderBy(x=>x.Due).ToArray();
    }
}

internal sealed partial class ExpansionWorkflow
{
    private async Task CheckCatalogItemAsync(ExpansionRecord row,Dictionary<string,string> data,bool editing,CancellationToken ct)
    {
        if(editing)Need(Read(row)["empresa"]==data["empresa"],"Use Adicionar a outra empresa para copiar o item.");
        var firm=data["empresa"];
        var others=await directory.Scope("catalogo-contabil").AsNoTracking().Where(r=>!r.Archived && r.Id!=row.Id && r.Data.Contains(firm)).ToListAsync(ct);
        Need(!others.Select(Read).Any(f=>f["empresa"]==firm && f["codigo"].Equals(data["codigo"],StringComparison.OrdinalIgnoreCase)),
            "O código já existe nessa empresa.");
        if(data["tipo"]=="Produto")
        {
            Need(Value(data,"ncm").Length==8 && data["ncm"].All(char.IsAsciiDigit),"Use oito dígitos para o NCM do produto.");
            data.Remove("servico");
        }
        else
        {
            Need(data.ContainsKey("servico"),"Preencha o código de serviço.");
            data.Remove("ncm");
        }
        CheckAccountPair(data);
    }

    private static void CheckAccountPair(Dictionary<string,string> data)
    {
        Need(data.ContainsKey("debito")==data.ContainsKey("credito"),"Informe as duas contas ou deixe as duas em branco.");
        if(data.ContainsKey("debito"))Need(data["debito"]!=data["credito"],"Escolha contas diferentes para débito e crédito.");
    }

    private async Task<ExpansionRecord> PostOfficeJournalAsync(ExpansionRecord source,Dictionary<string,string> fields,
        string day,decimal total,string document,CancellationToken ct)
    {
        Need(fields.ContainsKey("debito") && fields.ContainsKey("credito"),"Vincule as contas de débito e crédito.");
        var journal=new Dictionary<string,string>{
            ["empresa"]=fields["empresa"],["nome"]=source.Name,["documento"]=document,["data"]=day,["competencia"]=day[..7],
            ["debito"]=fields["debito"],["credito"]=fields["credito"],["valorDebito"]=Format(total),["valorCredito"]=Format(total),
            [source.Kind=="encontros"?"encontro":"produtoServico"]=source.Id.ToString()
        };
        foreach(var key in new[]{"debito","credito"})
            Need((await RefAsync("contas",journal,key,ct)).State=="Ativo","Vincule contas analíticas ativas.");
        await PreparePostingsAsync(journal,ct);
        await RequireOpenPeriodAsync(fields["empresa"],day[..7],ct);
        journal["superioresDebito"]=await AccountAncestorsAsync(await RefAsync("contas",journal,"debito",ct),ct);
        journal["superioresCredito"]=await AccountAncestorsAsync(await RefAsync("contas",journal,"credito",ct),ct);
        var entry=Add("lancamentos",source.Name,"Contabilizado",journal);
        directory.RecordLinkedEvent(entry,source.Kind=="encontros"?"Encontro de contas":"Lançamento do catálogo");
        return entry;
    }

    private async Task UseCatalogItemAsync(ExpansionRecord row,Dictionary<string,string> data,string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        if(action=="copiar-item")
        {
            Need(data["empresa"]!=fields["empresa"],"Escolha outra empresa para copiar o item.");
            var copy=new Dictionary<string,string>(data){["empresa"]=fields["empresa"],["status"]="Aguardando revisão"};
            copy.Remove("ultimoLancamento");
            await CheckCatalogItemAsync(row,copy,false,ct);
            var target=Add(row.Kind,row.Name,copy["status"],copy);
            directory.RecordLinkedEvent(target,"Cópia do catálogo");
            return;
        }
        var total=decimal.Round(Number(data,"preco")*Number(fields,"quantidade"),2,MidpointRounding.AwayFromZero);
        Need(total is >0 and <=999999999999m,"Confira o preço e a quantidade do lançamento.");
        var key=row.Id.ToString();
        var existing=await directory.Scope("lancamentos").AsNoTracking().Where(r=>!r.Archived && r.State=="Contabilizado" &&
            r.Data.Contains(key)).ToArrayAsync(ct);
        Need(!existing.Select(Read).Any(d=>Value(d,"produtoServico")==key && Value(d,"documento")==fields["documento"]),
            "Este documento já foi lançado para o item.");
        var posted=await PostOfficeJournalAsync(row,data,fields["data"],total,fields["documento"],ct);
        var details=Read(posted);
        details["quantidade"]=fields["quantidade"];
        details["preco"]=data["preco"];
        directory.Write(posted,details);
        data["ultimoLancamento"]=posted.Id.ToString();
    }

    private sealed record Portion(ExpansionRecord Row,Dictionary<string,string> Data,decimal Amount);
    private async Task<List<Portion>> CheckSettlementAsync(Dictionary<string,string> data,bool reverse,CancellationToken ct)
    {
        CheckAccountPair(data);
        var lines=JsonSerializer.Deserialize<List<Dictionary<string,string>>>(Value(data,"titulos","[]"))??[];
        Need(lines.Count is >=2 and <=50,"Escolha ao menos um crédito e uma obrigação.");
        var used=new HashSet<Guid>();
        List<Portion> result=[];
        decimal incoming=0,outgoing=0;
        foreach(var line in lines)
        {
            var row=await RefAsync("financeiro",line,"titulo",ct);
            var title=Read(row);
            var value=Number(line,"valor");
            Need(used.Add(row.Id),"O título aparece mais de uma vez no encontro.");
            Need(title["empresa"]==data["empresa"],"Selecione títulos da mesma empresa.");
            Need(!title.ContainsKey("conciliacao") && row.State!="Liquidado","Desfaça a liquidação antes de alterar a compensação.");
            Need(!title.ContainsKey("emissao") || string.CompareOrdinal(title["emissao"],data["data"])<=0,
                "O encontro não pode anteceder a emissão do título.");
            var paid=Number(title,"compensado");
            Need(value>0 && (reverse?value<=paid:value<=Number(title,"valor")-paid),"Confira o saldo disponível de cada título.");
            if(title["tipo"]=="A pagar")outgoing+=value;
            else incoming+=value;
            result.Add(new(row,title,value));
        }
        Need(incoming==outgoing && incoming is >0 and <=999999999999m,
            "A soma dos créditos deve ser igual à das obrigações e estar dentro do limite.");
        data["total"]=Format(incoming);
        return result;
    }

    private async Task SettleAsync(ExpansionRecord row,Dictionary<string,string> data,string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        var undo=action=="desfazer-encontro";
        var day=undo?fields["data"]:data["data"];
        Need(string.CompareOrdinal(day,data["data"])>=0,"O estorno não pode anteceder o encontro.");
        await RequireOpenPeriodAsync(data["empresa"],day[..7],ct);
        var items=await CheckSettlementAsync(data,undo,ct);
        if(undo)
        {
            if(data.ContainsKey("lancamento"))
            {
                var posted=await RefAsync("lancamentos",data,"lancamento",ct);
                var snapshot=Read(posted);
                Need(posted.State=="Contabilizado" && Value(snapshot,"encontro")==row.Id.ToString(),"Confira o lançamento do encontro.");
                await ReverseAccountingAsync(posted,snapshot,fields,ct);
                directory.Write(posted,snapshot,true);
                directory.RecordLinkedEvent(posted,"Estorno do encontro");
            }
            data["motivo"]=fields["motivo"];
            data["estornadoEm"]=day;
            data["estornadoPor"]=directory.Access.User.Name;
            row.State="Estornado";
        }
        else
        {
            if(data.ContainsKey("debito"))
            {
                var entry=await PostOfficeJournalAsync(row,data,day,Number(data,"total"),row.Name,ct);
                data["lancamento"]=entry.Id.ToString();
            }
            row.State="Compensado";
            data["responsavel"]=directory.Access.User.Name;
        }
        foreach(var item in items)
        {
            var paid=Number(item.Data,"compensado")+(undo?-item.Amount:item.Amount);
            var balance=Number(item.Data,"valor")-paid;
            item.Data["compensado"]=Format(paid);
            item.Data["saldo"]=Format(balance);
            item.Row.State=balance==0?"Compensado":paid==0?"Em aberto":"Parcial";
            directory.Write(item.Row,item.Data,true);
            directory.RecordLinkedEvent(item.Row,undo?"Estorno de compensação":"Compensação de título");
        }
    }

    private async Task ReverseAccountingAsync(ExpansionRecord row,Dictionary<string,string> data,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        var date = Value(fields, "data");
        Need(string.CompareOrdinal(date, Value(data, "data")) >= 0, "Use uma data posterior ou igual à do lançamento.");
        await RequireOpenPeriodAsync(Value(data,"empresa"), date[..7], ct);
        var reversed = new Dictionary<string,string>(data)
        {
            ["data"] = date, ["competencia"] = date[..7], ["debito"] = data["credito"], ["credito"] = data["debito"],
            ["superioresDebito"] = Value(data, "superioresCredito"), ["superioresCredito"] = Value(data, "superioresDebito"),
            ["motivo"] = Value(fields, "motivo"), ["estornoDe"] = row.Id.ToString()
        };
        ReversePostings(reversed);
        var reversal = Add("lancamentos", "Estorno · " + row.Name, "Contrapartida", reversed);
        directory.RecordLinkedEvent(reversal,"Contrapartida de lançamento");
        data["estorno"] = reversal.Id.ToString();
        if (data.ContainsKey("notaFiscal"))
        {
            var note = await RefAsync("fiscal",data,"notaFiscal",ct);
            var fieldsNote = Read(note);
            Need(Value(fieldsNote,"lancamentoFiscal")==row.Id.ToString(),"O vínculo da nota mudou. Atualize o Diário.");
            fieldsNote.Remove("lancamentoFiscal");
            fieldsNote["ultimoEstorno"] = reversal.Id.ToString();
            directory.Write(note,fieldsNote,true);
            directory.RecordLinkedEvent(note,"Estorno no Diário");
        }
        if (data.ContainsKey("provisao"))
        {
            var provision = await RefAsync("provisoes", data, "provisao", ct);
            provision.State = "Estornada";
            directory.Write(provision, Read(provision), true);
            directory.RecordLinkedEvent(provision,"Estorno do lançamento");
        }
        row.State = "Estornado";
    }
}
