using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record LawAccountLine(string Id,string Name,decimal Opening,decimal Incoming,decimal Outgoing)
{
    public decimal Balance=>Opening+Incoming-Outgoing;
}

public sealed record LawMovement(string Id,string Day,string Account,string Name,string Category,decimal Amount);
public sealed record LawMonth(string Company,string Code,string Document,string Accountant,string Email,
    LawAccountLine[] Accounts,LawMovement[] Lines,int ConfigVersion)
{
    public static LawMonth From(IReadOnlyDictionary<string,string> data)=>
        JsonSerializer.Deserialize<LawMonth>(data["planilha"])??throw new InvalidData("Gere a prévia do mês.");

    internal static Dictionary<string,string>[] Rules(IReadOnlyDictionary<string,string> data) =>
        !data.TryGetValue("regrasMes",out var json)?[]:JsonSerializer.Deserialize<Dictionary<string,string>[]>(json)??[];
}

internal sealed partial class ExpansionWorkflow
{
    // Um mês fechado fixa o saldo acumulado. Datas anteriores também alterariam esse saldo.
    private async Task CheckLawMonthAsync(string date,CancellationToken ct,Guid? except=null)
    {
        var month=date[..7];
        var closed=await directory.Scope("fechamento-escritorio").AsNoTracking()
            .Where(r=>!r.Archived && r.State=="Fechado").ToListAsync(ct);
        Need(!closed.Any(r=>r.Id!=except && string.CompareOrdinal(Read(r)["competencia"],month)>=0),
            "Esta data afeta uma competência fechada. Reabra os meses a partir do mais recente.");
    }

    private async Task PrepareStatementAsync(Dictionary<string,string> data,CancellationToken ct)
    {
        var period=data["competencia"];
        var settings=await RefAsync("config-fechamento",data,"configuracao",ct);
        Need(settings.State=="Ativo","Selecione uma configuração ativa para o fechamento.");
        var config=Read(settings);
        var rules=LawMonth.Rules(config);
        var accounts=await directory.Scope("contas-escritorio").AsNoTracking().Where(r=>!r.Archived)
            .OrderBy(r=>r.Name).ThenBy(r=>r.Id).ToListAsync(ct);
        var balances=new Dictionary<string,LawAccountLine> { [""]=new("","Caixa geral",0,0,0) };
        foreach(var account in accounts)
        {
            var info=Read(account);
            if(string.CompareOrdinal(info["inicio"][..7],period)>0)continue;
            var id=account.Id.ToString();
            balances[id]=new(id,account.Name,Number(info,"inicial"),0,0);
        }
        var source=await directory.Scope("caixa").AsNoTracking().Where(x=>!x.Archived &&
            (x.State=="Confirmado" || x.State=="Estornado" || x.State=="Contrapartida")).ToListAsync(ct);
        var items=new List<LawMovement>();
        foreach(var record in source)
        {
            var values=Read(record);
            var comparison=string.CompareOrdinal(values["data"][..7],period);
            if(comparison>0)continue;
            var id=Value(values,"contaEscritorio");
            if(!balances.TryGetValue(id,out var current))throw new InvalidData("Confira a conta do lançamento "+record.Name+".");
            var amount=Number(values,"valor")*(values["tipo"]=="Entrada"?1:-1);
            if(comparison<0)
            {
                balances[id]=current with {Opening=current.Opening+amount};
                continue;
            }
            balances[id]=amount>=0?current with {Incoming=current.Incoming+amount}:current with {Outgoing=current.Outgoing-amount};
            var match=rules.FirstOrDefault(rule=>record.Name.Contains(rule["padrao"],StringComparison.OrdinalIgnoreCase));
            items.Add(new(record.Id.ToString(),values["data"],current.Name,record.Name,match?["categoria"]??values["tipo"],amount));
        }
        var rows=balances.Values.ToArray();
        data["planilha"]=JsonSerializer.Serialize(new LawMonth(config["nome"],config["sigla"],Value(config,"cnpj"),
            config["contador"],config["email"],rows,items.OrderBy(r=>r.Day,StringComparer.Ordinal)
                .ThenBy(r=>r.Id,StringComparer.Ordinal).ToArray(),settings.Version));
        data["contador"]=config["contador"];
        data["email"]=config["email"];
        data["inicial"]=Format(rows.Sum(r=>r.Opening));
        data["entradas"]=Format(rows.Sum(r=>r.Incoming));
        data["saidas"]=Format(rows.Sum(r=>r.Outgoing));
        var total=rows.Sum(r=>r.Balance);
        data["saldo"]=Format(total);
        data["diferenca"]=Format(Number(data,"extrato")-total);
    }

    private async Task ToggleLawMonthAsync(ExpansionRecord row,Dictionary<string,string> data,string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        await CheckLawMonthAsync(data["competencia"],ct,row.Id);
        if(action=="reabrir-mes")
        {
            data["motivo"]=fields["motivo"];
            row.State="Rascunho";
            return;
        }
        var preview=new Dictionary<string,string>(data);
        await PrepareStatementAsync(preview,ct);
        Need(preview["planilha"]==data["planilha"],"Os dados mudaram. Edite e salve o rascunho para atualizar a prévia.");
        Need(Number(preview,"diferenca")==0,"O saldo do extrato diverge da soma das contas. Confira os lançamentos.");
        row.State="Fechado";
    }
}
