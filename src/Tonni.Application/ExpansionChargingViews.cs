using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ChargingFilter(string? Search = null, string? Station = null, string? Connector = null, string? Driver = null,
    string? State = null, string? Plug = null, string? From = null, string? To = null, string? Period = null);
public sealed record ChargingPoint(Guid Id, string Name, string Station, string Address, string Plug, string Power,
    string Price, string State, string LastStatus, string Latitude, string Longitude, string Equipment, string StationId, bool Stale=false);
public sealed record ChargingLine(Guid Id, string Kind, string Name, DateOnly Day, string Station, string Connector,
    string Driver, string State, decimal Energy, decimal Gross, decimal Discount, decimal Net, decimal Balance, string Method, Guid? Order, string StationId);
public sealed record ChargingView(string Resource, ChargingFilter Filter, Dictionary<string,string> Stations,
    Dictionary<string,string> Connectors, Dictionary<string,string> Drivers, string[] States, string[] Plugs,
    ChargingPoint[] Points, ChargingLine[] Lines, bool Finance, bool Operations, decimal? Available)
{
    public Guid Branch { get; init; }
}
public sealed record ChargingLink(Guid Id, string Page, string Label, string State);

public static class ExpansionChargingViews
{
    private static string Get(Dictionary<string,string> values, string key) => values.GetValueOrDefault(key,"");
    private static decimal Number(Dictionary<string,string> values, string key)
        => decimal.TryParse(Get(values,key), CultureInfo.InvariantCulture,out var amount) ? amount : 0m;
    private static string Date(DateOnly day) => day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    private static DateOnly Parse(string day) => DateOnly.TryParseExact(day,"yyyy-MM-dd",CultureInfo.InvariantCulture,
        DateTimeStyles.None,out var parsed) ? parsed : throw new InvalidData("Informe uma data válida.");
    private static DateOnly Timestamp(string stamp, DateTimeOffset fallback) =>
        ClimateAgenda.LocalDay(DateTimeOffset.TryParse(stamp,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var time) ? time : fallback);

    public static ChargingFilter Range(ChargingFilter filter, DateOnly today)
    {
        var month = new DateOnly(today.Year,today.Month,1);
        var (start,end) = filter.Period switch
        {
            "hoje" => (today,today),
            "ontem" => (today.AddDays(-1),today.AddDays(-1)),
            "7" => (today.AddDays(-6),today),
            "30" => (today.AddDays(-29),today),
            "anterior" => (month.AddMonths(-1),month.AddDays(-1)),
            "12" => (month.AddMonths(-11),month.AddMonths(1).AddDays(-1)),
            "ano" => (new DateOnly(today.Year,1,1),new DateOnly(today.Year,12,31)),
            "mes" => (month,month.AddMonths(1).AddDays(-1)),
            "" or null => (string.IsNullOrEmpty(filter.From) ? month : Parse(filter.From),
                string.IsNullOrEmpty(filter.To) ? month.AddMonths(1).AddDays(-1) : Parse(filter.To)),
            _ => throw new InvalidData("Intervalo desconhecido.")
        };
        if (end < start) throw new InvalidData("A data final deve ser igual ou posterior à inicial.");
        return filter with { From = Date(start), To = Date(end) };
    }

