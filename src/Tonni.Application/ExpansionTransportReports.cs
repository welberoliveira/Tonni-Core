using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record TransportRow(string[] Cells,string? Link=null);
public sealed record TransportSection(string Title,string[] Columns,TransportRow[] Rows);
public sealed record TransportReport(string Month,string Search,string Status,bool Billing,bool Finance,bool Clients,
    Dictionary<string,string> Totals,List<TransportSection> Sections);

public static class ExpansionTransportReports
{
    private static readonly CultureInfo Br=CultureInfo.GetCultureInfo("pt-BR");
    private static string Money(decimal amount)=>amount.ToString("C2",Br);
    private static string Km(decimal amount)=>amount.ToString("N2",Br)+" km";
    private static string Day(string day)=>DateOnly.TryParseExact(day,"yyyy-MM-dd",out var d)?d.ToString("dd/MM/yyyy",Br):"—";
    private sealed record Item(ExpansionRecord Row, Dictionary<string,string> Data)
    {
        public string this[string key]=>Data.GetValueOrDefault(key)??"";
        public string Link=>Row.Kind+"/"+Row.Id;
        public decimal Num(string key)=>decimal.TryParse(this[key],NumberStyles.Number,CultureInfo.InvariantCulture,out var n)?n:0;
    }

    public static async Task<TransportReport> ReadAsync(ExpansionDirectory d,string key,string? month,string? search,
        string? status,CancellationToken ct)
    {
        if(d.Slug!="logistica" || key is not ("painel-transporte" or "conciliacao-armazenagem")) throw new MissingRecord();
        d.Resolve(key);
        var billing=key=="conciliacao-armazenagem";
        var finance=d.Access.Unit.Can(Permission.Finance);
        var clients=d.Access.Unit.Can(Permission.Clients);
        var today=DateOnly.FromDateTime(DateTime.Today);
        if(string.IsNullOrEmpty(month)) month=today.ToString("yyyy-MM",CultureInfo.InvariantCulture);
        if(!DateOnly.TryParseExact(month+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var first)
            || first.Year<2 || search?.Length>120 || status is not (null or "" or "Rascunho" or "Aprovado" or "Faturado"))
            throw new InvalidData("Confira os filtros de competência, busca e situação.");
        var term=search?.Trim()??"";
        var result=new TransportReport(month,term,status??"",billing,finance,clients,[],[]);
        var totals=result.Totals;
        void Section(string title,string[] columns,IEnumerable<TransportRow> rows)=>result.Sections.Add(new(title,columns,rows.ToArray()));
        async Task<Item[]> Load(string kind) =>
            (await d.Scope(kind).AsNoTracking().Where(r=>!r.Archived).OrderBy(r=>r.Name).ThenBy(r=>r.Id).ToListAsync(ct))
                .Select(r=>new Item(r,ExpansionDirectory.Read(r))).ToArray();
        async Task<Dictionary<string,string>> Names(string kind)=>await d.Scope(kind).AsNoTracking().Where(r=>!r.Archived)
            .ToDictionaryAsync(r=>r.Id.ToString(),r=>r.Name,ct);

        if(billing)
        {
            var customers=await Names("depositantes");
            var warehouses=await Names("armazens");
            var bills=await Names("faturas-transporte");
            var orders=(await Load("ordens-oficina")).Concat(await Load("ordens-transporte"))
                .Where(s=>s["pagamento"]=="Fatura mensal" && s.Row.State is "Entregue" or "Faturado");
            var sources=(await Load("cotacoes")).Concat(await Load("faturamento")).Concat(orders).Where(s=>s["competencia"]==month);
            // A conciliação usa a situação da cobrança, sem substituir a situação operacional na ordem.
            static string ChargeState(Item item)=>item.Row.State=="Entregue"?"Aprovado":item.Row.State;
            string Customer(Item s)=>customers.GetValueOrDefault(s["depositante"])??"Sem cliente";
            string Place(Item s)=>s.Row.Kind switch{
                "ordens-oficina"=>"Oficina · "+s["comanda"],
                "ordens-transporte"=>"OS "+s["comanda"]+" · "+s["origem"]+" → "+s["destino"],
                "cotacoes"=>s["origem"]+" → "+s["destino"],
                _=>warehouses.GetValueOrDefault(s["armazem"])??"—"
            };
            var items=sources.Where(s=>(string.IsNullOrEmpty(status) || status==ChargeState(s)) &&
                (Customer(s)+" "+Place(s)+" "+s.Row.Name).Contains(term,StringComparison.OrdinalIgnoreCase)).ToArray();
            foreach(var state in new[]{"Rascunho","Aprovado","Faturado"})
                totals[state]=Money(items.Where(s=>ChargeState(s)==state).Sum(s=>s.Num("valor")));
            totals["Lançamentos"]=items.Length.ToString();
            Section("Serviços na competência",["Serviço","Cliente","Armazém ou trecho","Referência","Situação","Valor","Fatura"],
                items.Select(s=>new TransportRow([s.Row.Name,Customer(s),Place(s),Day(s["data"]),ChargeState(s),Money(s.Num("valor")),
                    bills.GetValueOrDefault(s["fatura"])??"—"],s.Link)));
            var selected=items.Where(s=>ChargeState(s)=="Aprovado").Select(s=>s["depositante"]).ToHashSet();
            var open=sources.Where(s=>ChargeState(s)=="Aprovado" && selected.Contains(s["depositante"])).GroupBy(s=>s["depositante"]);
            Section("Prontos para faturar",["Cliente","Lançamentos","Valor"],open.Select(group=>new TransportRow(
                [Customer(group.First()),group.Count().ToString(),Money(group.Sum(s=>s.Num("valor")))],
                "faturas-transporte/novo?depositante="+group.Key+"&competencia="+month)));
            return result;
        }

        var trips=await Load("viagens");
        var done=trips.Where(s=>s.Row.State=="Concluída" && s["retorno"].StartsWith(month,StringComparison.Ordinal)).ToArray();
        var cars=await Load("frota");
        var moving=cars.Where(s=>s.Row.State is "Em viagem" or "Em rota").ToArray();
        var deliveries=await Load("entregas");
        var completed=deliveries.Where(s=>s.Row.State=="Entregue" && s["entregueEm"].StartsWith(month,StringComparison.Ordinal)).ToArray();
        var timed=completed.Where(s=>s["previsao"]!="").ToArray();
        var onTime=timed.Count(s=>string.CompareOrdinal(s["entregueEm"],s["previsao"])<=0);
        var graded=completed.Where(s=>s["nota"]!="").ToArray();
        var alerts=await ExpansionFleetViews.ReadAsync(d,"vencimentos-frota",new(Alerts:true),ct);
        var map=await d.WarehouseMapAsync(null,null,null,ct);
        totals["Veículos em rota"]=$"{moving.Length} de {cars.Length}";
        totals["Entregas no prazo"]=timed.Length==0?"Sem previsão":$"{onTime} de {timed.Length} · {(decimal)onTime/timed.Length:P0}";
        totals["Alertas da frota"]=alerts.Lines.Count.ToString();
        totals["Endereços ocupados"]=$"{map.Occupied} de {map.Total}";
        totals["NPS das entregas"]=graded.Length==0?"Sem avaliações":
            (100m*(graded.Count(s=>s.Num("nota")>=9)-graded.Count(s=>s.Num("nota")<=6))/graded.Length).ToString("N0",Br);
        totals["Viagens concluídas"]=done.Length.ToString();
        string Plan(IEnumerable<Item> rows)
        {
            var all=rows.ToArray();
            var known=all.Where(s=>s["estimativa"]!="").ToArray();
            if(known.Length==0) return "Sem previsão";
            return Km(known.Sum(s=>s.Num("estimativa")))+(known.Length==all.Length?"":$" ({known.Length} de {all.Length})");
        }
        totals["Km previstos"]=Plan(done);
        totals["Km percorridos"]=Km(done.Sum(s=>s.Num("distancia")));
        var drivers=await Names("motoristas");
        Section("Em trânsito",["Veículo","Placa","Situação"],moving.Select(s=>new TransportRow([s.Row.Name,s["placa"],s.Row.State],s.Link)));
        Section("Vencimentos e revisões",["Alerta","Referência","Prazo","Situação"],
            alerts.Lines.Select(l=>new TransportRow([l.Type,l.Name,Day(l.Date),l.Status],l.Kind+"/"+l.Id)));
        Section("Rotas realizadas",["Origem","Destino","Viagens","Planejado","Realizado"],
            done.GroupBy(t=>(From:t["origem"],To:t["destino"])).OrderByDescending(g=>g.Count())
            .Select(g=>new TransportRow([g.Key.From,g.Key.To,g.Count().ToString(),Plan(g),Km(g.Sum(t=>t.Num("distancia")))])));
        Section("Por motorista",["Motorista","Viagens","Distância"],
            done.GroupBy(s=>s["condutor"]).OrderByDescending(g=>g.Count())
                .Select(g=>new TransportRow([drivers.GetValueOrDefault(g.Key)??"—",g.Count().ToString(),Km(g.Sum(t=>t.Num("distancia")))])));
        Section("Entregas do mês",["Romaneio","Previsão","Entrega","Prazo","Nota"],completed.Select(s=>new TransportRow(
            [s.Row.Name,Day(s["previsao"]),Day(s["entregueEm"]),s["previsao"]==""?"Sem previsão":
                string.CompareOrdinal(s["entregueEm"],s["previsao"])<=0?"No prazo":"Atrasada",s["nota"]==""?"—":s["nota"]],s.Link)));
        var lots=(await Load("lotes")).Where(l=>l.Num("fisico")>0).ToArray();
        totals["Lotes a alocar"]=lots.Count(l=>l.Row.State=="Aguardando alocação").ToString();
        totals["Pedidos a separar"]=(await d.Scope("pedidos").CountAsync(r=>!r.Archived && r.State==ExpansionPickingWaves.PendingOrder,ct)).ToString();
        totals["Ondas liberadas"]=(await d.Scope("ondas").CountAsync(r=>!r.Archived && r.State=="Liberada",ct)).ToString();
        if(clients)
        {
            var depositors=await Names("depositantes");
            var slots=map.Addresses.Where(a=>a.Active && a.Id.HasValue).Select(a=>a.Id.ToString()).ToHashSet();
            var pallets=(await Load("paletes")).Where(p=>p.Row.State=="Em uso").ToLookup(p=>p["lote"]);
            string[] headers=["Depositante","Posições","Paletes","Lotes","% dos endereços ativos"];
            Section("Estoque por depositante",finance?[..headers,"Valor em estoque","Lotes sem custo"]:headers,
                lots.GroupBy(l=>l["depositante"]).Select(group=>{
                    var count=group.Select(l=>l["enderecoEstoque"]).Where(slots.Contains).Distinct().Count();
                    string[] cells=[depositors.GetValueOrDefault(group.Key)??"Sem depositante",count.ToString(),
                        group.Sum(l=>pallets[l.Row.Id.ToString()].Count()).ToString(),group.Count().ToString(),
                        map.Total==0?"—":((decimal)count/map.Total).ToString("P1",Br)];
                    if(finance)
                    {
                        var priced=group.Where(l=>l["custo"]!="").ToArray();
                        cells=[..cells,priced.Length==0?"—":Money(priced.Sum(l=>l.Num("custo")*l.Num("fisico"))),
                            (group.Count()-priced.Length).ToString()];
                    }
                    return new TransportRow(cells,depositors.ContainsKey(group.Key)?"depositantes/"+group.Key:null);
                }));
        }
        if(!finance) return result;
        var last=first.AddDays(DateTime.DaysInMonth(first.Year,first.Month)-1);
        var ledger=await ExpansionFleetViews.ReadAsync(d,"resultado-frota",new(Start:month+"-01",
            End:last.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)),ct);
        var costs=ledger.Lines.Sum(l=>l.Cost);
        var goal=(await Load("metas-frota")).FirstOrDefault(r=>r["competencia"]==month);
        totals["Custo da frota"]=Money(costs);
        totals["Meta de custo"]=goal==null?"Sem meta":Money(goal.Num("valor"));
        if(goal!=null) totals["Margem da meta"]=Money(goal.Num("valor")-costs);
        totals["Custo por entrega"]=completed.Length==0?"—":Money(costs/completed.Length);
        var perVehicle=done.GroupBy(s=>s["veiculo"]).Select(group=>new {
            Car=cars.FirstOrDefault(c=>c.Row.Id.ToString()==group.Key),
            Km=group.Sum(t=>t.Num("distancia")),
            Cost=ledger.Lines.Where(l=>l.VehicleId?.ToString()==group.Key).Sum(l=>l.Cost)
        }).Where(r=>r.Km>0).OrderByDescending(r=>r.Cost/r.Km);
        Section("Custo por km",["Veículo","Distância","Custo","Custo por km"],
            perVehicle.Select(r=>new TransportRow([r.Car?.Row.Name??"—",Km(r.Km),Money(r.Cost),Money(r.Cost/r.Km)],r.Car?.Link)));
        if(!clients) return result;
        var names=await Names("depositantes");
        var invoices=(await Load("faturas-transporte")).Where(s=>s.Row.State is "Em aberto" or "Parcial" or "Quitada").ToArray();
        var current=invoices.Where(s=>s["competencia"]==month).ToArray();
        var revenue=current.Sum(s=>s.Num("valor"));
        totals["Faturado"]=Money(revenue);
        totals["Recebido"]=Money(current.Sum(s=>s.Num("recebido")));
        totals["A receber"]=Money(current.Sum(s=>s.Num("saldo")));
        totals["Faturado menos custos"]=Money(revenue-costs);
        Section("Últimos 12 meses",["Competência","Faturado","Recebido","A receber"],
            Enumerable.Range(0,12).Select(i=>{
                var m=first.AddMonths(-i);
                var rows=invoices.Where(s=>s["competencia"]==m.ToString("yyyy-MM",CultureInfo.InvariantCulture)).ToArray();
                return new TransportRow([m.ToString("MM/yyyy",Br),Money(rows.Sum(s=>s.Num("valor"))),Money(rows.Sum(s=>s.Num("recebido"))),
                    Money(rows.Sum(s=>s.Num("saldo")))]);
            }));
        var now=today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        Section("Faturamento por cliente",["Cliente","Faturado","Recebido","A receber","Vencido"],
            current.GroupBy(s=>s["depositante"]).Select(g=>new TransportRow([names.GetValueOrDefault(g.Key)??"—",
                Money(g.Sum(s=>s.Num("valor"))),Money(g.Sum(s=>s.Num("recebido"))),Money(g.Sum(s=>s.Num("saldo"))),
                Money(g.Where(s=>string.CompareOrdinal(s["vencimento"],now)<0).Sum(s=>s.Num("saldo")))])));
        Section("Fretes por rota",["Origem","Destino","Fretes","Faturado"],(await Load("cotacoes"))
            .Where(s=>s.Row.State=="Faturado" && s["competencia"]==month).GroupBy(s=>(From:s["origem"],To:s["destino"]))
            .Select(g=>new TransportRow([g.Key.From,g.Key.To,g.Count().ToString(),Money(g.Sum(s=>s.Num("valor")))])));
        return result;
    }
}
