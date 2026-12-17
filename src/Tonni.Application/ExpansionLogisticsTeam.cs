using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record TeamSettlementLine(Guid Id,string Kind,int Version,string Name,string Date,decimal Amount)
{
    public static TeamSettlementLine[] Read(IReadOnlyDictionary<string,string> data) =>
        data.TryGetValue("itensAcerto",out var json)?JsonSerializer.Deserialize<TeamSettlementLine[]>(json)??[]:[];
}

internal sealed partial class ExpansionWorkflow
{
    private static bool SameTeamCode(string a,string b)=>string.Equals(a.Trim(),b.Trim(),StringComparison.OrdinalIgnoreCase);
    private static bool InTeamPeriod(Dictionary<string,string> period,string day)=>
        !Earlier(day,period["inicio"]) && !Earlier(period["fim"],day);

    private async Task CheckOpenSettlementAsync(string person,string start,string end,CancellationToken ct)
    {
        var current=await LinkedFleetRowsAsync("acertos-equipe",person,ct);
        Need(!current.Where(r=>r.State is "Fechado" or "Pago").Select(Read).Any(f=>f["colaborador"]==person
            && !Earlier(end,f["inicio"]) && !Earlier(f["fim"],start)),
            "Há um acerto fechado para este colaborador no período. Confira o extrato antes de continuar.");
    }

    private async Task SaveTeamAsync(ExpansionRecord row,Dictionary<string,string> data,CancellationToken ct)
    {
        var kind=row.Kind;
        if(kind=="acertos-equipe")
        {
            await PrepareSettlementAsync(data,ct);
            return;
        }
        if(kind=="comissoes-frota")
        {
            await PriceCommissionAsync(data,ct);
            await EnsureUniqueCommissionAsync(row.Id,data,ct);
            return;
        }
        var others=await FleetRowsAsync(kind,row.Id,ct);
        switch(kind)
        {
            case "colaboradores-frota":
                Need(!others.Any(r=>SameTeamCode(Read(r)["codigo"],data["codigo"])),"Já existe um colaborador com esta matrícula.");
                Need(!data.ContainsKey("condutor") || !others.Any(r=>Value(Read(r),"condutor")==data["condutor"]),
                    "Este motorista já está vinculado a outro colaborador.");
                Need(!data.ContainsKey("nascimento") || Earlier(data["nascimento"],data["admissao"]),"Confira nascimento e ingresso.");
                if(data.TryGetValue("documento",out var document))
                {
                    var digits=string.Concat(document.Where(char.IsAsciiDigit));
                    Need(digits.Length is 11 or 14 && !others.Any(r=>Value(Read(r),"documento")==digits),
                        "Confira os dígitos do CPF ou CNPJ e se ele já está cadastrado.");
                    data["documento"]=digits;
                }
                row.State=data["status"];
                break;
            case "avaliacoes-equipe":
                var person=await RefAsync("colaboradores-frota",data,"colaborador",ct);
                Need(!Earlier(Today(),data["data"]) && !Earlier(data["data"],Read(person)["admissao"]),
                    "Informe a avaliação entre o ingresso e hoje.");
                if(data.TryGetValue("entrega",out var delivery))
                {
                    var source=Read(await RefAsync("entregas",data,"entrega",ct));
                    Need(!Earlier(data["data"],Value(source,"entregueEm")),"A avaliação deve ser posterior à entrega ou do mesmo dia.");
                    Need(!others.Select(Read).Any(f=>f["colaborador"]==data["colaborador"] && Value(f,"entrega")==delivery),
                        "Esta entrega já foi avaliada para o colaborador.");
                }
                break;
            case "tipos-comissao":
                Need(!others.Any(r=>SameTeamCode(r.Name,row.Name)),"Já existe um tipo de comissão com este nome.");
                row.State=data["status"];
                break;
            case "regras-comissao":
                Need(data.ContainsKey("percentual")!=data.ContainsKey("fixo"),"Informe só o percentual ou o valor fixo.");
                Need(!Earlier(Value(data,"fim","9999-12-31"),data["inicio"]),"Confira a vigência da regra.");
                row.State=data["status"];
                break;
            case "vales-frota":
                await CheckAdvanceAsync(data,ct);
                Need(!others.Where(r=>r.State!="Estornado").Select(Read).Any(f=>f["colaborador"]==data["colaborador"]
                    && SameTeamCode(f["referencia"],data["referencia"])),"Já existe um vale com esta referência para o colaborador.");
                break;
            case "pagamentos-parceiros":
                Need(!others.Where(r=>r.State is not ("Cancelado" or "Estornado")).Select(Read)
                    .Any(f=>f["transportadora"]==data["transportadora"] && SameTeamCode(f["referencia"],data["referencia"])),
                    "Este parceiro já possui um pagamento com a mesma referência.");
                if(data.ContainsKey("viagem"))
                {
                    var trip=await RefAsync("viagens",data,"viagem",ct);
                    Need(trip.State!="Cancelada","Selecione uma viagem válida.");
                    if(Read(trip).TryGetValue("veiculo",out var car)) data["veiculo"]=car;
                }
                break;
            default: throw new MissingRecord();
        }
    }

