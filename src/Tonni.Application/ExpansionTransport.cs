using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ExpansionDirectory
{
    public async Task<Dictionary<string,string>> PreviewTransportAsync(string key, ExpansionInput input, CancellationToken ct)
    {
        if(product.Slug!="logistica" || key is not ("cotacoes" or "faturamento" or "faturas-transporte" or "comissoes-frota" or "acertos-equipe" or "ordens-oficina" or "ordens-transporte")) throw new MissingRecord();
        var form=Resolve(key);
        var fields=await ValidateAsync(form.Fields,input.Fields,ct);
        var workflow=new ExpansionWorkflow(this);
        if(LogisticsOrders.IsOrder(key))
        {
            await ValidateGroupsAsync(form,input,fields,ct);
            await workflow.PriceOrderAsync(key,fields,ct);
        }
        else if(key=="comissoes-frota") await workflow.PriceCommissionAsync(fields,ct);
        else if(key=="acertos-equipe") await workflow.PrepareSettlementAsync(fields,ct);
        else await workflow.PriceTransportAsync(key,fields,ct);
        return fields;
    }

    public async Task<ExpansionOption[]> TripsFromRouteAsync(Guid id,CancellationToken ct)
    {
        if (product.Slug!="logistica") throw new MissingRecord();
        Resolve("viagens");
        var origin=id.ToString();
        var trips=await Scope("viagens").AsNoTracking().Where(r=>!r.Archived && r.Data.Contains(origin))
            .OrderByDescending(r=>r.Changed).ToListAsync(ct);
        return trips.Where(r=>Read(r).GetValueOrDefault("modeloRota")==origin)
            .Select(r=>new ExpansionOption(r.Id.ToString(),r.Name+" · "+r.State)).ToArray();
    }
}

