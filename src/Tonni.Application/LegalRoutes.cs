using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record OfficeBase(Guid Id,string Name,string Address,double Latitude,double Longitude,
    int Vehicles,string Provider,string Optimizer,int Version);
public sealed record OfficeVisit(Guid Id,string Name,string Customer,string Address,string Day,string Time,
    double? Latitude,double? Longitude,int Version);
public sealed record OfficeJourney(int Number,OfficeVisit[] Visits,decimal Km,int? Minutes);
public sealed record LegalItinerary(string? Day,string? Query,OfficeBase[] Bases,OfficeBase? Origin,int Vehicles,
    OfficeVisit[] Visits,OfficeJourney[] Routes,string Proof,bool External,bool CanSubmit,string? Notice);

public static class LegalRoutes
{
    public const string Map="mapa-atendimentos",Plan="roteiro-atendimentos",Bases="bases-roteiro";
    public static bool Supports(string key)=>key is Map or Plan or Bases;
    private static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;

    public static async Task<LegalItinerary> ReadAsync(ExpansionDirectory directory,string resource,string? day,
        string? query,string? origin,string? vehicles,ExtinguisherGoogleRouting? provider,string? approved,CancellationToken ct)
    {
        if(directory.Slug!="advocacia" || resource is not (Map or Plan))throw new MissingRecord();
        directory.Resolve(resource);
        directory.Resolve("ordens-atendimento");
        directory.Resolve("clientes");
        if(!string.IsNullOrEmpty(day) && !DateOnly.TryParseExact(day,"yyyy-MM-dd",Invariant,DateTimeStyles.None,out _))
            throw new InvalidData("Confira a data dos atendimentos.");
        query=query?.Trim();
        if(query?.Length>120)throw new InvalidData("A pesquisa aceita até 120 caracteres.");
        var hubs=await directory.Scope(Bases).AsNoTracking().Where(x=>!x.Archived && x.State=="Ativo")
            .OrderBy(x=>x.Name).ThenBy(x=>x.Id).ToListAsync(ct);
        var options=hubs.Select(row=>{
            var f=ExpansionDirectory.Read(row);
            return new OfficeBase(row.Id,row.Name,f["endereco"],double.Parse(f["latitude"],Invariant),
                double.Parse(f["longitude"],Invariant),int.Parse(f["veiculos"],Invariant),f["provedor"],f["otimizador"],row.Version);
        }).ToArray();
        var start=string.IsNullOrEmpty(origin)?options.FirstOrDefault():
            options.SingleOrDefault(x=>x.Id.ToString()==origin)??throw new InvalidData("Selecione uma base ativa desta unidade.");
        int cars=start?.Vehicles??1;
        if(!string.IsNullOrWhiteSpace(vehicles) && (!int.TryParse(vehicles,NumberStyles.None,Invariant,out cars)||cars is <1 or >10))
            throw new InvalidData("Informe de um a dez veículos.");

        var work=directory.Scope("ordens-atendimento").AsNoTracking()
            .Where(x=>!x.Archived && (x.State=="Agendada"||x.State=="Em execução"));
        if(!string.IsNullOrEmpty(day))work=work.Where(x=>x.Data.Contains(day));
        var records=await work.Select(x=>new{x.Id,x.Name,x.Data,x.Version}).ToListAsync(ct);
        var selected=records.Select(x=>(x.Id,x.Name,x.Version,Fields:JsonSerializer.Deserialize<Dictionary<string,string>>(x.Data)!))
            .Where(x=>string.IsNullOrEmpty(day)||x.Fields.GetValueOrDefault("data")==day).ToArray();
        var ids=selected.Select(x=>x.Fields.GetValueOrDefault("cliente")).Where(s=>Guid.TryParse(s,out _)).Select(s=>Guid.Parse(s!)).Distinct().ToArray();
        var owners=ids.Length==0 ? new Dictionary<Guid,string>() :
            await directory.Scope("clientes").AsNoTracking().Where(x=>ids.Contains(x.Id) && !x.Archived).ToDictionaryAsync(x=>x.Id,x=>x.Name,ct);
        static double? Coordinate(Dictionary<string,string> fields,string key)=>
            double.TryParse(fields.GetValueOrDefault(key),NumberStyles.Float,Invariant,out var v) && double.IsFinite(v)?v:null;
        var visits=selected.Select(x=>{
            var f=x.Fields;
            var person=Guid.TryParse(f.GetValueOrDefault("cliente"),out var id)?owners.GetValueOrDefault(id):null;
            return new OfficeVisit(x.Id,x.Name,person??"Sem cliente",f.GetValueOrDefault("local",""),f["data"],f["hora"],
                Coordinate(f,"latitude"),Coordinate(f,"longitude"),x.Version);
        }).Where(v=>string.IsNullOrEmpty(query)||new[]{v.Name,v.Customer,v.Address}.Any(s=>s.Contains(query,StringComparison.OrdinalIgnoreCase)))
            .OrderBy(v=>v.Day,StringComparer.Ordinal).ThenBy(v=>v.Time,StringComparer.Ordinal).ThenBy(v=>v.Id).ToArray();
        var points=visits.Where(v=>v.Latitude!=null && v.Longitude!=null).ToArray();
        var token=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new {directory.Access.CompanyId,directory.Access.BranchId,start,cars,day,query,visits})));
        var remote=approved!=null;
        var canSubmit=resource==Plan && start?.Provider=="Google Maps" && directory.Access.Unit.Administrator &&
            provider?.Configured==true && points.Length>0 && points.Length<=25*cars;
        if(remote && (!canSubmit || approved!=token)) throw new InvalidData("A seleção ou a permissão mudou. Atualize a prévia antes de solicitar a rota.");
        string? notice=null;
        if(start==null)notice="Cadastre uma base ativa para calcular o percurso.";
        else if(points.Length==0)notice="Nenhuma ordem com as duas coordenadas nesta seleção.";
        else if(points.Length>cars*25)notice="Há mais de 25 paradas por veículo. Filtre os atendimentos ou aumente a frota.";
        else if(start.Provider=="Google Maps" && resource==Plan && provider?.Configured!=true)
            notice="Google Maps não configurado no servidor. A prévia usa distâncias em linha reta.";
        var routes=new List<OfficeJourney>();
        if(resource==Plan && start!=null && points.Length>0 && points.Length<=25*cars)
        {
            var home=new ExtinguisherRoutePoint(start.Latitude,start.Longitude);
            var groups=Distribute(points,home,Math.Min(cars,points.Length));
            foreach(var stops in groups)
            {
                var ordered=Order(stops,home);
                if(remote)
                {
                    var result=await provider!.RouteAsync(home,ordered.Select(Point).ToArray(),start.Optimizer=="Provedor",ct);
                    routes.Add(new(routes.Count+1,result.Sequence.Select(i=>ordered[i]).ToArray(),result.Kilometres,result.Minutes));
                }
                else
                {
                    var distance=0d;
                    var previous=home;
                    foreach(var stop in ordered)
                    {
                        distance+=Distance(previous,Point(stop));
                        previous=Point(stop);
                    }
                    distance+=Distance(previous,home);
                    routes.Add(new(routes.Count+1,ordered,Math.Round((decimal)distance,3),null));
                }
            }
        }
        return new(day,query,options,start,cars,visits,routes.ToArray(),token,remote,canSubmit,notice);
    }

    private static ExtinguisherRoutePoint Point(OfficeVisit item)=>new(item.Latitude!.Value,item.Longitude!.Value);
    private static double Radians(double degrees)=>degrees*Math.PI/180;
    private static double Distance(ExtinguisherRoutePoint a,ExtinguisherRoutePoint b)
    {
        var d=Math.Pow(Math.Sin(Radians(b.Latitude-a.Latitude)/2),2)+
            Math.Cos(Radians(a.Latitude))*Math.Cos(Radians(b.Latitude))*Math.Pow(Math.Sin(Radians(b.Longitude-a.Longitude)/2),2);
        return 12742*Math.Asin(Math.Sqrt(Math.Clamp(d,0,1)));
    }

    // Divida por setores ao redor da base, equilibrando a quantidade de paradas.
    private static IEnumerable<OfficeVisit[]> Distribute(OfficeVisit[] points,ExtinguisherRoutePoint home,int count)
    {
        var sorted=points.OrderBy(v=>Math.Atan2(v.Latitude!.Value-home.Latitude,
            (v.Longitude!.Value-home.Longitude)*Math.Cos(Radians(home.Latitude)))).ToArray();
        for(int vehicle=0;vehicle<count;vehicle++)
            yield return sorted[(vehicle*sorted.Length/count)..((vehicle+1)*sorted.Length/count)];
    }

    // Vizinho mais próximo seguido de trocas 2-opt. Só troque se o circuito realmente encurtar.
    private static OfficeVisit[] Order(OfficeVisit[] visits,ExtinguisherRoutePoint home)
    {
        var remaining=visits.ToList();
        var cursor=home;
        var route=new List<OfficeVisit>();
        while(remaining.Count>0)
        {
            var next=remaining.MinBy(item=>Distance(cursor,Point(item)))!;
            remaining.Remove(next);
            route.Add(next);
            cursor=Point(next);
        }
        ExtinguisherRoutePoint At(int i)=> i<0 || i>=route.Count?home:Point(route[i]);
        bool changed;
        do
        {
            changed=false;
            for(var i=0;i<route.Count-1;i++)
                for(var j=i+1;j<route.Count;j++)
                {
                    var old=Distance(At(i-1),At(i))+Distance(At(j),At(j+1));
                    var alternative=Distance(At(i-1),At(j))+Distance(At(i),At(j+1));
                    if(alternative+0.000001>=old)continue;
                    route.Reverse(i,j-i+1);
                    changed=true;
                }
        } while(changed);
        return route.ToArray();
    }
}
