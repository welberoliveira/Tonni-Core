using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;
using static Tonni.Application.ExpansionDirectory;

namespace Tonni.Application;

public sealed record DeliveryGrant(Guid Id,string Code);
public sealed record GpsReport(string? Placa=null,[property:JsonPropertyName("frota_veiculo_id")] Guid? Vehicle=null,
    decimal? Lat=null,decimal? Lng=null,decimal? Velocidade=null,DateTimeOffset? Instante=null,bool Teste=false);
public sealed record DeliveryStop(Guid Id,string Name,string Day,string Destination,string Plate,string State);
public sealed record DriverSchedule(string Name,string Today,DeliveryStop[] Stops);
public sealed record DeliveryPin(Guid Id,string Name,string Vehicle,string Plate,string Driver,string State,string Destination,
    double? Latitude,double? Longitude,double? TargetLatitude,double? TargetLongitude,string? AsOf,bool Stale,
    decimal? Speed,string? Arrival);
public sealed record DeliveryMap(string AsOf,DeliveryPin[] Items);

public static partial class DeliveryTracking
{
    public const string Driver="acessos-motorista",Gps="rastreadores-gps",Settings="preferencias-entrega",
        Route="rotas-entrega",Map="rotas-ao-vivo",Notices="avisos-entrega";
    public static bool Restricted(string key)=>key is Driver or Gps or Settings or Route or Map or Notices;
    private static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    private static readonly TimeZoneInfo Zone=TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    internal static string Stamp(DateTimeOffset time)=>TimeZoneInfo.ConvertTime(time,Zone).ToString("dd/MM/yyyy HH:mm:ss",Inv);
    internal static string Day(DateTimeOffset time)=>ClimateAgenda.LocalDay(time).ToString("yyyy-MM-dd",Inv);
    internal static bool ValidDate(Dictionary<string,string> fields,DateTimeOffset time)=>
        DateOnly.TryParseExact(fields.GetValueOrDefault("validade"),"yyyy-MM-dd",Inv,DateTimeStyles.None,out var expiry)
        && expiry>=ClimateAgenda.LocalDay(time);
    private static bool Valid(ExpansionRecord row,Dictionary<string,string> fields,DateTimeOffset now)
    {
        if(row.Archived || !fields.ContainsKey("acessoRota"))return false;
        if(row.Kind==Route)return !fields.TryGetValue("entregueEm",out var time) ||
            DateTimeOffset.TryParse(time,Inv,out var finished) && now<finished.AddDays(30);
        return row.State=="Ativo" && ValidDate(fields,now);
    }

    public static async Task<DeliveryGrant?> GrantAsync(ExpansionDirectory directory,string key,Guid id,CancellationToken ct)
    {
        if(directory.Slug!="logistica" || key is not (Gps or Driver or Route) || !directory.Access.Unit.Administrator)
            throw new AccessDenied();
        directory.Resolve(key);
        var row=await directory.Scope(key).AsNoTracking().SingleOrDefaultAsync(r=>r.Id==id,ct);
        if(row==null)return null;
        var fields=Read(row);
        return Valid(row,fields,DateTimeOffset.UtcNow)?new(row.Id,fields["acessoRota"]):null;
    }

    private static IQueryable<ExpansionRecord> Unit(TonniDb db,ExpansionRecord row,string kind)=>
        db.ExpansionRecords.IgnoreQueryFilters().Where(x=>!x.Archived && x.Kind==kind &&
            x.CompanyId==row.CompanyId && x.BranchId==row.BranchId);

