using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ExpansionReportRow(string Label, decimal In, decimal Out, decimal Balance);

public static class ExpansionReports
{
    public static async Task<IReadOnlyList<ExpansionReportRow>?> ReadAsync(ExpansionDirectory directory,
        ExpansionResource resource, CancellationToken ct)
    {
        if (directory.Slug == "contabilidade" && resource.Key is "razao" or "balancete" or "dre" or "diario")
            return (await ExpansionAccountingViews.ReadAsync(directory,resource.Key,new(),ct)).Report;
        if (directory.Slug == "logistica" && resource.Key == "relatorio")
        {
            var positions = await directory.Scope("lotes").AsNoTracking().Where(row => !row.Archived).ToListAsync(ct);
            return positions.Select(item =>
            {
                var values = ExpansionDirectory.Read(item);
                return new ExpansionReportRow(item.Name, Number(values,"fisico"), Number(values,"reservado"), Number(values,"saldo"));
            }).ToArray();
        }
        if (directory.Slug != "oticas" || resource.Key is not ("relatorio-estoque" or "fluxo-financeiro" or "extrato-financeiro"))
            return null;
        if (resource.Key == "relatorio-estoque")
        {
            var stock = await directory.Scope("estoque").AsNoTracking().Where(row => !row.Archived).ToListAsync(ct);
            return stock.Select(item =>
            {
                var values = ExpansionDirectory.Read(item);
                return new ExpansionReportRow(item.Name, Number(values,"fisico"), Number(values,"reservado"), Number(values,"disponivel"));
            }).ToArray();
        }
        var cash = await directory.Scope("caixa").AsNoTracking().Where(row => row.State == "Confirmado" && !row.Archived).ToListAsync(ct);
        return cash.Select(item => (item.Name, Data: ExpansionDirectory.Read(item))).Select(item =>
        {
            var amount = Number(item.Data,"valor");
            var incoming = item.Data.GetValueOrDefault("tipo") == "Entrada";
            return new ExpansionReportRow(item.Name, incoming ? amount : 0m, incoming ? 0m : amount, incoming ? amount : -amount);
        }).ToArray();
    }


    private static decimal Number(Dictionary<string,string> row, string field) =>
        decimal.TryParse(row.GetValueOrDefault(field), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : 0m;
}
