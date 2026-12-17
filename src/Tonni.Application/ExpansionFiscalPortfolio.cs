using System.Globalization;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record FiscalCompany(Guid Id,string Name,string Document,int Entries,decimal Result,int Pending,int Late,
    int Score,string Situation,string[] Missing);
public sealed record FiscalPortfolio(string Month,string Search,string Filter,FiscalCompany[] Companies,int Page,int Total,
    int Ready,int Critical,int Attention,int Current);

public static partial class ExpansionAccountingViews
{
    public static async Task<FiscalPortfolio> PortfolioAsync(ExpansionDirectory directory,string key,string? month,string? search,
        string? status,int page,CancellationToken ct)
    {
        if (directory.Slug!="contabilidade" || key is not (FiscalBooks.Health or FiscalBooks.Setup)) throw new MissingRecord();
        directory.Resolve(key);
        directory.Resolve("empresas");
        var period=FiscalBooks.Month(month);
        var term=search?.Trim()??"";
        var readiness=key==FiscalBooks.Setup;
        var today=ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var clients=(await LoadAsync(directory,"empresas",ct)).Where(c=>Matches(term,c.Row.Name,c["cnpj"]));
        var results=new List<FiscalCompany>();
        var ledger=new Dictionary<string,(int Count,decimal Result)>();
        var pending=new Dictionary<string,int>();
        var late=new Dictionary<string,int>();
        if(!readiness)
        {
            foreach (var resource in new[]{"fiscal","obrigacoes","lancamentos","contas"}) directory.Resolve(resource);
            var nature=(await LoadAsync(directory,"contas",ct)).ToDictionary(a=>a.Id,a=>a["natureza"]);
            foreach (var group in (await LoadAsync(directory,"lancamentos",ct)).Where(x=>x["competencia"]==period &&
                         x.Row.State is "Contabilizado" or "Estornado" or "Contrapartida").GroupBy(x=>x["empresa"]))
                ledger[group.Key]=(group.Count(),-group.SelectMany(Postings)
                    .Where(p=>nature.GetValueOrDefault(p.Account) is "Receita" or "Despesa" or "Custo").Sum(p=>p.Net));
            pending=(await LoadAsync(directory,"fiscal",ct)).Where(n=>n["data"].StartsWith(period+"-",StringComparison.Ordinal)
                && n["lancamentoFiscal"]=="").GroupBy(n=>n["empresa"]).ToDictionary(g=>g.Key,g=>g.Count());
            late=(await LoadAsync(directory,"obrigacoes",ct)).Where(o=>o.Row.State!="Concluído" && o["competencia"]==period &&
                DateOnly.TryParseExact(o["data"],"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var due) && due<today)
                .GroupBy(o=>o["empresa"]).ToDictionary(g=>g.Key,g=>g.Count());
        }
        foreach(var client in clients)
        {
            var missing=new List<string>();
            var digits=string.Concat(client["cnpj"].Where(char.IsAsciiDigit));
            if(digits.Length!=14 || digits.Distinct().Count()==1) missing.Add("CNPJ");
            if(client["municipal"]=="") missing.Add("Inscrição municipal");
            if(new[]{"cep","logradouro","numero","bairro","cidade","uf"}.Any(k=>client[k]=="")
                || client["cep"].Count(char.IsAsciiDigit)!=8 || client["uf"].Length!=2) missing.Add("Endereço completo");
            if(client["regime"]=="") missing.Add("Regime tributário");
            if(client["certificadoA1"]!="Ativo" || !DateOnly.TryParseExact(client["validadeA1"],"yyyy-MM-dd",
                CultureInfo.InvariantCulture,DateTimeStyles.None,out var expiry) || expiry<today) missing.Add("A1 ativo com validade vigente");
            var (count,result)=ledger.GetValueOrDefault(client.Id);
            var invoices=pending.GetValueOrDefault(client.Id);
            var overdue=late.GetValueOrDefault(client.Id);
            var score=readiness ? 100-missing.Count*20 : Math.Max(0,100-Math.Min(5,overdue)*20-Math.Min(20,invoices)*5);
            var situation=readiness ? (missing.Count==0?"Conferido":"Pendente")
                : overdue>0?"Crítico":invoices>0 || count==0?"Atenção":"Em dia";
            results.Add(new(client.Row.Id,client.Row.Name,client["cnpj"],count,result,invoices,overdue,score,situation,missing.ToArray()));
        }
        var filtered=results.Where(c=>string.IsNullOrEmpty(status) || c.Situation==status)
            .OrderByDescending(c=>c.Late>0).ThenBy(c=>c.Score).ThenByDescending(c=>c.Late).ThenByDescending(c=>c.Pending)
            .ThenBy(c=>c.Name).ThenBy(c=>c.Id).ToArray();
        page=Math.Clamp(page,1,Math.Max(1,(filtered.Length+23)/24));
        return new(period,term,status??"",filtered.Skip((page-1)*24).Take(24).ToArray(),page,filtered.Length,
            results.Count(r=>r.Missing.Length==0),results.Count(r=>r.Situation=="Crítico"),
            results.Count(r=>r.Situation=="Atenção"),results.Count(r=>r.Situation=="Em dia"));
    }
}
