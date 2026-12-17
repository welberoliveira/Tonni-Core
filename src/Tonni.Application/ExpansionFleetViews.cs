using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record FleetFilter(string? Vehicle=null,string? Start=null,string? End=null,string? Type=null,
    string? Search=null,bool Alerts=false);
public sealed record FleetLine(string Kind,Guid Id,string Name,string Vehicle,string Date,string Type,string Status,
    string Info,decimal Income=0,decimal Cost=0,decimal Liters=0,decimal Km=0,decimal CycleLiters=0,bool Alert=false,
    Guid? VehicleId=null);
public sealed record FleetView(string Key,FleetFilter Filter,ExpansionOption[] Vehicles,string[] Types,
    List<FleetLine> Lines,Dictionary<string,string> Totals,bool Finance);

public static class ExpansionFleetViews
{
    public static bool Supports(string key) => key is "historico-frota" or "consumo-frota" or "resultado-frota" or "vencimentos-frota";
    private static readonly CultureInfo Br=CultureInfo.GetCultureInfo("pt-BR");
    private static string Unit(decimal n,string suffix) => n.ToString("N2",Br)+" "+suffix;
    private static string Money(decimal n) => n.ToString("C2",Br);
    private static string Val(Dictionary<string,string> f,string key) => f.GetValueOrDefault(key)??"";
    private static decimal Num(Dictionary<string,string> f,string key) =>
        decimal.TryParse(Val(f,key),NumberStyles.Number,CultureInfo.InvariantCulture,out var n)?n:0;

