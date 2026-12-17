using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkOrderLine(string Type,string Name,string Unit,decimal Quantity,decimal Price,decimal Discount,
    decimal Amount,decimal Cost,string? Notes,int? CatalogVersion);

public static class LogisticsOrders
{
    public static bool IsOrder(string key)=>key is "ordens-oficina" or "ordens-transporte";
    public static bool Restricted(string key)=>IsOrder(key) || key is "painel-ordens" or "servicos-oficina";
    public static List<WorkOrderLine> Lines(IReadOnlyDictionary<string,string> values)=>
        values.TryGetValue("itensOS",out var json)?JsonSerializer.Deserialize<List<WorkOrderLine>>(json)??[]:[];
    public static List<Dictionary<string,string>> Rows(IReadOnlyDictionary<string,string> values,string key)=>
        values.TryGetValue(key,out var json)?JsonSerializer.Deserialize<List<Dictionary<string,string>>>(json)??[]:[];
    public static bool Parse(string? value,out DateTime time)=>DateTime.TryParseExact(value,
        ["yyyy-MM-dd'T'HH:mm","yyyy-MM-dd'T'HH:mm:ss"],CultureInfo.InvariantCulture,DateTimeStyles.None,out time);
    public static string Stamp(string? value)=>Parse(value,out var when)?when.ToString("dd/MM/yyyy HH:mm"):"—";
    public static string Place(string name,IReadOnlyDictionary<string,string> values)=>name+" · "+values["endereco"];
}

internal sealed partial class ExpansionWorkflow
{
    private async Task CheckOrderCatalogAsync(ExpansionRecord row,Dictionary<string,string> data,CancellationToken ct)
    {
        if(row.Kind=="servicos-oficina")
        {
            Need(data.ContainsKey("promocao")==data.ContainsKey("ate"),"Preencha o preço e o vencimento da promoção juntos.");
            if(data.ContainsKey("promocao"))
                Need(Number(data,"promocao")<Number(data,"preco"),"O preço promocional deve ser menor que o preço normal.");
        }
        var field=row.Kind=="servicos-oficina"?"codigo":"nome";
        var others=await FleetRowsAsync(row.Kind,row.Id,ct);
        Need(!others.Any(r=>SameTeamCode(Read(r)[field],data[field])),"Esse código ou nome já existe nesta filial.");
        row.State=data["status"];
    }

    private async Task BindRouteChoicesAsync(Dictionary<string,string> data,CancellationToken ct)
    {
        foreach(var key in new[]{"origem","destino","motivo"})
        {
            if(!data.ContainsKey(key+"Id")) continue;
            var why=key=="motivo";
            var item=await RefAsync(why?"motivos-frota":"locais-frota",data,key+"Id",ct);
            Need(item.State=="Ativo","Escolha um local ou motivo ativo.");
            data[key]=why?item.Name:LogisticsOrders.Place(item.Name,Read(item));
            Need(data[key].Length<=500,"Reduza o nome ou endereço do local.");
        }
        Need(!data.ContainsKey("origemId") || Value(data,"destinoId")!=data["origemId"],
            "Os locais de origem e destino devem ser diferentes.");
    }

    internal async Task PriceOrderAsync(string kind,Dictionary<string,string> data,CancellationToken ct)
    {
        var lines=new List<WorkOrderLine>();
        decimal services=0,goods=0,costs=Number(data,"terceiros");
        foreach(var group in new[]{"servicosOS","produtosOS"})
        {
            foreach(var line in LogisticsOrders.Rows(data,group))
            {
                var service=group=="servicosOS";
                var rate=line;
                int? version=null;
                var unit="Un.";
                var label=Value(line,"item");
                if(service)
                {
                    var item=await RefAsync("servicos-oficina",line,"servico",ct);
                    rate=Read(item);
                    var area=kind=="ordens-oficina"?"Oficina":"Transporte";
                    Need(item.State=="Ativo" && (rate["area"]=="Ambas" || rate["area"]==area),
                        "Confira se o serviço está ativo e se pode ser usado neste tipo de ordem.");
                    version=item.Version;
                    label=rate["codigo"]+" · "+item.Name;
                    unit=rate["unidade"];
                }
                else if(line.TryGetValue("codigo",out var code)) label=code+" · "+label;
                var qty=Number(line,"quantidade");
                var promotion=service && rate.ContainsKey("promocao") && !Earlier(rate["ate"],Today());
                var price=Number(rate,promotion?"promocao":"preco");
                var discount=Number(line,"desconto");
                var amount=FleetRound(qty*price)-discount;
                Need(amount>=0,"O desconto da linha excede o valor dos itens.");
                var cost=FleetRound(qty*Number(rate,"custo"));
                costs+=cost;
                if(service) services+=amount; else goods+=amount;
                lines.Add(new(service?"Serviço":line["tipo"],label,unit,qty,price,discount,amount,cost,line.GetValueOrDefault("obs"),version));
            }
        }
        Need(lines.Count>0,"Adicione pelo menos um serviço, peça, produto ou material.");
        var net=services+goods+Number(data,"acrescimo")-Number(data,"desconto");
        Need(net is >=0 and <=999_999_999_999m && costs<=999_999_999_999m,"Confira os valores e descontos da ordem.");
        if(data["pagamento"]=="Sem cobrança") net=0;
        else Need(net>0,"Escolha sem cobrança se a ordem não tiver valor a receber.");
        var commission=FleetRound(net*Number(data,"taxaComissao")/100);
        data["itensOS"]=JsonSerializer.Serialize(lines);
        data["servicos"]=Format(services);
        data["produtos"]=Format(goods);
        data["valor"]=Format(net);
        data["custo"]=Format(costs);
        data["comissao"]=Format(commission);
        data["margem"]=Format(net-costs-commission);
    }