    // A credencial é recebida apenas depois de abrir o envelope protegido no servidor.
    // Verifique de novo a filial e a versão da credencial sob o mesmo bloqueio das gravações do Core.
    private static async Task<ExpansionRecord?> AuthorizeAsync(TonniDb db,string key,DeliveryGrant grant,DateTimeOffset now,CancellationToken ct)
    {
        if(db.ProductSlug!="logistica" || grant.Code is not {Length:48})return null;
        if(db.Database.CurrentTransaction==null)throw new InvalidOperationException("A consulta requer uma transação.");
        var lookup=db.ExpansionRecords.IgnoreQueryFilters().Where(x=>!x.Archived && x.Id==grant.Id && x.Kind==key);
        var match=await lookup.AsNoTracking().Select(x=>new{x.CompanyId,x.BranchId}).SingleOrDefaultAsync(ct);
        if(match==null || !await DbScope.LockCompanyAsync(db,match.CompanyId,ct,true) ||
            !await DbScope.LockActiveBranchAsync(db,match.CompanyId,match.BranchId,ct))return null;
        var row=await lookup.SingleOrDefaultAsync(x=>x.CompanyId==match.CompanyId && x.BranchId==match.BranchId,ct);
        if(row==null)return null;
        var fields=Read(row);
        return Valid(row,fields,now) && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(fields["acessoRota"]),
            Encoding.ASCII.GetBytes(grant.Code))?row:null;
    }

    private static void Store(ExpansionRecord row,Dictionary<string,string> fields,DateTimeOffset now)
    {
        row.Version++;
        row.Data=JsonSerializer.Serialize(fields);
        row.Changed=now;
    }

    public static async Task<DriverSchedule?> ScheduleAsync(TonniDb db,DeliveryGrant grant,CancellationToken ct)
    {
        var now=DateTimeOffset.UtcNow;
        var key=await AuthorizeAsync(db,Driver,grant,now,ct);
        if(key==null)return null;
        var driver=Read(key)["condutor"];
        var id=Guid.Parse(driver);
        var subject=await Unit(db,key,"motoristas").AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(subject==null || subject.State!="Ativo" || !ValidDate(Read(subject),now))return null;
        var cutoff=now.AddDays(-30);
        var routes=await Unit(db,key,Route).AsNoTracking().Where(x=>x.Data.Contains(driver) && (x.State!="Encerrada" || x.Changed>=cutoff))
            .OrderByDescending(x=>x.Changed).ToListAsync(ct);
        var stops=routes.Select(row=>(Row:row,Data:Read(row))).Where(x=>x.Data["condutor"]==driver).ToArray();
        var ids=stops.Select(x=>Guid.Parse(x.Data["veiculo"])).Distinct().ToArray();
        var cars=ids.Length==0 ? new Dictionary<Guid,ExpansionRecord>() :
            await Unit(db,key,"frota").AsNoTracking().Where(x=>ids.Contains(x.Id)).ToDictionaryAsync(x=>x.Id,ct);
        return new(subject.Name,Day(now),stops.Select(x=>{
            cars.TryGetValue(Guid.Parse(x.Data["veiculo"]),out var vehicle);
            return new DeliveryStop(x.Row.Id,x.Row.Name,x.Data["data"],x.Data["destino"],
                vehicle==null?"":Read(vehicle)["placa"],x.Row.State);
        }).ToArray());
    }

    internal static void ClearPosition(Dictionary<string,string> fields)
    {
        foreach(var name in new[]{"latitudeGps","longitudeGps","velocidadeGps","instanteGps","recebido","ultimoPing"})
            fields.Remove(name);
    }

    private static string Plate(string text)=>string.Concat(text.Where(char.IsLetterOrDigit)).ToUpperInvariant();

    public static async Task<bool> ReceiveAsync(TonniDb db,DeliveryGrant grant,GpsReport report,CancellationToken ct)
    {
        var now=DateTimeOffset.UtcNow;
        var tracker=await AuthorizeAsync(db,Gps,grant,now,ct);
        if(tracker==null)return false;
        var fields=Read(tracker);
        var id=Guid.Parse(fields["veiculo"]);
        var vehicle=await Unit(db,tracker,"frota").AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(vehicle==null || report.Vehicle!=null && report.Vehicle!=id ||
            report.Placa!=null && (string.IsNullOrWhiteSpace(report.Placa) || Plate(report.Placa)!=Plate(Read(vehicle)["placa"])) ||
            report.Vehicle==null && report.Placa==null)return false;
        if(report.Teste)
        {
            if(report.Lat!=null || report.Lng!=null || report.Velocidade!=null || report.Instante!=null)
                throw new InvalidData("O teste não aceita dados de posição.");
            fields["ultimoPing"]=Stamp(now);
        }
        else
        {
            if(report.Lat is null or < -90 or > 90 || report.Lng is null or < -180 or > 180 ||
                report.Velocidade is <0 or >450)throw new InvalidData("Confira as coordenadas e a velocidade.");
            var time=(report.Instante??now).ToUniversalTime();
            if(time<now.AddMinutes(-15) || time>now.AddMinutes(1))
                throw new InvalidData("Posição fora da janela de tempo permitida.");
            var lat=report.Lat.Value.ToString("0.#######",Inv);
            var lng=report.Lng.Value.ToString("0.#######",Inv);
            var speed=report.Velocidade?.ToString("0.##",Inv);
            if(DateTimeOffset.TryParse(fields.GetValueOrDefault("instanteGps"),Inv,out var last) && time<=last)
            {
                if(last==time && fields["latitudeGps"]==lat && fields["longitudeGps"]==lng && fields.GetValueOrDefault("velocidadeGps")==speed)
                    return true;
                throw new InvalidData("Já existe uma posição diferente nesse horário ou uma mais recente.");
            }
            fields["instanteGps"]=time.ToString("O",Inv);
            fields["recebido"]=Stamp(now);
            fields["latitudeGps"]=lat;
            fields["longitudeGps"]=lng;
            if(speed==null)fields.Remove("velocidadeGps");
            else fields["velocidadeGps"]=speed;
            if(vehicle.State=="Em rota" && time>=now.AddMinutes(-5))
            {
                var vehicleId=id.ToString();
                var routes=await Unit(db,tracker,Route).Where(x=>x.State=="Em rota" && x.Data.Contains(vehicleId)).ToListAsync(ct);
                foreach(var route in routes)
                {
                    var data=Read(route);
                    if(data["veiculo"]!=vehicleId || data.ContainsKey("avisoPerto") || !data.ContainsKey("latitude") ||
                        time<DateTimeOffset.Parse(data["inicioGps"],Inv))continue;
                    var cfg=await SettingsAsync(db,route,ct);
                    if(cfg==null)continue;
                    var config=Read(cfg);
                    if(Distance(P(fields,"latitudeGps"),P(fields,"longitudeGps"),P(data,"latitude"),P(data,"longitude"))*1000>P(config,"raio"))continue;
                    if(await NotifyAsync(db,route,data,"proximo",now,ct,fields))
                    {
                        data["avisoPerto"]="true";
                        Store(route,data,now);
                    }
                }
            }
        }
        // Um ping muda a telemetria, sem invalidar a versão do formulário de revogação.
        // Tanto a gravação do dispositivo quanto a da equipe usam o bloqueio da filial.
        tracker.Data=JsonSerializer.Serialize(fields);
        tracker.Changed=now;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static double P(Dictionary<string,string> data,string key)=>double.Parse(data[key],Inv);
    private static double Distance(double lat,double lng,double lat2,double lng2)
    {
        const double rad=Math.PI/180;
        var h=Math.Pow(Math.Sin((lat2-lat)*rad/2),2)+Math.Cos(lat*rad)*Math.Cos(lat2*rad)*Math.Pow(Math.Sin((lng2-lng)*rad/2),2);
        return 12742*Math.Asin(Math.Sqrt(Math.Clamp(h,0,1)));
    }

    private static string? Estimate(Dictionary<string,string> data,Dictionary<string,string>? config,
        Dictionary<string,string>? gps,DateTimeOffset from)
    {
        if(config==null || !data.ContainsKey("latitude") || gps==null && !config.ContainsKey("latitude"))return null;
        var lat=gps==null?P(config,"latitude"):P(gps,"latitudeGps");
        var lng=gps==null?P(config,"longitude"):P(gps,"longitudeGps");
        var km=Distance(lat,lng,P(data,"latitude"),P(data,"longitude"));
        var minutes=km*P(config,"fator")/P(config,"velocidade")*60+P(config,"parada");
        return TimeZoneInfo.ConvertTime(from.AddMinutes(Math.Ceiling(minutes)),Zone).ToString("dd/MM HH:mm",Inv);
    }

    public static async Task<DeliveryMap> LiveAsync(ExpansionDirectory d,CancellationToken ct)
    {
        if(d.Slug!="logistica")throw new MissingRecord();
        d.Resolve(Map);
        d.Resolve(Route);
        var now=DateTimeOffset.UtcNow;
        var rows=await d.Scope(Route).AsNoTracking().Where(x=>!x.Archived && x.State!="Encerrada").OrderBy(x=>x.Name).ToListAsync(ct);
        if(rows.Count==0)return new(Stamp(now),[]);
        var routes=rows.Select(row=>(Row:row,Data:Read(row))).ToArray();
        var ids=routes.SelectMany(r=>new[]{Guid.Parse(r.Data["veiculo"]),Guid.Parse(r.Data["condutor"])}).Distinct().ToArray();
        var names=await d.Db.ExpansionRecords.AsNoTracking().Where(x=>x.CompanyId==d.Access.CompanyId && x.BranchId==d.Access.BranchId &&
            !x.Archived && ids.Contains(x.Id) && (x.Kind=="frota" || x.Kind=="motoristas")).ToDictionaryAsync(x=>x.Id,ct);
        var settings=await SettingsAsync(d.Db,rows[0],ct);
        var config=settings==null?null:Read(settings);
        var devices=await d.Scope(Gps).AsNoTracking().Where(x=>!x.Archived && x.State=="Ativo").ToListAsync(ct);
        var byVehicle=devices.Select(Read).Where(x=>ValidDate(x,now) && x.ContainsKey("instanteGps"))
            .ToDictionary(x=>x["veiculo"]);
        var pins=new List<DeliveryPin>();
        foreach(var (row,data) in routes)
        {
            var id=data["veiculo"];
            names.TryGetValue(Guid.Parse(id),out var vehicle);
            names.TryGetValue(Guid.Parse(data["condutor"]),out var driver);
            var departure=DateTimeOffset.Parse(data["inicioGps"],Inv);
            byVehicle.TryGetValue(id,out var gps);
            if(gps!=null && DateTimeOffset.Parse(gps["instanteGps"],Inv)<departure)gps=null;
            var last=gps==null?departure:DateTimeOffset.Parse(gps["instanteGps"],Inv);
            var stale=gps!=null && last<now.AddMinutes(-5);
            pins.Add(new(row.Id,row.Name,vehicle?.Name??"Veículo",vehicle==null?"":Read(vehicle)["placa"],
                driver?.Name??"Motorista",row.State,data["destino"],gps==null?null:P(gps,"latitudeGps"),gps==null?null:P(gps,"longitudeGps"),
                data.ContainsKey("latitude")?P(data,"latitude"):null,data.ContainsKey("longitude")?P(data,"longitude"):null,
                gps?.GetValueOrDefault("recebido"),stale,gps?.GetValueOrDefault("velocidadeGps") is string s?decimal.Parse(s,Inv):null,
                stale || row.State!="Em rota"?null:Estimate(data,config,gps,last)));
        }
        return new(Stamp(now),pins.ToArray());
    }
}