    public static async Task<ChargingView> ReadAsync(ExpansionDirectory directory, string resource, ChargingFilter filter, CancellationToken ct)
    {
        if (directory.Slug != "recarga" || resource is not ("mapa-rede" or "operacao" or "relatorio" or "movimentos-carteira"
            or "baixas-recarga" or "sessoes" or "transacoes")) throw new MissingRecord();
        directory.Resolve(resource);
        var network = resource is "mapa-rede" or "operacao";
        var wallet = resource == "movimentos-carteira";
        var settlements = resource == "baixas-recarga";
        var unit = directory.Access.Unit;
        var finance = unit.Can(Permission.Finance);
        var operations = unit.Can(Permission.Operations);
        if (filter.Search?.Length > 120) throw new InvalidData("A pesquisa aceita até 120 caracteres.");
        var search = filter.Search?.Trim() ?? "";
        bool Match(params string[] values) => search.Length == 0 || values.Any(s => s.Contains(search,StringComparison.OrdinalIgnoreCase));
        async Task<List<ExpansionRecord>> Load(string kind) =>
            await directory.Scope(kind).Where(r => !r.Archived).AsNoTracking().OrderByDescending(r => r.Changed).ThenBy(r => r.Id).ToListAsync(ct);
        static Dictionary<string, string> Names(List<ExpansionRecord> rows) =>
            rows.OrderBy(r => r.Name).ToDictionary(r => r.Id.ToString(),r => r.Name);
        var stations = !wallet && operations ? await Load("estacoes") : [];
        var stationNames = Names(stations);
        var connectors = !wallet && operations ? await Load("conectores") : [];
        var connectorNames = Names(connectors);
        var drivers = !network && operations ? await Load("motoristas") : [];
        var driverNames = Names(drivers);
        var emails = drivers.ToDictionary(x=>x.Id.ToString(),x=>Get(ExpansionDirectory.Read(x),"email"));
        if (!string.IsNullOrEmpty(filter.Driver) && !driverNames.ContainsKey(filter.Driver) ||
            !string.IsNullOrEmpty(filter.Station) && !stationNames.ContainsKey(filter.Station) ||
            !string.IsNullOrEmpty(filter.Connector) && !connectorNames.ContainsKey(filter.Connector))
            throw new InvalidData("Escolha um registro da filial atual.");
        if (network)
        {
            var tariffs = (await Load("tarifas")).ToDictionary(r => r.Id.ToString(),r=>Get(ExpansionDirectory.Read(r),"valor"));
            var addresses = stations.ToDictionary(r=>r.Id.ToString(),ExpansionDirectory.Read);
            var occupied = (await directory.Db.ExpansionRecords.AsNoTracking().Where(r => r.CompanyId == directory.Access.CompanyId
                && r.BranchId == directory.Access.BranchId && !r.Archived && r.Kind == "sessoes" && r.State == "Solicitada")
                .ToListAsync(ct)).Select(r=>Get(ExpansionDirectory.Read(r),"conector")).ToHashSet();
            var points = new List<ChargingPoint>();
            var policy=await ChargingOffice.ActiveAsync(directory,ct);
            var limit=Number(policy,"minutos");
            if(Get(policy,"somarTaxa")=="true")
                foreach(var key in tariffs.Keys.ToArray())
                    if(decimal.TryParse(tariffs[key],CultureInfo.InvariantCulture,out var basis))
                        tariffs[key]=(basis+Number(policy,"taxa")).ToString(CultureInfo.InvariantCulture);
            var cutoff=DateTimeOffset.UtcNow.AddMinutes(-(double)limit);
            foreach (var connector in connectors)
            {
                var detail = ExpansionDirectory.Read(connector);
                var stationId = Get(detail,"estacao");
                if (!addresses.TryGetValue(stationId,out var address)) continue;
                var name = stationNames[stationId];
                var state = connector.State == "Disponível" && occupied.Contains(connector.Id.ToString()) ? "Reservado" : connector.State;
                points.Add(new(connector.Id,connector.Name,name,Get(address,"endereco") + " · " + Get(address,"cidade"),
                    Get(detail,"tipo"),Get(detail,"potencia"),tariffs.GetValueOrDefault(Get(detail,"tarifa"),""),state,
                    Get(detail,"horarioEstadoOcpp"),Get(address,"latitude"),Get(address,"longitude"),Get(detail,"equipamento"),stationId,
                    limit>0 && (!DateTimeOffset.TryParse(Get(detail,"horarioEstadoOcpp"),CultureInfo.InvariantCulture,out var lastState) || lastState<cutoff)));
            }
            return new(resource,filter,stationNames,connectorNames,driverNames,points.Select(x=>x.State).Distinct().Order().ToArray(),
                points.Select(x=>x.Plug).Distinct().Order().ToArray(), points.Where(x =>
                    (string.IsNullOrEmpty(filter.Station) || x.StationId == filter.Station) &&
                    (string.IsNullOrEmpty(filter.Plug) || x.Plug == filter.Plug) &&
                    (string.IsNullOrEmpty(filter.State) || x.State == filter.State) &&
                    Match(x.Name,x.Station,x.Address,x.Equipment,Get(addresses[x.StationId],"codigo")))
                    .OrderBy(x=>x.Station).ThenBy(x=>x.Name).ToArray(), [],finance,operations,null) { Branch=directory.Access.BranchId };
        }
        filter = Range(filter,ClimateAgenda.LocalDay(DateTimeOffset.UtcNow));
        var first = Parse(filter.From!);
        var last = Parse(filter.To!);
        var sessions = resource is "relatorio" or "sessoes";
        var orders = sessions && finance && resource == "relatorio"
            ? (await Load("transacoes")).ToDictionary(r=>Get(ExpansionDirectory.Read(r),"sessao")) : [];
        var source = await Load(sessions ? "sessoes" : resource);
        var lines = new List<ChargingLine>();
        var states = new HashSet<string>();
        decimal? available = wallet && !string.IsNullOrEmpty(filter.Driver) ? 0m : null;
        foreach (var record in source)
        {
            var values = ExpansionDirectory.Read(record);
            var stationId = Get(values,"estacao");
            var connectorId = Get(values,"conector");
            var driverId = Get(values,"motorista");
            if (!string.IsNullOrEmpty(filter.Station) && stationId != filter.Station ||
                !string.IsNullOrEmpty(filter.Connector) && connectorId != filter.Connector ||
                !string.IsNullOrEmpty(filter.Driver) && driverId != filter.Driver) continue;
            if (available.HasValue) available += Number(values,"valor");
            var day = wallet || settlements ? Parse(values["data"]) : Timestamp(Get(values,"fim"),
                Get(values,"inicio").Length == 0 ? record.Changed : DateTimeOffset.Parse(values["inicio"],CultureInfo.InvariantCulture));
            if (day < first || day > last || resource == "relatorio" && record.State != "Encerrada") continue;
            var station = stationNames.GetValueOrDefault(stationId,"—");
            var connector = connectorNames.GetValueOrDefault(connectorId,"—");
            var driver = driverNames.GetValueOrDefault(driverId,"—");
            var state = record.State;
            var amounts = values;
            Guid? order = null;
            if (orders.TryGetValue(record.Id.ToString(),out var payment))
            {
                state = payment.State;
                amounts = ExpansionDirectory.Read(payment);
                order = payment.Id;
            }
            states.Add(state);
            if (!string.IsNullOrEmpty(filter.State) && state != filter.State ||
                !Match(record.Name,driver,emails.GetValueOrDefault(driverId,""),station,connector,Get(values,"transacaoOcpp"),Get(values,"comprovante"))) continue;
            lines.Add(new(record.Id,record.Kind,record.Name,day,station,connector,driver,state,
                Number(values,"consumo"),Number(values,"valor"),Number(amounts,"desconto"),Number(amounts,"liquido"),
                Number(values,"saldo"),Get(amounts,wallet ? "tipo" : "meio"),order,operations ? stationId : ""));
        }
        return new(resource,filter,stationNames,connectorNames,driverNames,states.Order().ToArray(),[],[],
            lines.OrderByDescending(x => x.Day).ToArray(),finance,operations,available);
    }