    private async Task CheckOrderLinksAsync(string kind,Dictionary<string,string> values,CancellationToken ct)
    {
        foreach(var key in new[]{"tecnico","consultor"})
            if(values.ContainsKey(key))
                Need((await RefAsync("colaboradores-frota",values,key,ct)).State=="Ativo","Selecione um colaborador ativo.");
        if(values.ContainsKey("depositante")) await RefAsync("depositantes",values,"depositante",ct);
        if(kind=="ordens-transporte" && values.ContainsKey("viagem"))
        {
            var trip=await RefAsync("viagens",values,"viagem",ct);
            Need(trip.State!="Cancelada","A viagem foi cancelada. Selecione outra viagem.");
            var route=Read(trip);
            Need(values["origem"]==route["origem"] && values["destino"]==route["destino"],
                "O trecho difere da viagem. Confira a origem e o destino.");
        }
    }

    private async Task SaveOrderAsync(ExpansionRecord row,Dictionary<string,string> data,CancellationToken ct)
    {
        Need(data.ContainsKey("depositante")!=(Value(data,"consumidor")=="true"),"Selecione um cliente ou marque consumidor final.");
        Need(data["pagamento"]!="Fatura mensal" || data.ContainsKey("depositante"),"Vincule um cliente para a fatura mensal.");
        Need(LogisticsOrders.Parse(data["entrada"],out var entered),"Informe uma data e hora de entrada válidas.");
        if(data.TryGetValue("previsao",out var forecast))
            Need(LogisticsOrders.Parse(forecast,out var deadline) && deadline>=entered,"Confira a previsão de entrega.");
        if(data.ContainsKey("revisaoData")) Need(!Earlier(data["revisaoData"],data["entrada"][..10]),"A revisão é anterior à entrada.");
        if(data.ContainsKey("proxima")) Need(Number(data,"proxima")>=Number(data,"kmEntrada"),"Confira o km da revisão.");
        var shop=row.Kind=="ordens-oficina";
        if(data.ContainsKey("veiculo"))
        {
            var vehicle=await RefAsync("frota",data,"veiculo",ct);
            var vehicleData=Read(vehicle);
            Need(!data.ContainsKey("placa") || Plate(data)==Plate(vehicleData),"A placa é diferente da cadastrada na frota.");
            data["placa"]=vehicleData["placa"];
            data["marca"]=string.Join(" ",new[]{Value(vehicleData,"marca"),Value(vehicleData,"modelo")}).Trim();
            Need(!data.ContainsKey("kmEntrada") || Number(data,"kmEntrada")>=Number(vehicleData,"km"),"Km inferior ao odômetro da frota.");
        }
        else if(data.ContainsKey("placa"))
        {
            data["placa"]=Plate(data);
            Need(data["placa"].Length is >=1 and <=8,"Confira a placa informada.");
            Need(!(await FleetRowsAsync("frota",Guid.Empty,ct)).Any(r=>Plate(Read(r))==data["placa"]),
                "Esta placa já está na frota. Vincule o veículo cadastrado.");
        }
        var number=Value(data,"comanda",(shop?"OF-":"TR-")+row.Id.ToString("N")[..10].ToUpperInvariant());
        Need(number.Length<=20,"Use até 20 caracteres na comanda.");
        var others=await FleetRowsAsync(row.Kind,row.Id,ct);
        Need(!others.Any(r=>SameTeamCode(Read(r)["comanda"],number)),"A comanda já existe na filial.");
        data["comanda"]=number;
        await CheckOrderLinksAsync(row.Kind,data,ct);
        await PriceOrderAsync(row.Kind,data,ct);
        row.State="Orçamento";
    }