    private async Task CheckAdvanceAsync(Dictionary<string,string> data,CancellationToken ct)
    {
        var worker=await RefAsync("colaboradores-frota",data,"colaborador",ct);
        Need(worker.State=="Ativo" && !Earlier(data["data"],Read(worker)["admissao"]),
            "Selecione um colaborador ativo e confira a data de ingresso.");
        await CheckOpenSettlementAsync(data["colaborador"],data["data"],data["data"],ct);
    }

    internal async Task PriceCommissionAsync(Dictionary<string,string> data,CancellationToken ct)
    {
        var person=await RefAsync("colaboradores-frota",data,"colaborador",ct);
        var worker=Read(person);
        var rule=await RefAsync("regras-comissao",data,"regra",ct);
        var rate=Read(rule);
        var type=await RefAsync("tipos-comissao",rate,"tipoComissao",ct);
        Need(person.State=="Ativo" && rule.State=="Ativo" && type.State=="Ativo",
            "A comissão exige colaborador, tipo e regra ativos.");
        Need(!rate.ContainsKey("papel") || rate["papel"]==worker["papel"],"A regra não contempla o papel do colaborador.");
        var origin=rate["origem"];
        string date;
        decimal basis;
        if(origin=="Avulsa")
        {
            Need(!data.ContainsKey("fatura") && data.ContainsKey("dataAvulsa") && data.ContainsKey("referencia"),
                "Na comissão avulsa, informe a data e a referência, sem selecionar fatura.");
            date=data["dataAvulsa"];
            basis=Number(data,"baseAvulsa");
        }
        else
        {
            Need(data.ContainsKey("fatura") && !data.ContainsKey("baseAvulsa") && !data.ContainsKey("dataAvulsa"),
                "Escolha uma fatura emitida e deixe vazios os campos avulsos.");
            var bill=await RefAsync("faturas-transporte",data,"fatura",ct);
            Need(bill.State is "Em aberto" or "Parcial" or "Quitada","A fatura não está emitida.");
            var document=Read(bill);
            if(origin=="Emissão")
            {
                Need(!data.ContainsKey("referencia"),"Na emissão, deixe a referência de recebimento vazia.");
                date=document["emissao"];
                basis=Number(document,"valor");
            }
            else
            {
                var payment=TransportPayment.Read(document).SingleOrDefault(p=>p.Reversal==null && SameTeamCode(p.Reference,Value(data,"referencia")))
                    ?? throw new InvalidData("Informe a referência de um recebimento ativo desta fatura.");
                date=payment.Date;
                basis=payment.Amount;
                data["referencia"]=payment.Reference;
            }
        }
        Need(!Earlier(date,worker["admissao"]) && !Earlier(date,rate["inicio"]) && !Earlier(Value(rate,"fim","9999-12-31"),date),
            "A data de origem deve respeitar o ingresso e a vigência da regra.");
        Need(!Earlier(Today(),date),"A data da comissão não pode ser futura.");
        await CheckOpenSettlementAsync(data["colaborador"],date,date,ct);
        var percent=Number(rate,"percentual");
        var value=percent>0?FleetRound(basis*percent/100m):Number(rate,"fixo");
        Need(value is >0 and <=999_999_999_999m,"Confira a base de cálculo e o valor da comissão.");
        data["tipoComissao"]=type.Id.ToString();
        data["tipoNome"]=type.Name;
        data["pessoa"]=person.Name;
        data["papel"]=worker["papel"];
        data["origem"]=origin;
        data["data"]=date;
        data["base"]=Format(basis);
        data["valor"]=Format(value);
        var br=CultureInfo.GetCultureInfo("pt-BR");
        data["calculo"]=percent>0?percent.ToString("0.##",br)+"% da base":value.ToString("C2",br)+" por lançamento";
        data["versaoRegra"]=rule.Version.ToString(CultureInfo.InvariantCulture);
    }

    private async Task EnsureUniqueCommissionAsync(Guid id,Dictionary<string,string> data,CancellationToken ct)
    {
        var rows=await LinkedFleetRowsAsync("comissoes-frota",data["colaborador"],ct);
        foreach(var other in rows.Where(r=>r.Id!=id && r.State is not ("Estornada" or "Cancelada")).Select(Read))
        {
            if(other["colaborador"]!=data["colaborador"] || other["tipoComissao"]!=data["tipoComissao"]
                || Value(other,"fatura")!=Value(data,"fatura")) continue;
            Need(other["origem"]==data["origem"] && !SameTeamCode(Value(other,"referencia"),Value(data,"referencia")),
                "O colaborador já possui comissão deste tipo para a origem informada. Não combine emissão e recebimento da mesma fatura.");
        }
    }

    private async Task GuardCommissionSourceAsync(Guid invoice,string? reference,CancellationToken ct)
    {
        var records=await LinkedFleetRowsAsync("comissoes-frota",invoice.ToString(),ct);
        Need(!records.Where(r=>r.State is not ("Estornada" or "Cancelada")).Select(Read)
            .Any(d=>Value(d,"fatura")==invoice.ToString() && (reference==null ||
                d["origem"]=="Recebimento" && SameTeamCode(Value(d,"referencia"),reference))),
            "Há comissão vinculada. Cancele ou estorne a comissão antes de desfazer a origem.");
    }
}
