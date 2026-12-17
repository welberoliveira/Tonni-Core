using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ChargingOfficeFilter(string? Type=null,string? Status=null,string? Language=null,string? Start=null,string? End=null);
public sealed record ChargingMenu(string Target,string Name,string Kind,int Order,bool Visible);
public sealed record PrepayChannel(Guid Id,string Name,string Type,string[] Amounts);
public sealed record ChargingConsole(string? Operator,Guid? Policy,int? Minutes,IReadOnlyList<PrepayChannel> Channels,bool Finance,bool Admin);

public static class ChargingOffice
{
    public static bool Filtered(string key)=>key is "comunicados" or "retornos-rede" or "versoes-rede" or "parametros-rede"
        or "meios-rede" or "dicionarios-rede" or "menu-rede";

    internal static bool AdminAction(string action)=>action is "publicar-comunicado" or "retirar-comunicado" or "responder-retorno"
        or "publicar-versao" or "retirar-versao";

    public static Dictionary<string,string>[] Rows(IReadOnlyDictionary<string,string> data,string grid)=>
        data.TryGetValue(grid,out var json)?JsonSerializer.Deserialize<Dictionary<string,string>[]>(json)??[]:[];

    internal static string Options(Dictionary<string,string> data,string kind)
    {
        var amounts=kind=="meios-rede";
        return string.Join(" · ",Rows(data,amounts?"opcoesRecarga":"termosRede").Where(x=>x["status"]=="Ativo")
            .Select(x=>amounts?"R$ "+x["valor"].Replace('.',','):x["codigo"]+" – "+x["rotulo"]));
    }

    internal static async Task<Dictionary<string,string>> ActiveAsync(ExpansionDirectory directory,CancellationToken ct)
    {
        var active=await directory.Scope("parametros-rede").AsNoTracking().SingleOrDefaultAsync(x=>!x.Archived && x.State=="Ativo",ct);
        return active==null?[]:ExpansionDirectory.Read(active);
    }

    public static async Task<ChargingConsole> ConsoleAsync(ExpansionDirectory directory,CancellationToken ct)
    {
        if(directory.Slug!="recarga")throw new MissingRecord();
        var admin=directory.Access.Unit.Administrator;
        var finance=directory.Access.Unit.Can(Permission.Finance);
        var channels=new List<PrepayChannel>();
        if(finance)
        {
            var rows=await directory.Scope("meios-rede").AsNoTracking().Where(x=>!x.Archived && x.State=="Ativo").ToListAsync(ct);
            foreach(var row in rows.OrderBy(x=>decimal.ToInt32(decimal.Parse(ExpansionDirectory.Read(x)["ordem"],CultureInfo.InvariantCulture))).ThenBy(x=>x.Name))
            {
                var data=ExpansionDirectory.Read(row);
                channels.Add(new(row.Id,row.Name,data["tipo"],Rows(data,"opcoesRecarga").Where(x=>x["status"]=="Ativo")
                    .Select(x=>x["valor"]).ToArray()));
            }
        }
        var policy=admin?await directory.Scope("parametros-rede").AsNoTracking().SingleOrDefaultAsync(x=>!x.Archived && x.State=="Ativo",ct):null;
        return new(policy?.Name,policy?.Id,policy==null?null:decimal.ToInt32(decimal.Parse(ExpansionDirectory.Read(policy)["minutos"],CultureInfo.InvariantCulture)),
            channels,finance,admin);
    }

    public static async Task<IReadOnlyDictionary<string,ChargingMenu>> MenuAsync(ExpansionDirectory directory,CancellationToken ct)
    {
        if(directory.Slug!="recarga")throw new MissingRecord();
        var profile=directory.Access.Unit.Administrator?"Administração":"Operação";
        var rows=await directory.Scope("menu-rede").AsNoTracking().Where(x=>!x.Archived).ToListAsync(ct);
        var result=new Dictionary<string,ChargingMenu>();
        foreach(var row in rows.Select(ExpansionDirectory.Read).Where(x=>x["perfil"]=="Todos" || x["perfil"]==profile)
            .OrderBy(x=>x["perfil"]==profile))
        {
            var path=row["destino"];
            result[path]=new(path,row["nome"],row["tipo"],decimal.ToInt32(decimal.Parse(row["ordem"],CultureInfo.InvariantCulture)),row["status"]=="Ativo");
        }
        return result;
    }

