using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed partial class ExpansionWorkflow
{
    private static string NewDeliveryCode()=>Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    private async Task SaveDeliveryTrackingAsync(ExpansionRecord row,Dictionary<string,string> data,bool editing,CancellationToken ct)
    {
        row.State=data["status"];
        if(row.Kind==DeliveryTracking.Settings)
        {
            if(row.State=="Ativo") Need(!(await FleetRowsAsync(row.Kind,row.Id,ct)).Any(r=>r.State=="Ativo"),
                "A filial já tem uma configuração ativa de entregas.");
            RouteCoordinates.Normalize(data,false);
            if(data.TryGetValue("cep",out var postal))
            {
                var digits=string.Concat(postal.Where(char.IsAsciiDigit));
                Need(digits.Length==8 && postal.All(c=>char.IsAsciiDigit(c)||c=='-'),"Confira o CEP da base.");
                data["cep"]=digits[..5]+"-"+digits[5..];
            }
            if(Value(data,"resumo")=="true" || data.ContainsKey("whatsapp"))
            {
                var phone=Value(data,"whatsapp");
                var digits=string.Concat(phone.Where(char.IsAsciiDigit));
                Need(digits.Length is >=10 and <=15 && !digits.StartsWith('0') && phone.All(c=>char.IsAsciiDigit(c)||"+ ()-".Contains(c)),
                    "Informe o WhatsApp da empresa com DDI para o resumo semanal.");
                data["whatsapp"]=digits;
            }
            foreach(var key in new[]{"textoSaida","textoProximo","textoInsucesso"})
            {
                var text=Value(data,key);
                var plain=text.Replace("{nome}","").Replace("{pedido}","").Replace("{previsao}","");
                Need(text.Length<=600 && !plain.Contains('{') && !plain.Contains('}'),
                    "Use até 600 caracteres e somente {nome}, {pedido} e {previsao} nos avisos.");
            }
            if(editing)await DeliveryTracking.CancelPendingAsync(directory.Db,row,data,ct);
            return;
        }
        var driver=row.Kind==DeliveryTracking.Driver;
        var keyField=driver?"condutor":"veiculo";
        var subject=await RefAsync(driver?"motoristas":"frota",data,keyField,ct);
        Need(!editing || Read(row)[keyField]==data[keyField],"Revogue o acesso e cadastre outro para trocar o vínculo.");
        if(row.State!="Ativo")return;
        var now=DateTimeOffset.UtcNow;
        Need(DeliveryTracking.ValidDate(data,now),"O acesso deve ser válido pelo menos até hoje.");
        if(driver)Need(subject.State=="Ativo" && DeliveryTracking.ValidDate(Read(subject),now),"Confira o motorista e a validade da CNH.");
        Need(!(await FleetRowsAsync(row.Kind,row.Id,ct)).Any(r=>r.State=="Ativo" &&
            Read(r)[keyField]==data[keyField] && DeliveryTracking.ValidDate(Read(r),now)),
            "Já há uma credencial válida para este cadastro. Substitua a credencial atual ou revogue o acesso.");
        data["acessoRota"]=NewDeliveryCode();
    }

    private async Task CheckRouteDriverAsync(string id,CancellationToken ct)
    {
        Need(!(await LinkedFleetRowsAsync(DeliveryTracking.Route,id,ct))
            .Any(r=>r.State!="Encerrada" && Read(r)["condutor"]==id),
            "Encerre a rota de entrega atual do motorista antes de continuar.");
    }

    private async Task CheckDeliveryAsync(Dictionary<string,string> fields,CancellationToken ct)
    {
        RouteCoordinates.Normalize(fields,false);
        if(!fields.ContainsKey("condutor"))
        {
            Need(!fields.ContainsKey("latitude") && !fields.ContainsKey("destinatario") && Value(fields,"avisos")!="true",
                "Selecione o motorista para usar o rastreamento ou os avisos.");
            return;
        }
        directory.Resolve(DeliveryTracking.Route);
        var driver=await RefAsync("motoristas",fields,"condutor",ct);
        var day=Value(fields,"previsao");
        Need(driver.State=="Ativo" && DeliveryTracking.ValidDate(Read(driver),DateTimeOffset.UtcNow) &&
            (day=="" || !Earlier(Read(driver)["validade"],day)),"Confira o motorista e a validade da CNH até a entrega.");
        await CheckRouteDriverAsync(fields["condutor"],ct);
        Need(!(await LinkedFleetRowsAsync("viagens",fields["condutor"],ct)).Any(x=>x.State=="Em viagem"),
            "O motorista está em outra viagem.");
        await CheckVehicleDispatchAsync(driver,ct);
        Need(Value(fields,"avisos")!="true" || Value(fields,"destinatario").Length is >=1 and <=100,
            "Informe o nome do destinatário dos avisos com até 100 caracteres.");
    }

    private async Task OpenRouteAsync(ExpansionRecord shipment,Dictionary<string,string> fields,CancellationToken ct)
    {
        if(!fields.ContainsKey("condutor"))return;
        var now=DateTimeOffset.UtcNow;
        var data=new Dictionary<string,string>{
            ["nome"]=shipment.Name,["entrega"]=shipment.Id.ToString(),["condutor"]=fields["condutor"],
            ["veiculo"]=fields["veiculo"],["destino"]=fields["destino"],["data"]=fields.GetValueOrDefault("previsao",DeliveryTracking.Day(now)),
            ["saidaEm"]=DeliveryTracking.Stamp(now),["inicioGps"]=now.ToString("O"),["tentativas"]="0"
        };
        if(fields.ContainsKey("latitude")){data["latitude"]=fields["latitude"];data["longitude"]=fields["longitude"];}
        if(Value(fields,"avisos")=="true")
        {
            data["acessoRota"]=NewDeliveryCode();
            data["destinatario"]=fields["destinatario"];
        }
        var route=Add(DeliveryTracking.Route,shipment.Name,"Em rota",data);
        var delivery=Read(shipment);
        delivery["roteiro"]=route.Id.ToString();
        delivery.Remove("destinatario");
        directory.Write(shipment,delivery);
        await DeliveryTracking.NotifyAsync(directory.Db,route,data,"saida",now,ct);
    }

    private async Task CloseShipmentRouteAsync(ExpansionRecord shipment,Dictionary<string,string> delivery,ExpansionRecord vehicle,CancellationToken ct)
    {
        if(!delivery.ContainsKey("roteiro"))
        {
            SetFleetState(vehicle,Read(vehicle),"Disponível","Entrega confirmada");
            return;
        }
        var route=await RefAsync(DeliveryTracking.Route,delivery,"roteiro",ct);
        var data=Read(route);
        Need(route.State=="Em rota" && data["entrega"]==shipment.Id.ToString() && data["veiculo"]==vehicle.Id.ToString(),
            "Retome a rota antes de confirmar a entrega.");
        var config=await DeliveryTracking.SettingsAsync(directory.Db,route,ct);
        var now=DateTimeOffset.UtcNow;
        if(config!=null && Value(Read(config),"automatico")=="true")
        {
            SetFleetState(vehicle,Read(vehicle),"Disponível","Fim da rota");
            route.State="Encerrada";
            data["encerradaEm"]=DeliveryTracking.Stamp(now);
        }
        else route.State="Aguardando encerramento";
        data["entregueEm"]=now.ToString("O");
        await DeliveryTracking.NotifyAsync(directory.Db,route,data,"avaliar",now,ct);
        directory.Write(route,data,true);
        directory.RecordLinkedEvent(route,"Entrega confirmada");
    }

    private async Task ActDeliveryTrackingAsync(ExpansionRecord row,Dictionary<string,string> data,string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        var now=DateTimeOffset.UtcNow;
        switch(action)
        {
            case "substituir-acesso":
                Need(DeliveryTracking.ValidDate(data,now),"Edite a validade antes de substituir a credencial.");
                data["acessoRota"]=NewDeliveryCode();
                break;
            case "revogar-acesso":
                row.State=data["status"]="Inativo";
                data["motivo"]=fields["motivo"];
                data.Remove("acessoRota");
                DeliveryTracking.ClearPosition(data);
                break;
            case "pausar-avisos":
                foreach(var key in DeliveryTracking.CustomerEvents)data[key]="false";
                await DeliveryTracking.CancelPendingAsync(directory.Db,row,data,ct);
                break;
            case "revogar-avisos":
                Need(data.Remove("acessoRota"),"Não existe acesso do cliente para esta rota.");
                await DeliveryTracking.CancelPendingAsync(directory.Db,row,data,ct);
                break;
            case "falha-entrega":
                data["tentativas"]=Format(Number(data,"tentativas")+1);
                data["motivo"]=fields["motivo"];
                row.State="Reagendar";
                await DeliveryTracking.NotifyAsync(directory.Db,row,data,"insucesso",now,ct);
                break;
            case "retomar-entrega":
                Need(!Earlier(fields["data"],DeliveryTracking.Day(now)),"Escolha a data de hoje ou uma data futura.");
                var person=await RefAsync("motoristas",data,"condutor",ct);
                Need(person.State=="Ativo" && !Earlier(Read(person)["validade"],fields["data"]),"Confira a validade da CNH do motorista.");
                data["data"]=fields["data"];
                data["inicioGps"]=now.ToString("O");
                data.Remove("avisoPerto");
                row.State="Em rota";
                await DeliveryTracking.NotifyAsync(directory.Db,row,data,"saida",now,ct);
                break;
            case "encerrar-rota":
                var vehicle=await RefAsync("frota",data,"veiculo",ct);
                Need(vehicle.State=="Em rota" && (await RefAsync("entregas",data,"entrega",ct)).State=="Entregue",
                    "Confira o veículo e a confirmação do romaneio.");
                SetFleetState(vehicle,Read(vehicle),"Disponível","Fim da rota");
                row.State="Encerrada";
                data["encerradaEm"]=DeliveryTracking.Stamp(now);
                break;
        }
    }
}
