using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed partial class ExpansionWorkflow
{
    private static void RenewDepositorLink(Dictionary<string,string> data)
    {
        Need(DateOnly.TryParseExact(data.GetValueOrDefault("validade"),"yyyy-MM-dd",out var day)
            && day>=ClimateAgenda.LocalDay(DateTimeOffset.UtcNow),"Informe uma validade de hoje em diante para o portal.");
        data["chavePortal"]=Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        data["codigo"]=Convert.ToHexString(RandomNumberGenerator.GetBytes(5));
        data["acessos"]="0";
        data.Remove("ultimaConsulta");
    }

    private async Task SaveOfficeSettingsAsync(ExpansionRecord row,Dictionary<string,string> data,bool editing,CancellationToken ct)
    {
        row.State=data["status"];
        if(row.Kind==DepositorPortal.Key)
        {
            Need(!editing || Read(row)["depositante"]==data["depositante"],"Para trocar o depositante, desative o acesso e crie outro.");
            if(row.State=="Ativo")RenewDepositorLink(data);
            else if(editing)
            {
                foreach(var key in new[]{"codigo","acessos","ultimaConsulta"})
                    if(Read(row).TryGetValue(key,out var value))data[key]=value;
            }
            return;
        }
        if(row.State=="Ativo")
            Need(!await directory.Scope(row.Kind).AnyAsync(x=>!x.Archived && x.Id!=row.Id && x.State=="Ativo",ct),
                "A filial já possui uma configuração ativa. Edite a atual ou desative-a.");
        if(row.Kind=="preferencias-frota")
        {
            data["formatos"]="Português do Brasil · dd/MM/aaaa · R$ · km";
            return;
        }
        string Digits(string key,int length)
        {
            var raw=data[key];
            var digits=string.Concat(raw.Where(char.IsAsciiDigit));
            Need(raw.All(c=>char.IsAsciiDigit(c)||" .-/".Contains(c)) && digits.Length==length,
                $"Confira {key.ToUpperInvariant()}. Informe {length} dígitos.");
            return digits;
        }
        data["cnpj"]=Digits("cnpj",14);
        if(data.ContainsKey("cep"))data["cep"]=Digits("cep",8);
        Need(Value(data,"municipal").Length<=15 && Value(data,"estadual").Length<=14,
            "Use até 15 caracteres para a inscrição municipal e 14 para a estadual.");
    }
}

// Os dados de origem continuam em litros e quilômetros para manter comparáveis os ciclos lançados.
internal sealed record FleetUnits(string Unit,decimal Liters,bool PerHundred,int Days,decimal Distance)
{
    private static readonly CultureInfo Culture=CultureInfo.GetCultureInfo("pt-BR");
    public string Volume(decimal liters)=>(liters/Liters).ToString("N2",Culture)+" "+Unit;
    public string Efficiency(decimal kmPerLiter)=>kmPerLiter<=0?"Sem ciclo completo":PerHundred
        ?(100m/kmPerLiter/Liters).ToString("N2",Culture)+" "+Unit+"/100 km"
        :(kmPerLiter*Liters).ToString("N2",Culture)+" km/"+Unit;
    public static async Task<FleetUnits> LoadAsync(ExpansionDirectory d,CancellationToken ct)
    {
        var row=await d.Scope("preferencias-frota").AsNoTracking().SingleOrDefaultAsync(x=>!x.Archived&&x.State=="Ativo",ct);
        if(row==null)return new("L",1m,false,30,0);
        var data=ExpansionDirectory.Read(row);
        var (unit,liters)=data["unidade"] switch {
            "Galão americano"=>("gal US",3.785411784m),"Galão imperial"=>("gal imp",4.54609m),_=>("L",1m)};
        return new(unit,liters,data["media"]=="Unidades por 100 km",
            decimal.ToInt32(decimal.Parse(data["dias"],CultureInfo.InvariantCulture)),decimal.Parse(data["distancia"],CultureInfo.InvariantCulture));
    }
}