    public static async Task<FleetView> ReadAsync(ExpansionDirectory directory,string key,FleetFilter filter,CancellationToken ct)
    {
        if (directory.Slug!="logistica" || !Supports(key)) throw new MissingRecord();
        directory.Resolve(key);
        var finance=directory.Access.Unit.Can(Permission.Finance);
        var admin=directory.Access.Unit.Administrator;
        var units=await FleetUnits.LoadAsync(directory,ct);
        var date=DateOnly.FromDateTime(DateTime.Today);
        var today=date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        if (filter.Search?.Length>120 || filter.Type?.Length>80) throw new InvalidData("Reduza o texto do filtro.");
        foreach(var day in new[]{filter.Start,filter.End})
            if (!string.IsNullOrEmpty(day) && !DateOnly.TryParseExact(day,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _))
                throw new InvalidData("Informe um período válido.");
        if (!string.IsNullOrEmpty(filter.End) && string.CompareOrdinal(filter.Start,filter.End)>0)
            throw new InvalidData("A data inicial deve anteceder ou coincidir com a data final.");
        var cars=(await directory.Scope("frota").AsNoTracking().Where(r=>!r.Archived).OrderBy(r=>r.Name).ToListAsync(ct))
            .ToDictionary(r=>r.Id.ToString());
        var vehicles=cars.Select(p=>new ExpansionOption(p.Key,p.Value.Name+" · "+Val(ExpansionDirectory.Read(p.Value),"placa"))).ToArray();
        if (!string.IsNullOrWhiteSpace(filter.Vehicle) && !cars.ContainsKey(filter.Vehicle)) throw new MissingRecord();
        var result=new List<FleetLine>();
        var types=new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var due=key=="vencimentos-frota";
        var ledger=key=="resultado-frota";
        var fuel=key=="consumo-frota";
        var kinds = fuel ? new[]{"abastecimentos"} :
            due ? ["frota","motoristas","seguros","multas","documentos-frota","lembretes-frota"] :
            new[]{"reservas-frota","viagens","leituras","checklists","abastecimentos","caixa-frota","pneus","seguros",
                "multas","documentos-frota","sinistros","manutencoes","lembretes-frota","entregas",
                "vales-frota","acertos-equipe","pagamentos-parceiros"};
        foreach(var kind in kinds)
        {
            if(ExpansionResource.TeamResource(kind) && (!ledger || !finance || !directory.Access.Unit.Can(Permission.Clients))) continue;
            if (kind=="caixa-frota" && !finance || kind=="motoristas" && !admin) continue;
            var rows=kind=="frota"?cars.Values.ToList():
                await directory.Scope(kind).AsNoTracking().Where(r=>!r.Archived).ToListAsync(ct);
            foreach(var row in rows)
            {
                var f=ExpansionDirectory.Read(row);
                var id=kind=="frota"?row.Id.ToString():Val(f,"veiculo");
                if (!string.IsNullOrEmpty(filter.Vehicle) && id!=filter.Vehicle) continue;
                var car=cars.GetValueOrDefault(id);
                var spec=car is null?new Dictionary<string,string>():ExpansionDirectory.Read(car);
                var vehicle=car?.Name??"Sem veículo";
                var state=row.State;
                var type=kind switch {
                    "frota"=>"Revisão", "motoristas"=>"CNH", "reservas-frota"=>"Reserva","viagens"=>"Viagem",
                    "leituras"=>"Leitura","checklists"=>"Checklist","abastecimentos"=>"Abastecimento",
                    "caixa-frota"=>Val(f,"tipo"),"pneus"=>"Pneu","seguros"=>"Seguro","multas"=>"Multa",
                    "documentos-frota"=>"Documento","sinistros"=>"Sinistro","manutencoes"=>"Manutenção",
                    "lembretes-frota"=>"Lembrete","entregas"=>"Romaneio",_=>kind
                };
                void Add(FleetLine line)
                {
                    types.Add(line.Type);
                    if (filter.Alerts && !line.Alert || !string.IsNullOrEmpty(filter.Type) && line.Type!=filter.Type) return;
                    if (!string.IsNullOrEmpty(filter.Start) && string.CompareOrdinal(line.Date,filter.Start)<0 ||
                        !string.IsNullOrEmpty(filter.End) && (line.Date.Length==0 || string.CompareOrdinal(line.Date,filter.End)>0)) return;
                    if (!string.IsNullOrWhiteSpace(filter.Search) && !(line.Name+" "+line.Vehicle+" "+line.Info+" "+line.Status)
                        .Contains(filter.Search.Trim(),StringComparison.OrdinalIgnoreCase)) return;
                    result.Add(line with {VehicleId=car?.Id});
                }
                if(ExpansionResource.TeamResource(kind))
                {
                    // A saída do vale já foi registrada. Na baixa do acerto só entra a diferença.
                    var advance=kind=="vales-frota";
                    if(advance?state is not ("Liberado" or "Acertado" or "Estornado"):state is not ("Pago" or "Estornado")) continue;
                    var amount=Num(f,"valor");
                    if(amount==0) continue;
                    var category=advance?"Adiantamento":kind=="acertos-equipe"?"Acerto de equipe":"Pagamento a parceiro";
                    Add(new(kind,row.Id,row.Name,vehicle,Val(f,advance?"data":"pagamento"),category,state,Val(f,"referencia"),Cost:amount));
                    if(state=="Estornado")
                        Add(new(kind,row.Id,row.Name,vehicle,Val(f,"estornadoEm"),"Estorno · "+category,state,Val(f,"motivo"),Cost:-amount));
                    continue;
                }
                if (due)
                {
                    if (state is "Pago" or "Realizado" or "Inativo") continue;
                    void Reminder(string label,string day,decimal km=0)
                    {
                        if (day=="" && km==0) return;
                        var remaining=km-Num(spec,"km");
                        var reached=km>0 && remaining<=0;
                        var late=day!="" && string.CompareOrdinal(day,today)<0;
                        var near=day!="" && string.CompareOrdinal(day,date.AddDays(units.Days).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture))<=0;
                        var close=km>0 && !reached && remaining<=units.Distance;
                        var status=late?"Vencido":reached?"KM atingido":day==today?"Vence hoje":near?$"Em até {units.Days} dias":close?"KM próximo":"Programado";
                        var note=km==0?"—":remaining<=0?"Revisar em "+km.ToString("N0",Br)+" km":"Restam "+remaining.ToString("N0",Br)+" km";
                        Add(new(kind,row.Id,row.Name,vehicle,day,label,status,note,Alert:reached || near || close));
                    }
                    if (kind=="motoristas") { Reminder("CNH",Val(f,"validade")); Reminder("Exame",Val(f,"exame")); }
                    else if (kind=="frota") Reminder(type,"",Num(f,"revisao"));
                    else
                    {
                        Reminder(type,Val(f,"vencimento"),kind=="lembretes-frota"?Num(f,"km"):0);
                        if (kind=="multas" && !f.ContainsKey("indicacao")) Reminder("Indicação",Val(f,"prazo"));
                    }
                    continue;
                }
                if (fuel && state!="Confirmado") continue;
                var when=Val(f,"data");
                var info=Val(f,"destino");
                decimal cost=0,income=0;
                if (f.ContainsKey("km")) info=Num(f,"km").ToString("N0",Br)+" km";
                switch(kind,state)
                {
                    case ("abastecimentos","Confirmado"):
                        cost=Num(f,"valor");
                        info=units.Volume(Num(f,"litros"))+" · "+info+" · "+(f.ContainsKey("consumo")?units.Efficiency(Num(f,"consumo")):
                            Val(f,"cheio")=="true"?"Primeiro tanque completo":"Parcial");
                        if (f.ContainsKey("alerta")) info+=" · "+f["alerta"];
                        break;
                    case ("caixa-frota","Confirmado"):
                        if (type=="Receita") income=Num(f,"liquido"); else cost=Num(f,"liquido");
                        break;
                    case ("viagens","Concluída"):
                        when=Val(f,"retorno");
                        cost=Num(f,"custo"); income=Num(f,"receita");
                        info+=" · "+Unit(Num(f,"distancia"),"km");
                        break;
                    case ("pneus","Instalado" or "Removido"):
                    case ("seguros",_):
                    case ("manutencoes","Concluído"):
                        cost=Num(f,"valor"); break;
                    case ("documentos-frota" or "multas","Pago"):
                        when=Val(f,"liquidacao"); cost=Num(f,"liquido"); break;
                    case ("sinistros","Encerrado"):
                        cost=Num(f,"franquia"); income=Num(f,"indenizacao"); break;
                    case ("checklists",_):
                        info+=" · "+Val(f,"resultado"); break;
                    case ("lembretes-frota",_):
                        when=Val(f,"vencimento"); break;
                }
                if (ledger && income==0 && cost==0) continue;
                if (when=="" && kind=="entregas") when=Val(f,"entregueEm")!="" ? f["entregueEm"] :
                    Val(f,"expedidoEm")!="" ? f["expedidoEm"] : row.Changed.ToLocalTime().ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
                Add(new(kind,row.Id,row.Name,vehicle,when,type,state,info,finance?income:0,finance?cost:0,
                    Num(f,"litros"),Num(f,"cicloKm"),Num(f,"cicloLitros"),f.ContainsKey("alerta")));
            }
        }
        var lines=(due?result.OrderByDescending(r=>r.Alert).ThenBy(r=>r.Date):result.OrderByDescending(r=>r.Date))
            .ThenBy(r=>r.Vehicle).ThenBy(r=>r.Name).ToList();
        var totals=new Dictionary<string,string>();
        if (fuel)
        {
            totals["Abastecido"]=units.Volume(lines.Sum(r=>r.Liters));
            var cycle=lines.Sum(r=>r.CycleLiters);
            totals["Média dos ciclos"]=cycle>0?units.Efficiency(lines.Sum(r=>r.Km)/cycle):"Sem ciclo completo";
            totals["Abaixo da meta"]=lines.Count(r=>r.Alert).ToString();
            if (finance) totals["Custo total"]=Money(lines.Sum(r=>r.Cost));
        }
        else if (ledger)
        {
            totals["Receitas"]=Money(lines.Sum(r=>r.Income));
            totals["Custos"]=Money(lines.Sum(r=>r.Cost));
            totals["Resultado"]=Money(lines.Sum(r=>r.Income-r.Cost));
        }
        else if (due)
        {
            totals["Vencidos"]=lines.Count(r=>r.Status=="Vencido").ToString();
            totals[$"Vencem em até {units.Days} dias"]=lines.Count(r=>r.Status=="Vence hoje" || r.Status==$"Em até {units.Days} dias").ToString();
            if(units.Distance>0)totals["KM próximo"]=lines.Count(r=>r.Status=="KM próximo").ToString();
            totals["KM atingido"]=lines.Count(r=>r.Status=="KM atingido").ToString();
        }
        else
        {
            totals["Registros"]=lines.Count.ToString();
            totals["Viagens concluídas"]=lines.Count(r=>r.Kind=="viagens" && r.Status=="Concluída").ToString();
            totals["Abastecimentos confirmados"]=lines.Count(r=>r.Kind=="abastecimentos" && r.Status=="Confirmado").ToString();
        }
        return new(key,filter,vehicles,types.ToArray(),lines,totals,finance);
    }
}