internal sealed partial class ExpansionWorkflow
{
    private async Task ScheduleRouteAsync(ExpansionRecord model,Dictionary<string,string> template,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        var day=fields["data"];
        var hour=Value(fields,"hora",template["hora"]);
        var start=DateTime.ParseExact(day+" "+hour,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture);
        var duration=(int)Number(template,"duracao");
        Need(start<=DateTime.MaxValue.AddMinutes(-duration),"Confira a data de chegada da viagem.");
        var end=start.AddMinutes(duration);
        var name=Value(fields,"nome",model.Name+" · "+start.ToString("dd/MM/yyyy HH:mm",CultureInfo.InvariantCulture));
        var trip=new Dictionary<string,string>{
            ["nome"]=name[..Math.Min(240,name.Length)],["modeloRota"]=model.Id.ToString(),["nomeModelo"]=model.Name,
            ["veiculo"]=fields["veiculo"],["condutor"]=fields["condutor"],["data"]=day,["hora"]=hour,
            ["fim"]=end.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),["ate"]=end.ToString("HH:mm",CultureInfo.InvariantCulture)
        };
        foreach(var key in new[]{"origem","destino","estimativa","cliente","motivo","carga","descricao","tarifa","obs","paradas","origemId","destinoId","motivoId"})
            if(template.TryGetValue(key,out var value)) trip[key]=value;
        // Programações de modelo respeitam os mesmos conflitos, capacidade e CNH da inclusão manual.
        var row=new ExpansionRecord {Kind="viagens",Name=trip["nome"],State="Programada"};
        await SaveFleetAsync(row,trip,false,ct);
        var created=Add("viagens",row.Name,row.State,trip);
        directory.RecordLinkedEvent(created,"Programada pelo modelo de rota");
    }

    private static void CheckDestination(Dictionary<string,string> fields)
    {
        if(fields.TryGetValue("uf",out var uf))
        {
            Need(uf.Length==2 && uf.All(char.IsAsciiLetter),"Informe a UF do destino com duas letras.");
            fields["uf"]=uf.ToUpperInvariant();
        }
        if(fields.TryGetValue("ibge",out var city))
            Need(city.Length==7 && city.All(char.IsAsciiDigit),"Informe o código IBGE do município com sete dígitos.");
    }

    private async Task SaveTransportAsync(ExpansionRecord row,Dictionary<string,string> fields,bool editing,CancellationToken ct)
    {
        if(row.Kind=="metas-frota")
        {
            Need(!(await FleetRowsAsync(row.Kind,row.Id,ct)).Any(r=>Value(Read(r),"competencia")==fields["competencia"]),
                "Já existe uma meta de custo para este mês na filial.");
            return;
        }
        if(row.Kind is "cotacoes" or "faturamento" or "faturas-transporte")
        {
            await PriceTransportAsync(row.Kind,fields,ct);
            if(editing && Read(row).TryGetValue("revisao",out var note)) fields["revisao"]=note;
            row.State="Rascunho";
            return;
        }
        row.State=fields["status"];
        if(row.Kind=="modelos-rota")
        {
            await BindRouteChoicesAsync(fields,ct);
            return;
        }
        CheckDates(fields,"inicio","fim");
        if(row.Kind=="tabelas-frete")
        {
            CheckDestination(fields);
            Need(new[]{"tarifa","base","minimo","porKg","seguro"}.Any(k=>Number(fields,k)>0),
                "Informe ao menos um componente do preço do frete.");
            return;
        }
        if(editing)
        {
            var old=Read(row);
            Need(old["depositante"]==fields["depositante"] && old["modo"]==fields["modo"],
                "O cliente e o modo de cobrança são fixos. Para alterá-los, crie outra regra.");
        }
        if(row.State!="Ativo") return;
        foreach(var other in await FleetRowsAsync(row.Kind,row.Id,ct))
        {
            var existing=Read(other);
            if(other.State!="Ativo" || existing["depositante"]!=fields["depositante"] || existing["modo"]!=fields["modo"]) continue;
            Need(Earlier(Value(existing,"fim","9999-12-31"),fields["inicio"]) ||
                Earlier(Value(fields,"fim","9999-12-31"),existing["inicio"]),
                "Outra regra ativa do mesmo cliente e modo de cobrança já cobre esse período.");
        }
    }

    internal async Task PriceTransportAsync(string kind,Dictionary<string,string> data,CancellationToken ct)
    {
        if(kind=="faturas-transporte")
        {
            await AssembleBillAsync(data,ct);
            return;
        }
        var freight=kind=="cotacoes";
        var reference=freight?"tabela":"regra";
        var day=Value(data,"data",freight?Today():data["competencia"]+"-01");
        data["data"]=day;
        if(freight) data["competencia"]=day[..7];
        else Need(day[..7]==data["competencia"],"A data de referência precisa pertencer à competência do serviço.");
        Dictionary<string,string> rate=[];
        if(data.ContainsKey(reference))
        {
            var linked=await RefAsync(freight?"tabelas-frete":"regras-armazenagem",data,reference,ct);
            rate=Read(linked);
            Need(linked.State=="Ativo" && !Earlier(day,rate["inicio"]) && !Earlier(Value(rate,"fim","9999-12-31"),day),
                "A tarifa selecionada não está ativa ou está fora da vigência.");
            Need(!rate.ContainsKey("depositante") || rate["depositante"]==Value(data,"depositante"),"Confira o cliente da tarifa.");
            data["versaoPreco"]=Format(linked.Version);
            data["nomeTabela"]=linked.Name;
        }
        if(freight) PriceFreight(data,rate);
        else
        {
            Need(rate.Count>0 ^ data.ContainsKey("custo"),"Informe somente a regra de preço ou o preço avulso.");
            var price=rate.Count==0?Number(data,"custo"):Number(rate,"custo");
            var units=Number(data,"quantidade");
            var exempt=Math.Min(units,Number(rate,"franquia"));
            data["isentas"]=Format(exempt);
            data["modo"]=Value(rate,"modo","Avulso");
            data["unitario"]=Format(price);
            data["valor"]=Format(Math.Max(Number(rate,"minimo"),FleetRound(price*(units-exempt))));
        }
        Need(Number(data,"valor")<=999_999_999_999m,"O total excede o limite por lançamento.");
    }

    private static void PriceFreight(Dictionary<string,string> data,Dictionary<string,string> rate)
    {
        CheckDestination(data);
        Need(rate.Count>0 ^ data.ContainsKey("tarifa"),"Informe somente a tabela de frete ou a tarifa avulsa.");
        foreach(var key in new[]{"origem","destino","uf","ibge","regiao"})
            Need(!rate.ContainsKey(key) || string.Equals(rate[key],Value(data,key),StringComparison.OrdinalIgnoreCase),
                "O trecho não corresponde à tabela. Confira origem, destino, UF, IBGE e região.");
        var weight=Math.Max(Number(data,"peso"),Number(data,"cubagem")*Number(rate,"fator"));
        var perKm=Number(rate.Count==0?data:rate,"tarifa");
        var basePrice=Number(rate,"base");
        var distance=FleetRound(Number(data,"distancia")*perKm);
        var load=FleetRound(weight*Number(rate,"porKg"));
        var insurance=FleetRound(Number(rate,"seguro")*Number(data,"mercadoria")/100m);
        var sum=basePrice+distance+load+insurance;
        var total=Math.Max(sum,Number(rate,"minimo"));
        Need(total>0,"Confira os valores da carga e da tarifa. O frete calculado deve ser positivo.");
        data["pesoCobravel"]=Format(weight);
        data["fixo"]=Format(basePrice);
        data["quilometragem"]=Format(distance);
        data["carga"]=Format(load);
        data["adicional"]=Format(insurance);
        data["complemento"]=Format(total-sum);
        data["valor"]=Format(total);
    }
}
