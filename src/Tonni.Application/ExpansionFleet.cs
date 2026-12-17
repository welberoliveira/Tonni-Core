using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed partial class ExpansionWorkflow
{
    private static string FleetTime(Dictionary<string,string> data, string day="data", string hour="hora")
        => data[day]+" "+Value(data,hour,"00:00");

    private static bool Earlier(string first,string second) => string.CompareOrdinal(first,second)<0;

    private static string Plate(Dictionary<string,string> fields) =>
        string.Concat(Value(fields,"placa").Where(char.IsLetterOrDigit)).ToUpperInvariant();

    private async Task<List<ExpansionRecord>> FleetRowsAsync(string kind,Guid except,CancellationToken ct) =>
        await directory.Scope(kind).AsNoTracking().Where(r=>!r.Archived && r.Id!=except).ToListAsync(ct);

    private async Task<List<ExpansionRecord>> LinkedFleetRowsAsync(string kind, string id, CancellationToken ct) =>
        await directory.Scope(kind).AsNoTracking().Where(r=>!r.Archived && r.Data.Contains(id)).ToListAsync(ct);

    private async Task SaveFleetAsync(ExpansionRecord row, Dictionary<string,string> data,bool editing,CancellationToken ct)
    {
        var old = Read(row);
        var id = row.Id.ToString();
        switch(row.Kind)
        {
            case "frota":
                Need(Number(data,"km")>=Number(data,"inicial") && Number(data,"km")>=Number(old,"km"),
                    "O odômetro não pode retroceder. Confira os quilômetros inicial e atual.");
                if (old.TryGetValue("marco",out var stamp))
                {
                    Need(Number(data,"km")==Number(old,"km"),"Use Leituras do odômetro para atualizar a quilometragem.");
                    data["marco"]=stamp;
                }
                data["placa"]=data["placa"].ToUpperInvariant();
                var plate=Plate(data);
                Need(plate.Length>0,"Informe uma placa válida.");
                if (!editing || plate!=Plate(old))
                    Need(!(await FleetRowsAsync("frota",row.Id,ct)).Any(r=>Plate(Read(r))==plate),
                        "A placa já está cadastrada na filial.");
                if (editing && data["status"]!="Disponível") await CheckScheduleChangeAsync(id,ct);
                row.State=data["status"];
                break;
            case "motoristas":
                CheckDates(data,"nascimento","primeira");
                CheckDates(data,"primeira","validade");
                CheckDates(data,"admissao","demissao");
                Need(Value(data,"consentimento")!="true" || data.ContainsKey("finalidade"),"Informe a finalidade do tratamento.");
                Need(!data.ContainsKey("demissao") || data["status"]=="Inativo","Confira o desligamento e a situação do motorista.");
                Need(!(await FleetRowsAsync("motoristas",row.Id,ct)).Any(r=>Value(Read(r),"cnh")==data["cnh"]),
                    "Esta CNH já está cadastrada na filial.");
                if (editing && (data["status"]!="Ativo" || Earlier(data["validade"],old["validade"]))) await CheckScheduleChangeAsync(id,ct);
                row.State=data["status"];
                break;
            case "reservas-frota":
                if (editing) await RequireFreeBookingAsync(id,ct);
                await CheckScheduleAsync(row,data,ct);
                break;
            case "viagens":
                if(editing) await GuardTripOrderAsync(id,ct);
                if(!data.ContainsKey("modeloRota")) await BindRouteChoicesAsync(data,ct);
                if(editing && old.TryGetValue("modeloRota",out var model))
                {
                    data["modeloRota"]=model;
                    data["nomeModelo"]=old["nomeModelo"];
                }
                if (editing && (await LinkedFleetRowsAsync("checklists",id,ct)).Any(r=>r.State=="Concluído"))
                    Need(new[]{"veiculo","condutor","data","hora","fim","ate","reserva"}.All(k=>Value(data,k)==Value(old,k)),
                        "Há checklist concluído. Cancele a programação antes de trocar veículo, motorista, horário ou reserva.");
                await CheckScheduleAsync(row,data,ct);
                data["custo"]=Format(Number(data,"pedagios")+Number(data,"hospedagem")+Number(data,"alimentacao")+Number(data,"outros"));
                break;
            case "tipos-checklist":
            case "categorias-frota":
                if (editing && old["tipo"]!=data["tipo"])
                {
                    var children = row.Kind=="tipos-checklist" ? new[]{"checklists"} : ["manutencoes","caixa-frota"];
                    foreach (var child in children)
                        Need((await LinkedFleetRowsAsync(child,id,ct)).Count==0,"Este tipo já está em uso. Cadastre outro tipo.");
                }
                if (row.Kind=="tipos-checklist") Need(data["tipo"]!="Avulso" || Value(data,"obrigatorio")!="true",
                    "Um checklist avulso não pode ser obrigatório para viagens.");
                break;
            case "checklists":
                await CheckChecklistAsync(data,ct);
                break;
            case "postos":
                Need(Value(data,"convenio")=="true" || Number(data,"percentual")==0,"Ative o convênio para aplicar o desconto.");
                break;
            case "abastecimentos":
                await PriceFuelAsync(data,ct);
                break;
            case "caixa-frota":
                var category=Read(await RefAsync("categorias-frota",data,"categoria",ct));
                Need(category["tipo"]!="Serviço","Escolha uma categoria de receita ou despesa.");
                data["tipo"]=category["tipo"];
                Need(!data.ContainsKey("parcelas") || Number(data,"parcelas")>=1,"Informe ao menos uma parcela.");
                NetFleetValue(data,Number(data,"valor"));
                break;
            case "manutencoes":
                if (data.ContainsKey("categoria"))
                    Need(Read(await RefAsync("categorias-frota",data,"categoria",ct))["tipo"]=="Serviço","Escolha uma categoria de serviço.");
                Need(!data.ContainsKey("proxima") || Number(data,"proxima")>Number(data,"km"),"Confira o KM da próxima revisão.");
                break;
            case "multas":
                CheckDates(data,"data","vencimento");
                CheckDates(data,"data","notificacao");
                CheckDates(data,"notificacao","prazo");
                CheckDates(data,"notificacao","indicacao");
                var fine=Number(data,data.ContainsKey("comDesconto")?"comDesconto":"valor");
                Need(fine<=Number(data,"valor"),"O desconto não pode aumentar o valor da multa.");
                Need(Number(data,"percentual")==0 || data.ContainsKey("condutor"),"Indique o motorista responsável.");
                data["liquido"]=Format(fine);
                data["parte"]=Format(FleetRound(fine*Number(data,"percentual")/100));
                break;
            case "documentos-frota":
                CheckDates(data,"data","vencimento");
                NetFleetValue(data,Number(data,"valor")+Number(data,"multa")+Number(data,"juros"));
                break;
            case "seguros":
                CheckDates(data,"data","vencimento");
                if (editing)
                    foreach (var claim in await LinkedFleetRowsAsync("sinistros",id,ct)) CheckPolicy(data,Read(claim));
                break;
            case "sinistros":
                if (data.ContainsKey("seguro")) CheckPolicy(Read(await RefAsync("seguros",data,"seguro",ct)),data);
                break;
        }
    }

    private static void CheckDates(Dictionary<string,string> data,string start,string end)
    {
        if (data.TryGetValue(start,out var begin) && data.TryGetValue(end,out var finish))
            Need(!Earlier(finish,begin),"Confira a ordem das datas informadas.");
    }

    private static void CheckPolicy(Dictionary<string,string> policy,Dictionary<string,string> claim) =>
        Need(policy["veiculo"]==claim["veiculo"] && !Earlier(claim["data"],policy["data"]) && !Earlier(policy["vencimento"],claim["data"]),
            "Selecione uma apólice do veículo vigente no dia do sinistro.");

    private static void NetFleetValue(Dictionary<string,string> data,decimal amount)
    {
        var net=amount-Number(data,"desconto");
        Need(net>=0,"O desconto excede o total.");
        data["liquido"]=Format(net);
    }

    private async Task CheckScheduleChangeAsync(string id,CancellationToken ct)
    {
        await CheckRouteDriverAsync(id,ct);
        foreach(var kind in new[]{"reservas-frota","viagens"})
            Need(!(await LinkedFleetRowsAsync(kind,id,ct)).Any(r=>r.State is "Reservada" or "Programada" or "Em viagem"),
                "Há reserva ou viagem em aberto. Conclua ou cancele a programação antes da alteração.");
    }

    private async Task RequireFreeBookingAsync(string id,CancellationToken ct) =>
        Need(!(await LinkedFleetRowsAsync("viagens",id,ct)).Any(r=>r.State is "Programada" or "Em viagem"),
            "Cancele primeiro a viagem vinculada à reserva.");

    private async Task CheckScheduleAsync(ExpansionRecord row,Dictionary<string,string> data,CancellationToken ct)
    {
        var start=FleetTime(data);
        var end=FleetTime(data,"fim","ate");
        Need(Earlier(start,end),"O término deve ser posterior ao início.");
        var vehicle=await RefAsync("frota",data,"veiculo",ct);
        var spec=Read(vehicle);
        Need(vehicle.State is "Disponível" or "Em viagem" or "Em rota","Veículo indisponível para programação.");
        var driver=await RefAsync("motoristas",data,"condutor",ct);
        Need(driver.State=="Ativo" && !Earlier(Read(driver)["validade"],data["fim"]),"Confira a situação e a validade da CNH do motorista.");
        foreach (var k in new[]{"carga","passageiros"})
            Need(!spec.ContainsKey(k) || Number(data,k)<=Number(spec,k),"A viagem excede a capacidade do veículo.");
        if (data.ContainsKey("reserva"))
        {
            var booking=await RefAsync("reservas-frota",data,"reserva",ct);
            var b=Read(booking);
            Need(booking.State=="Reservada" && data["veiculo"]==b["veiculo"] && data["condutor"]==b["condutor"] &&
                !Earlier(start,FleetTime(b)) && !Earlier(FleetTime(b,"fim","ate"),end),
                "Confira a reserva, o veículo, o motorista e o intervalo da viagem.");
        }
        foreach (var kind in new[]{"reservas-frota","viagens"})
        {
            var active=await directory.Scope(kind).AsNoTracking().Where(r=>!r.Archived && r.Id!=row.Id &&
                (r.State=="Reservada" || r.State=="Programada" || r.State=="Em viagem")).ToListAsync(ct);
            foreach(var other in active)
            {
                if (other.Id.ToString()==Value(data,"reserva")) continue;
                var otherData=Read(other);
                if (data.ContainsKey("reserva") && data["reserva"]==Value(otherData,"reserva"))
                    throw new InvalidData("A reserva já possui uma viagem.");
                if (data["veiculo"]!=otherData["veiculo"] && data["condutor"]!=otherData["condutor"]) continue;
                Need(!Earlier(start,FleetTime(otherData,"fim","ate")) || !Earlier(FleetTime(otherData),end),
                    "O veículo ou motorista já possui uma programação nesse intervalo.");
            }
        }
    }

    private async Task CheckVehicleDispatchAsync(ExpansionRecord vehicle,CancellationToken ct)
    {
        var now=DateTime.Now.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture);
        foreach(var kind in new[]{"reservas-frota","viagens"})
            foreach (var row in await LinkedFleetRowsAsync(kind,vehicle.Id.ToString(),ct))
            {
                if (row.State is not ("Reservada" or "Programada")) continue;
                var data=Read(row);
                Need(Earlier(now,FleetTime(data)) || !Earlier(now,FleetTime(data,"fim","ate")),"Veículo reservado neste horário.");
            }
    }

    private async Task CheckChecklistAsync(Dictionary<string,string> data,CancellationToken ct)
    {
        var type=Read(await RefAsync("tipos-checklist",data,"modelo",ct))["tipo"];
        if (type=="Avulso") { Need(!data.ContainsKey("viagem"),"Deixe a viagem em branco para um checklist avulso."); return; }
        var trip=await RefAsync("viagens",data,"viagem",ct);
        var plan=Read(trip);
        Need(trip.State==(type=="Saída"?"Programada":"Em viagem") && plan["veiculo"]==data["veiculo"] && plan["condutor"]==data["condutor"],
            "Confira a etapa, o veículo e o motorista da viagem.");
        Need(!Earlier(data["data"],plan["data"]) && (type!="Retorno" || !Earlier(FleetTime(data),FleetTime(plan,"saida","horaSaida"))),
            "A data do checklist antecede a viagem.");
    }

    private async Task RequireChecklistsAsync(ExpansionRecord trip,string phase,string stamp,decimal km,CancellationToken ct)
    {
        var all=await LinkedFleetRowsAsync("checklists",trip.Id.ToString(),ct);
        foreach(var template in await FleetRowsAsync("tipos-checklist",Guid.Empty,ct))
        {
            var spec=Read(template);
            if (spec["tipo"]!=phase) continue;
            var last=all.Where(r=>r.State=="Concluído").OrderByDescending(r=>r.Changed).Select(Read)
                .FirstOrDefault(c=>c["modelo"]==template.Id.ToString());
            if (last is null && Value(spec,"obrigatorio")!="true") continue;
            Need(last!=null && last["resultado"]=="Aprovado" && Number(last,"km")==km && !Earlier(stamp,FleetTime(last)),
                "Confira a aprovação, horário e KM do checklist "+template.Name+".");
        }
    }

    private void SetFleetState(ExpansionRecord item,Dictionary<string,string> data,string state,string reason)
    {
        item.State=state;
        if (item.Kind=="frota") data["status"]=state;
        directory.Write(item,data,true);
        directory.RecordLinkedEvent(item,reason);
    }

    private static void SetOdometer(Dictionary<string,string> spec,string stamp,decimal km)
    {
        Need(km>=Number(spec,"km"),"O odômetro não pode ser inferior à última leitura do veículo.");
        Need(!Earlier(stamp,Value(spec,"marco")),"A leitura é anterior ao último movimento do veículo.");
        spec["km"]=Format(km);
        spec["marco"]=stamp;
    }

    private async Task MoveTripAsync(ExpansionRecord trip,Dictionary<string,string> data,Dictionary<string,string> fields,
        bool returning,CancellationToken ct)
    {
        var vehicle=await RefAsync("frota",data,"veiculo",ct);
        var spec=Read(vehicle);
        var stamp=returning?FleetTime(fields,"retorno","horaRetorno"):FleetTime(fields,"saida","horaSaida");
        var km=Number(fields,returning?"kmRetorno":"kmSaida");
        if (returning)
        {
            Need(vehicle.State=="Em viagem" && Value(spec,"viagemAtual")==trip.Id.ToString(),"Confira o veículo em viagem.");
            Need(Earlier(FleetTime(data,"saida","horaSaida"),stamp),"O retorno precisa ser posterior à saída.");
        }
        else
        {
            Need(vehicle.State=="Disponível","Veículo indisponível para saída.");
            await CheckScheduleAsync(trip,data,ct);
            Need(!Earlier(stamp,FleetTime(data)) && Earlier(stamp,FleetTime(data,"fim","ate")),"Saída fora do horário programado.");
            await CheckRouteDriverAsync(data["condutor"],ct);
            var others=await LinkedFleetRowsAsync("viagens",data["condutor"],ct);
            Need(!others.Any(r=>r.State=="Em viagem"),"O motorista já está em viagem.");
        }
        await RequireChecklistsAsync(trip,returning?"Retorno":"Saída",stamp,km,ct);
        SetOdometer(spec,stamp,km);
        if (data.ContainsKey("reserva"))
        {
            var booking=await RefAsync("reservas-frota",data,"reserva",ct);
            SetFleetState(booking,Read(booking),returning?"Concluída":"Em uso",returning?"Retorno":"Saída");
        }
        if (returning)
        {
            spec.Remove("viagemAtual");
            var distance=km-Number(data,"kmSaida");
            data["distancia"]=Format(distance);
            data["receita"]=Format(FleetRound(distance*Number(data,"tarifa")));
        }
        else spec["viagemAtual"]=trip.Id.ToString();
        SetFleetState(vehicle,spec,returning?"Disponível":"Em viagem",returning?"Retorno de viagem":"Saída para viagem");
        trip.State=returning?"Concluída":"Em viagem";
    }

    private static decimal FleetRound(decimal amount) => Math.Round(amount,2,MidpointRounding.AwayFromZero);

    private async Task PriceFuelAsync(Dictionary<string,string> data,CancellationToken ct)
    {
        var station=Read(await RefAsync("postos",data,"posto",ct));
        var gross=FleetRound(Number(data,"litros")*Number(data,"preco"));
        var reduction=FleetRound(gross*Number(station,"percentual")/100);
        var net=gross-reduction-Number(data,"desconto");
        Need(net>=0,"Os descontos excedem o valor do abastecimento.");
        data["convenio"]=Format(reduction);
        data["valor"]=Format(net);
    }

    private async Task FuelCycleAsync(Dictionary<string,string> data,Dictionary<string,string> spec,CancellationToken ct)
    {
        Need(Number(spec,"tanque")==0 || Number(data,"litros")<=Number(spec,"tanque"),"Os litros excedem a capacidade do tanque.");
        var past=(await LinkedFleetRowsAsync("abastecimentos",data["veiculo"],ct))
            .Where(r=>r.State=="Confirmado").Select(Read).OrderByDescending(d=>FleetTime(d),StringComparer.Ordinal).ToArray();
        Need(past.Length==0 || Earlier(FleetTime(past[0]),FleetTime(data)),"Já existe abastecimento confirmado nesse horário ou depois dele.");
        if (Value(data,"cheio")!="true") return;
        decimal fuel=Number(data,"litros");
        foreach (var prior in past)
        {
            if (Value(prior,"cheio")!="true") { fuel+=Number(prior,"litros"); continue; }
            var distance=Number(data,"km")-Number(prior,"km");
            Need(distance>0,"Confira a distância desde o último tanque completo.");
            var rate=FleetRound(distance/fuel);
            data["cicloLitros"]=Format(fuel);
            data["cicloKm"]=Format(distance);
            data["consumo"]=Format(rate);
            if (rate<Number(spec,"meta")) data["alerta"]="Abaixo da meta de "+Format(Number(spec,"meta"))+" km/L";
            break;
        }
    }

    private async Task ActFleetAsync(ExpansionRecord row,Dictionary<string,string> data,string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        switch(action)
        {
            case "cancelar-agenda":
                if(row.Kind=="viagens") await GuardTripOrderAsync(row.Id.ToString(),ct);
                if (row.Kind=="reservas-frota") await RequireFreeBookingAsync(row.Id.ToString(),ct);
                row.State="Cancelada";
                break;
            case "sair":
            case "retornar":
                await MoveTripAsync(row,data,fields,action=="retornar",ct);
                break;
            case "validar-checklist":
                await CheckChecklistAsync(data,ct);
                row.State="Concluído";
                break;
            case "ler-km":
            case "abastecer":
                var vehicle=await RefAsync("frota",data,"veiculo",ct);
                var spec=Read(vehicle);
                SetOdometer(spec,FleetTime(data),Number(data,"km"));
                if (action=="abastecer") await FuelCycleAsync(data,spec,ct);
                SetFleetState(vehicle,spec,vehicle.State,action=="abastecer"?"Abastecimento":"Leitura do odômetro");
                row.State="Confirmado";
                break;
            case "fechar-manutencao":
                var car=await RefAsync("frota",data,"veiculo",ct);
                var carSpec=Read(car);
                if (data.ContainsKey("proxima"))
                {
                    Need(Number(data,"proxima")>Number(carSpec,"km"),"A próxima revisão deve superar o odômetro atual.");
                    carSpec["revisao"]=data["proxima"];
                    SetFleetState(car,carSpec,car.State,"Agendamento de revisão");
                }
                row.State="Concluído";
                break;
            case "instalar":
                foreach (var other in (await FleetRowsAsync("pneus",row.Id,ct)).Where(r=>r.State=="Instalado").Select(Read))
                {
                    Need(!StringComparer.OrdinalIgnoreCase.Equals(data["serie"],other["serie"]),"Este pneu já está instalado.");
                    Need(other["veiculo"]!=data["veiculo"] || !StringComparer.OrdinalIgnoreCase.Equals(data["posicao"],other["posicao"]),
                        "Já há pneu instalado nesta posição.");
                }
                row.State="Instalado";
                break;
            case "remover":
                Need(!Earlier(fields["remocao"],data["data"]) && Number(fields,"kmFinal")>=Number(data,"km")
                    && Number(fields,"sulcoFinal")<=Number(data,"sulco"),"Confira a data, o KM e o sulco de remoção.");
                data["rodagem"]=Format(Number(fields,"kmFinal")-Number(data,"km"));
                row.State="Removido";
                break;
            case "lancar-frota":
                row.State="Confirmado";
                break;
            case "pagar-frota":
                Need(!Earlier(fields["liquidacao"],Value(data,"data")),"Pagamento anterior ao documento ou infração.");
                row.State="Pago";
                break;
            case "encerrar-sinistro":
                row.State="Encerrado";
                break;
            case "cumprir":
                row.State="Realizado";
                break;
            default:
                throw new InvalidData("Operação de frota indisponível.");
        }
        foreach(var item in fields) data[item.Key]=item.Value;
    }
}
