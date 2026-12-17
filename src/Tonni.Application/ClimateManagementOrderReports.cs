using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ClimateManagementReports
{
    private IQueryable<WorkOrder> Orders => work.Visible().AsNoTracking();
    private bool Finance => access.Unit.Can(Permission.Finance);

    private IQueryable<WorkOrder> CompletedOrders(ClimateManagementFilter filter)
    {
        var from = ClimateAgenda.StartOfLocalDay(filter.From!.Value);
        var to = ClimateAgenda.StartOfLocalDay(filter.To!.Value.AddDays(1));
        return Orders.Where(order => order.Closed >= from && order.Closed < to);
    }

    private IQueryable<ClientRow> Clients(ClimateManagementFilter filter)
    {
        var clients = companies.ClientRows();
        return filter.Client.HasValue ? clients.Where(row => row.LocalId == filter.Client) : clients;
    }

    private async Task<Content> OrdersAsync(ClimateManagementFilter filter, DateOnly today, bool completed, bool export, CancellationToken ct)
    {
        var start = WorkService.StartOfDueDay(today);
        var tomorrow = WorkService.StartOfDueDay(today.AddDays(1));
        var orders = completed ? CompletedOrders(filter) : Orders.Where(order => order.Closed == null && !order.Archived);
        if (!completed)
        {
            var end = WorkService.StartOfDueDay(today.AddDays(filter.Days!.Value + 1));
            orders = orders.Where(order => order.Due < end);
        }

        var term = filter.Search ?? "";
        var code = RecordCode.Parse(term, RecordCode.OrderPrefix);
        var finance = Finance && completed;
        var query = from order in orders
                    join client in Clients(filter) on order.ClientUnitId equals client.LocalId
                    where term == "" || order.SequenceNumber == code || order.Title.Contains(term) || client.Name.Contains(term)
                    select new
                    {
                        order.Id, order.SequenceNumber, order.Title, Client = client.Name, order.Closed, order.Due,
                        Amount = finance ? order.Amount : (decimal?)null,
                        Status = completed ? "Concluída" : order.Due < start ? "Atrasada" : order.Due < tomorrow ? "Vence hoje" : "Próximos dias"
                    };
        if (filter.Status is not null) query = query.Where(row => row.Status == filter.Status);
        var groups = await query.GroupBy(row => row.Status).Select(group => new
            { Status = group.Key, Count = group.Count(), Amount = group.Sum(row => row.Amount) }).ToArrayAsync(ct);
        var total = groups.Sum(row => row.Count);
        var metrics = new List<ClimateManagementMetric> { new(completed ? "Ordens concluídas" : "Ordens em aberto", total) };
        if (finance) metrics.Add(new("Valor dos serviços", groups.Sum(row => row.Amount), Money));
        if (!completed)
            foreach (var status in BacklogStates)
                metrics.Add(new(status, groups.Where(row => row.Status == status).Sum(row => row.Count)));

        var ordered = completed ? query.OrderByDescending(row => row.Closed).ThenByDescending(row => row.SequenceNumber)
            : query.OrderBy(row => row.Due).ThenBy(row => row.SequenceNumber);
        var slice = await SliceAsync(ordered, total, filter.Page, export, ct);
        var columns = new List<ClimateManagementColumn> { new("Ordem"), new("Título"), new("Cliente"),
            new(completed ? "Conclusão" : "Prazo", Date), new("Situação") };
        if (finance) columns.Add(new("Valor", Money));
        var rows = slice.Rows.Select(row =>
        {
            var cells = new List<ClimateManagementCell> { Cell(RecordCode.Format(row.SequenceNumber, RecordCode.OrderPrefix)),
                Cell(row.Title), Cell(row.Client), Cell(completed ? LocalDay(row.Closed) : WorkService.DueDay(row.Due)), Cell(row.Status) };
            if (finance) cells.Add(Cell(row.Amount));
            return new ClimateManagementRow($"/ordens/{row.Id:D}", cells.ToArray());
        }).ToArray();
        return new(total, slice.Page, columns.ToArray(), rows, metrics.ToArray());
    }

    private async Task<Content> RankingAsync(ClimateManagementFilter filter, bool export, CancellationToken ct)
    {
        var term = filter.Search ?? "";
        var totals = CompletedOrders(filter).GroupBy(order => order.ClientUnitId).Select(group => new
            { Client = group.Key, Count = group.Count(), Last = group.Max(order => order.Closed) });
        var query = from customer in Clients(filter)
                    join total in totals on customer.LocalId equals total.Client
                    where term == "" || customer.Name.Contains(term)
                    select new { customer.LocalId, customer.Name, total.Count, total.Last };
        var count = await query.CountAsync(ct);
        var slice = await SliceAsync(query.OrderByDescending(row => row.Count).ThenByDescending(row => row.Last)
            .ThenBy(row => row.Name).ThenBy(row => row.LocalId), count, filter.Page, export, ct);
        return new(count, slice.Page, [new("Posição", Number), new("Cliente"), new("Serviços realizados", Number), new("Última conclusão", Date)],
            slice.Rows.Select((row, index) => new ClimateManagementRow($"/clientes/{row.LocalId:D}",
                [Cell((slice.Page - 1) * PageSize + index + 1), Cell(row.Name), Cell(row.Count), Cell(LocalDay(row.Last))])).ToArray(),
            [new("Clientes atendidos", count), new("Serviços realizados", await query.SumAsync(row => (int?)row.Count, ct) ?? 0)]);
    }

    private async Task<Content> InactiveAsync(ClimateManagementFilter filter, DateOnly today, bool export, CancellationToken ct)
    {
        var term = filter.Search ?? "";
        var since = ClimateAgenda.StartOfLocalDay(today.AddDays(-filter.Days!.Value));
        var end = ClimateAgenda.StartOfLocalDay(today.AddDays(1));
        var history = Orders.Where(order => order.Closed < end).GroupBy(order => order.ClientUnitId)
            .Select(group => new { Client = group.Key, Day = group.Max(row => row.Closed) });
        var query = from client in Clients(filter)
                    join service in history on client.LocalId equals service.Client into matches
                    from last in matches.DefaultIfEmpty()
                    where client.Active && (term == "" || client.Name.Contains(term)) && (last.Day == null || last.Day < since)
                    select new { client.LocalId, client.Name, Last = last.Day,
                        Status = last.Day == null ? "Sem serviço concluído" : "Atendimento antigo" };
        if (filter.Status is not null) query = query.Where(row => row.Status == filter.Status);
        var groups = await query.GroupBy(row => row.Status).Select(group => new { Status = group.Key, Count = group.Count() }).ToArrayAsync(ct);
        var total = groups.Sum(row => row.Count);
        var slice = await SliceAsync(query.OrderBy(row => row.Last).ThenBy(row => row.Name).ThenBy(row => row.LocalId),
            total, filter.Page, export, ct);
        return new(total, slice.Page, [new("Cliente"), new("Última conclusão", Date), new("Dias sem atendimento", Number), new("Situação")],
            slice.Rows.Select(row =>
            {
                var last = LocalDay(row.Last);
                return new ClimateManagementRow($"/clientes/{row.LocalId:D}", [Cell(row.Name), Cell(last),
                    Cell(last.HasValue ? today.DayNumber - last.Value.DayNumber : (decimal?)null), Cell(row.Status)]);
            }).ToArray(), InactivityStates.Select(status => new ClimateManagementMetric(status,
                groups.Where(row => row.Status == status).Sum(row => row.Count))).ToArray());
    }
}
