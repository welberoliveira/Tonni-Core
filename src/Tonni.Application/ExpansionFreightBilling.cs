using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record TransportCharge(string Kind, Guid Id, int Version, string Name, decimal Amount);
public sealed record TransportPayment(string Date,string Reference,decimal Amount,string? Reversal=null)
{
    public static List<TransportPayment> Read(IReadOnlyDictionary<string,string> data) =>
        data.TryGetValue("pagamentos",out var json)?JsonSerializer.Deserialize<List<TransportPayment>>(json)??[]:[];
}

internal sealed partial class ExpansionWorkflow
{
    private async Task<List<(ExpansionRecord Row,TransportCharge Line)>> OpenChargesAsync(
        Dictionary<string,string> bill,CancellationToken ct)
    {
        var client=bill["depositante"];
        var result=new List<(ExpansionRecord,TransportCharge)>();
        foreach(var kind in new[]{"cotacoes","faturamento","ordens-oficina","ordens-transporte"})
        {
            var order=LogisticsOrders.IsOrder(kind);
            var expected=order?"Entregue":"Aprovado";
            var rows=await directory.Scope(kind).Where(row=>!row.Archived && row.State==expected &&
                row.Data.Contains(client)).OrderBy(row=>row.Id).ToListAsync(ct);
            foreach(var row in rows)
            {
                var data=Read(row);
                if (order && Value(data,"pagamento")!="Fatura mensal") continue;
                if (Value(data,"depositante")!=client || Value(data,"competencia")!=bill["competencia"] || data.ContainsKey("fatura")) continue;
                result.Add((row,new(kind,row.Id,row.Version,row.Name,Number(data,"valor"))));
            }
        }
        return result;
    }

    private async Task AssembleBillAsync(Dictionary<string,string> bill,CancellationToken ct)
    {
        var items=await OpenChargesAsync(bill,ct);
        Need(items.Count>0,"Não há fretes ou serviços aprovados em aberto para este cliente e competência.");
        var lines=items.Select(item=>item.Line).ToArray();
        var total=lines.Sum(line=>line.Amount);
        Need(total is >0 and <=999_999_999_999m,"Confira o total dos serviços da competência.");
        bill["itensFatura"]=JsonSerializer.Serialize(lines);
        bill["fretes"]=Format(lines.Where(line=>line.Kind=="cotacoes").Sum(line=>line.Amount));
        bill["armazenagem"]=Format(lines.Where(line=>line.Kind=="faturamento").Sum(line=>line.Amount));
        bill["ordens"]=Format(lines.Where(line=>LogisticsOrders.IsOrder(line.Kind)).Sum(line=>line.Amount));
        bill["valor"]=bill["saldo"]=Format(total);
        bill["recebido"]="0";
    }

    private async Task ActTransportAsync(ExpansionRecord row,Dictionary<string,string> data,string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        directory.Access.Require(Permission.Finance);
        directory.Access.Require(Permission.Clients);
        if(action=="aprovar-servico")
        {
            Need(data.ContainsKey("depositante"),"Vincule o cliente antes de aprovar o serviço.");
            await RefAsync("depositantes",data,"depositante",ct);
            var checkedPrice=new Dictionary<string,string>(data);
            await PriceTransportAsync(row.Kind,checkedPrice,ct);
            Need(Value(checkedPrice,"versaoPreco")==Value(data,"versaoPreco") && Number(checkedPrice,"valor")==Number(data,"valor"),
                "A tarifa foi alterada. Edite e salve o lançamento para revisar o preço atualizado.");
            row.State="Aprovado";
            return;
        }
        if(action=="reabrir-servico")
        {
            Need(!data.ContainsKey("fatura"),"Cancele a fatura antes de reabrir o serviço.");
            data["revisao"]=fields["motivo"];
            row.State="Rascunho";
            return;
        }
        if(action=="emitir-fatura")
        {
            // A aprovação da prévia só pode vincular os mesmos itens, versões e valores.
            var items=await OpenChargesAsync(data,ct);
            Need(items.Count>0 && JsonSerializer.Serialize(items.Select(item=>item.Line).ToArray())==data["itensFatura"],
                "A composição da fatura mudou. Edite e salve o rascunho para revisar os itens.");
            foreach(var (source,_) in items)
            {
                var values=Read(source);
                values["fatura"]=row.Id.ToString();
                source.State="Faturado";
                directory.Write(source,values,true);
                directory.RecordLinkedEvent(source,"Vinculado à fatura");
            }
            data["emissao"]=Today();
            row.State="Em aberto";
            return;
        }
        if(action=="cancelar-fatura")
        {
            Need(Number(data,"recebido")==0,"Estorne os pagamentos antes de cancelar.");
            await GuardCommissionSourceAsync(row.Id,null,ct);
            var sources=new List<ExpansionRecord>();
            foreach(var line in JsonSerializer.Deserialize<TransportCharge[]>(data["itensFatura"])!)
            {
                var source=await directory.GetAsync(line.Kind,line.Id,ct);
                Need(source.State=="Faturado" && Value(Read(source),"fatura")==row.Id.ToString(),"Confira os lançamentos vinculados.");
                sources.Add(source);
            }
            foreach(var source in sources)
            {
                var values=Read(source);
                values.Remove("fatura");
                source.State=LogisticsOrders.IsOrder(source.Kind)?"Entregue":"Aprovado";
                directory.Write(source,values,true);
                directory.RecordLinkedEvent(source,"Liberado por cancelamento de fatura");
            }
            row.State="Cancelada";
            data["saldo"]="0";
            data["cancelamento"]=fields["motivo"];
            return;
        }
        var payments=TransportPayment.Read(data);
        if(action=="receber-fatura")
        {
            Need(!Earlier(fields["data"],data["emissao"]) && !Earlier(Today(),fields["data"]),
                "Informe uma data entre a emissão e hoje.");
            var value=Number(fields,"valor");
            Need(value<=Number(data,"saldo"),"O pagamento supera o saldo da fatura.");
            Need(!payments.Any(p=>p.Reversal==null && p.Reference.Equals(fields["referencia"],StringComparison.OrdinalIgnoreCase)),
                "Já existe um recebimento com essa referência na fatura.");
            payments.Add(new(fields["data"],fields["referencia"],value));
        }
        else if(action=="estornar-recebimento")
        {
            var i=payments.FindLastIndex(p=>p.Reversal==null);
            Need(i>=0,"Não há recebimentos para estornar.");
            await GuardCommissionSourceAsync(row.Id,payments[i].Reference,ct);
            payments[i]=payments[i] with {Reversal=fields["motivo"]};
        }
        else throw new InvalidData("Operação de cobrança desconhecida.");
        var paid=payments.Where(p=>p.Reversal==null).Sum(p=>p.Amount);
        var balance=Number(data,"valor")-paid;
        data["pagamentos"]=JsonSerializer.Serialize(payments);
        data["recebido"]=Format(paid);
        data["saldo"]=Format(balance);
        row.State=balance==0?"Quitada":paid>0?"Parcial":"Em aberto";
    }
}
