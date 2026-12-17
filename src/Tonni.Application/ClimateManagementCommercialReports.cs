using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ClimateManagementReports
{
    private async Task<Content> QuotesAsync(ClimateManagementFilter filter, DateOnly today, bool open, bool export, CancellationToken ct)
    {
        var quoteRows = Local(db.ClimateQuotes);
        if (filter.Client.HasValue) quoteRows = quoteRows.Where(row => row.ClientUnitId == filter.Client);
        if (filter.Search is { Length: > 0 } term)
        {
            var code = RecordCode.Parse(term, ClimateCommercial.QuotePrefix);
            quoteRows = quoteRows.Where(row => row.Number == code || row.Title.Contains(term) || row.Client.Contains(term));
        }
        if (open)
        {
            var first = today.AddDays(-filter.Days!.Value);
            var last = today.AddDays(filter.Days.Value);
            quoteRows = quoteRows.Where(row => row.Status == ClimateCommercial.Draft ||
                row.Status == ClimateCommercial.Presented && row.ValidUntil >= first && row.ValidUntil <= last);
        }
        else
        {
            var start = ClimateAgenda.StartOfLocalDay(filter.From!.Value);
            var end = ClimateAgenda.StartOfLocalDay(filter.To!.Value.AddDays(1));
            quoteRows = quoteRows.Where(row => row.Created >= start && row.Created < end);
        }

        var query = quoteRows.Select(row => new
        {
            row.Id, row.Number, row.Title, row.Client, row.Created, row.ValidUntil, row.Total,
            Status = !open || row.Status == ClimateCommercial.Draft ? row.Status :
                row.ValidUntil < today ? "Vencido" : row.ValidUntil == today ? "Vence hoje" : "A vencer"
        });
        if (filter.Status is not null) query = query.Where(row => row.Status == filter.Status);
        var summary = await query.GroupBy(row => row.Status).Select(group => new
            { Status = group.Key, Count = group.Count(), Amount = group.Sum(row => row.Total) }).ToArrayAsync(ct);
        var total = summary.Sum(item => item.Count);
        int Count(string status) => summary.Where(row => row.Status == status).Sum(row => row.Count);
        var metrics = new List<ClimateManagementMetric> { new("Orçamentos", total), new("Valor total", summary.Sum(row => row.Amount), Money) };
        if (open)
        {
            foreach (var status in OpenQuoteStates) metrics.Add(new(status, Count(status)));
        }
        else
        {
            var approved = Count(ClimateCommercial.Approved) + Count(ClimateCommercial.Converted);
            var refused = Count(ClimateCommercial.Rejected);
            metrics.Add(new("Aprovados ou convertidos", approved));
            metrics.Add(new("Recusados", refused));
            metrics.Add(new("Taxa de aprovação", approved + refused > 0 ? decimal.Round(100m * approved / (approved + refused), 1) : null, Percentage));
        }

        var ordered = open ? query.OrderBy(row => row.ValidUntil).ThenByDescending(row => row.Number)
            : query.OrderByDescending(row => row.Created).ThenByDescending(row => row.Number);
        var slice = await SliceAsync(ordered, total, filter.Page, export, ct);
        return new(total, slice.Page, [new("Orçamento"), new("Título"), new("Cliente"), new("Criado em", Date),
            new("Validade", Date), new("Situação"), new("Valor", Money)],
            slice.Rows.Select(row => new ClimateManagementRow($"/orcamentos/{row.Id:D}",
                [Cell(RecordCode.Format(row.Number, ClimateCommercial.QuotePrefix)), Cell(row.Title), Cell(row.Client),
                    Cell(LocalDay(row.Created)), Cell(row.ValidUntil), Cell(row.Status), Cell(row.Total)])).ToArray(), metrics.ToArray());
    }
}