    public static async Task<List<ChargingLink>> LinksAsync(ExpansionDirectory directory, string key, ExpansionDetail detail, CancellationToken ct)
    {
        if (directory.Slug != "recarga") throw new MissingRecord();
        directory.Resolve(key);
        var links = new List<ChargingLink>();
        async Task Include(string page, string field, bool children = false)
        {
            var resource = directory.Module.Resource(page);
            if (resource == null || !ExpansionDirectory.MayRead(resource,directory.Slug,directory.Access.Unit)) return;
            var query = directory.Scope(resource.Kind).AsNoTracking().Where(x => !x.Archived);
            if (children)
            {
                var id = detail.Record.Id.ToString();
                foreach (var row in await query.Where(x=>x.Data.Contains(id)).OrderByDescending(x=>x.Changed).ToListAsync(ct))
                    if (Get(ExpansionDirectory.Read(row),field) == id) links.Add(new(row.Id,page,row.Name,row.State));
            }
            else if (Guid.TryParse(detail.Fields.GetValueOrDefault(field),out var linked)
                && await query.SingleOrDefaultAsync(x=>x.Id == linked,ct) is { } found)
                links.Add(new(found.Id,page,found.Name,found.State));
        }
        if (key == "sessoes") await Include("transacoes","sessao",true);
        if (key == "transacoes")
        {
            await Include("sessoes","sessao");
            await Include("baixas-recarga","transacao",true);
        }
        if (key == "cupons") await Include("emissoes","cupom",true);
        if (key is "baixas-recarga" or "emissoes") await Include("transacoes","transacao");
        if (key is "carteira" or "saques" or "transacoes") await Include("movimentos-carteira","origem",true);
        if (key == "movimentos-carteira" && detail.Fields.TryGetValue("origemTipo",out var kind)) await Include(kind,"origem");
        if (key == "motoristas")
            foreach (var kindKey in new[] { "cartoes-recarga","carteira","saques","emissoes","sessoes" }) await Include(kindKey,"motorista",true);
        return links;
    }
}