    private static DateOnly? Day(string? raw)
    {
        if(string.IsNullOrWhiteSpace(raw))return null;
        return DateOnly.TryParseExact(raw,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date)?
            date:throw new InvalidData("Confira as datas do filtro.");
    }

    internal static async Task<IQueryable<ExpansionRecord>> ApplyAsync(IQueryable<ExpansionRecord> query,string? search,ChargingOfficeFilter filter,CancellationToken ct)
    {
        var start=Day(filter.Start);
        var end=Day(filter.End);
        if(end<start)throw new InvalidData("O fim do período deve ser igual ou posterior ao início.");
        if(!string.IsNullOrWhiteSpace(filter.Status))query=query.Where(x=>x.State==filter.Status);
        if(string.IsNullOrWhiteSpace(search) && string.IsNullOrWhiteSpace(filter.Type) && string.IsNullOrWhiteSpace(filter.Language)
            && start==null && end==null)return query;
        var matches=new List<Guid>();
        foreach(var row in await query.AsNoTracking().ToListAsync(ct))
        {
            var values=ExpansionDirectory.Read(row);
            if(!string.IsNullOrWhiteSpace(filter.Type) && !string.Equals(values.GetValueOrDefault("tipo"),filter.Type,StringComparison.OrdinalIgnoreCase)
                || !string.IsNullOrWhiteSpace(filter.Language) && values.GetValueOrDefault("idioma")!=filter.Language)continue;
            if(start!=null || end!=null)
            {
                var day=ClimateAgenda.LocalDay(DateTimeOffset.Parse(values["criadoEm"],CultureInfo.InvariantCulture));
                if(day<start || day>end)continue;
            }
            if(!string.IsNullOrWhiteSpace(search) && !new[]{"nome","protocolo","contato","assunto","rotulo","versao","destino","codigo"}
                .Any(k=>CultureInfo.GetCultureInfo("pt-BR").CompareInfo.IndexOf(values.GetValueOrDefault(k,""),search,
                    CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)>=0))continue;
            matches.Add(row.Id);
        }
        return query.Where(row=>matches.Contains(row.Id));
    }

    public static async Task<(string[] Columns,List<string[]> Rows)> EquipmentAsync(
        ExpansionDirectory directory,string key,string? search,CancellationToken ct)
    {
        if(directory.Slug!="recarga" || key is not ("estacoes" or "conectores"))throw new MissingRecord();
        var resource=directory.Resolve(key);
        var query=directory.Scope(resource.Kind).AsNoTracking().Where(x=>!x.Archived);
        var term=search?.Trim();
        if(term?.Length>120)throw new InvalidData("A busca aceita até 120 caracteres.");
        if(!string.IsNullOrEmpty(term))query=query.Where(x=>x.Name.Contains(term));
        string[] keys=key=="estacoes"
            ? ["codigo","cidade","endereco","latitude","longitude","instrucoes"]
            : ["estacao","equipamento","modeloRede","tipo","corrente","potencia","tarifa","estadoOcpp","horarioEstadoOcpp"];
        var fields=resource.Fields.Where(x=>keys.Contains(x.Key)).ToArray();
        var rows=new List<string[]>();
        foreach(var row in await query.OrderByDescending(x=>x.Changed).ThenBy(x=>x.Id).ToListAsync(ct))
        {
            var values=ExpansionDirectory.Read(row);
            rows.Add([row.Id.ToString(),row.Name,row.State,..fields.Select(x=>values.GetValueOrDefault(x.Key,""))]);
        }
        return (["ID","Nome","Situação",..fields.Select(x=>x.Kind=="reference"?x.Label+" (ID)":x.Label)],rows);
    }

    public static async Task<List<string[]>> DictionaryAsync(ExpansionDirectory directory,string? search,ChargingOfficeFilter filter,CancellationToken ct)
    {
        if(directory.Slug!="recarga")throw new MissingRecord();
        directory.Resolve("dicionarios-rede");
        var query=await ApplyAsync(directory.Scope("dicionarios-rede").AsNoTracking().Where(x=>!x.Archived),search?.Trim(),filter,ct);
        var result=new List<string[]>();
        foreach(var row in await query.OrderBy(x=>x.Name).ToListAsync(ct))
        {
            var v=ExpansionDirectory.Read(row);
            foreach(var item in Rows(v,"termosRede"))
                result.Add([row.Id.ToString(),row.Name,v["tipo"],row.State,v["criadoEm"],item["codigo"],item["rotulo"],item["ordem"],item["status"]]);
        }
        return result;
    }
}