    private async Task GuardTripOrderAsync(string id,CancellationToken ct)
    {
        var linked=await LinkedFleetRowsAsync("ordens-transporte",id,ct);
        Need(!linked.Any(r=>Value(Read(r),"viagem")==id && r.State is "Aprovada" or "Em andamento" or "Aguardando peças"),
            "Revise ou cancele a ordem de transporte aprovada antes de alterar a viagem.");
    }

    private async Task CheckOrderStartAsync(ExpansionRecord row,Dictionary<string,string> data,CancellationToken ct)
    {
        await CheckOrderLinksAsync(row.Kind,data,ct);
        if(row.Kind!="ordens-oficina")return;
        var running=await directory.Scope(row.Kind).AsNoTracking().Where(r=>!r.Archived && r.Id!=row.Id &&
            (r.State=="Em andamento" || r.State=="Aguardando peças")).ToListAsync(ct);
        foreach(var key in new[]{"box","placa"})
            if(data.TryGetValue(key,out var value)) Need(!running.Any(r=>key=="placa"?Plate(Read(r))==Plate(data):
                Value(Read(r),key)==value),"O box ou a placa já está em outra ordem em execução.");
        if(!data.ContainsKey("veiculo"))return;
        var vehicle=await RefAsync("frota",data,"veiculo",ct);
        var spec=Read(vehicle);
        Need(vehicle.State=="Disponível" && Plate(data)==Plate(spec),"Confira a placa e a disponibilidade do veículo.");
        Need(!data.ContainsKey("kmEntrada") || Number(data,"kmEntrada")>=Number(spec,"km"),"Revise a leitura da entrada antes de executar.");
        spec["oficinaAtual"]=row.Id.ToString();
        SetFleetState(vehicle,spec,"Na oficina","Entrada em oficina");
    }

    private async Task ReleaseWorkshopAsync(ExpansionRecord row,Dictionary<string,string> data,CancellationToken ct)
    {
        if(!data.ContainsKey("veiculo") || row.State is not ("Em andamento" or "Aguardando peças")) return;
        var vehicle=await RefAsync("frota",data,"veiculo",ct);
        var spec=Read(vehicle);
        Need(vehicle.State=="Na oficina" && Value(spec,"oficinaAtual")==row.Id.ToString(),"Confira a ocupação da oficina.");
        spec.Remove("oficinaAtual");
        SetFleetState(vehicle,spec,"Disponível","Saída da oficina");
    }

    private async Task ActOrderAsync(ExpansionRecord row,Dictionary<string,string> data,string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        switch(action)
        {
            case "enviar-os":
            case "autorizar-os":
                await CheckOrderLinksAsync(row.Kind,data,ct);
                var check=new Dictionary<string,string>(data);
                await PriceOrderAsync(row.Kind,check,ct);
                Need(check["itensOS"]==data["itensOS"] && check["valor"]==data["valor"],
                    "O catálogo mudou. Revise e salve o orçamento antes de aprovar.");
                if(action=="autorizar-os") data["autorizacao"]=fields["autorizacao"];
                row.State=action=="enviar-os"?"Aguardando aprovação":"Aprovada";
                break;
            case "recusar-os":
            case "revisar-os":
                data["motivo"]=fields["motivo"];
                data.Remove("autorizacao");
                row.State=action=="recusar-os"?"Reprovada":"Orçamento";
                break;
            case "iniciar-os":
                await CheckOrderStartAsync(row,data,ct);
                row.State="Em andamento";
                break;
            case "aguardar-os":
                data["motivo"]=fields["motivo"];
                row.State="Aguardando peças";
                break;
            case "retomar-os":
                row.State="Em andamento";
                break;
            case "finalizar-os":
                Need(!fields.ContainsKey("kmSaida") || Number(fields,"kmSaida")>=Number(data,"kmEntrada"),
                    "O km de saída é inferior ao de entrada.");
                if(data.ContainsKey("viagem"))
                    Need((await RefAsync("viagens",data,"viagem",ct)).State=="Concluída","Registre o retorno da viagem antes de concluir a ordem.");
                await ReleaseWorkshopAsync(row,data,ct);
                foreach(var (key,value) in fields) data[key]=value;
                row.State="Terminada";
                break;
            case "entregar-os":
                Need(LogisticsOrders.Parse(fields["entrega"],out var delivery) && LogisticsOrders.Parse(data["entrada"],out var opened)
                    && delivery>=opened && delivery<=DateTime.Now,"A entrega deve estar entre a entrada e o momento atual.");
                data["entrega"]=fields["entrega"];
                data["recebidoPor"]=fields["recebidoPor"];
                data["data"]=fields["entrega"][..10];
                data["competencia"]=fields["entrega"][..7];
                row.State="Entregue";
                break;
            case "cancelar-os":
                await ReleaseWorkshopAsync(row,data,ct);
                data["motivo"]=fields["motivo"];
                row.State="Cancelada";
                break;
            default: throw new InvalidData("Ação de ordem indisponível.");
        }
    }
}
