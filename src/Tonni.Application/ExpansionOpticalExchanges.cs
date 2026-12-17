using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

// O débito é positivo. Uma restituição aparece como valor negativo e preserva o uso original.
public sealed record OpticalExchangeUse(string Date, Guid Sale, decimal Amount)
{
    public static List<OpticalExchangeUse> Read(IReadOnlyDictionary<string,string> values) =>
        values.TryGetValue("usos",out var history) ? JsonSerializer.Deserialize<List<OpticalExchangeUse>>(history) ?? [] : [];
}

public sealed record OpticalExchangeFilter(string? Status=null, string? Period=null, string? Start=null, string? End=null)
{
    internal static string CurrentState(ExpansionRecord row)
    {
        if (row.State is not ("Disponível" or "Parcialmente utilizado")) return row.State;
        var fields=ExpansionDirectory.Read(row);
        var due=fields.GetValueOrDefault(row.Kind=="trocas"?"prazo":"validade");
        return DateOnly.TryParseExact(due,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date)
            && date<DateOnly.FromDateTime(DateTime.Today) ? "Vencido" : row.State;
    }

    internal async Task<IQueryable<ExpansionRecord>> ApplyAsync(IQueryable<ExpansionRecord> source,CancellationToken ct)
    {
        if (Period is not (null or "" or "troca" or "uso")) throw new InvalidData("Escolha a data de troca ou de utilização.");
        static string Limit(string? text,string fallback) => string.IsNullOrEmpty(text) ? fallback :
            DateOnly.TryParseExact(text,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _) ? text :
            throw new InvalidData("Informe uma data válida para o período de trocas.");
        var from=Limit(Start,"0001-01-01");
        var to=Limit(End,"9999-12-31");
        if (string.CompareOrdinal(from,to)>0) throw new InvalidData("A data inicial deve ser anterior ou igual à final.");
        var query=Status switch
        {
            null or "" or "apagado"=>source,
            "rascunho"=>source.Where(row=>row.State=="Rascunho"),
            "utilizado"=>source.Where(row=>row.State=="Usado" || row.State=="Parcialmente utilizado"),
            "parcial"=>source.Where(row=>row.State=="Parcialmente utilizado"),
            "disponivel"=>source.Where(row=>row.State=="Disponível"),
            "inutilizado"=>source.Where(row=>row.State=="Inutilizado"),
            "vencido"=>source.Where(row=>row.State=="Vencido" || row.State=="Disponível" || row.State=="Parcialmente utilizado"),
            _=>throw new InvalidData("Escolha uma situação de crédito válida.")
        };
        var byDate=Period=="uso" || !string.IsNullOrEmpty(Start) || !string.IsNullOrEmpty(End);
        var byExpiry=Status is "vencido" or "disponivel" or "parcial" or "utilizado";
        if (!byDate && !byExpiry) return query;
        bool InRange(string? date) => date?.Length==10 && string.CompareOrdinal(from,date)<=0 && string.CompareOrdinal(date,to)<=0;
        // Os eventos ficam no histórico da troca. Filtrar antes de contar e paginar, sempre no escopo da filial.
        var ids=new List<Guid>();
        await foreach(var row in query.AsAsyncEnumerable().WithCancellation(ct))
        {
            if (byExpiry && (Status=="vencido")!=(CurrentState(row)=="Vencido")) continue;
            if (!byDate) { ids.Add(row.Id); continue; }
            var fields=ExpansionDirectory.Read(row);
            if (Period=="uso" ? OpticalExchangeUse.Read(fields).Any(use=>use.Amount>0 && InRange(use.Date))
                : InRange(fields.GetValueOrDefault("data"))) ids.Add(row.Id);
        }
        return query.Where(row=>ids.Contains(row.Id));
    }
}
