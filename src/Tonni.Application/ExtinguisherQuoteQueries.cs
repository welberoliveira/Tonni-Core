using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class WorkService
{
    internal async Task<WorkshopQuerySection> ExtinguisherQuotesAsync(string? search, DateOnly? from, DateOnly? to,
        bool pending, int page, int size, CancellationToken ct)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        const string key = "orcamentos";
        RequireStage(product.StageOf(key)!);
        var orders = Visible().AsNoTracking().Where(row => !row.Archived);
        if (pending)
            orders = orders.Where(row => row.Closed == null).Where(AtStages(await LayoutsAsync(ct), stage => stage.Key == key));
        var scoped = from order in orders
                     join unit in db.ClientUnits.AsNoTracking() on order.ClientUnitId equals unit.Id
                     join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                     select new { Order = order, Client = client.Name };
        if (!string.IsNullOrEmpty(search))
        {
            var code = RecordCode.Parse(search, RecordCode.OrderPrefix).GetValueOrDefault();
            scoped = scoped.Where(row => row.Order.SequenceNumber == code || row.Order.Title.Contains(search) || row.Client.Contains(search));
        }

        var events = db.WorkEvents.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
            && row.Stage == key && !row.Clinical && !row.Held);
        var latest = events.Where(row => !events.Any(other => other.OrderId == row.OrderId && other.ResultVersion > row.ResultVersion));
        var timeline = pending
            ? scoped.Select(row => new { row.Order, row.Client, Day = row.Order.Due, Values = (string?)null })
            : from row in scoped join entry in latest on row.Order.Id equals entry.OrderId
              select new { row.Order, row.Client, Day = entry.Created, Values = (string?)entry.Values };
        if (from is DateOnly first)
        {
            var minimum = ClimateAgenda.At(first, TimeOnly.MinValue);
            timeline = timeline.Where(row => row.Day >= minimum);
        }
        if (to is DateOnly last && last != DateOnly.MaxValue)
        {
            var maximum = ClimateAgenda.At(last.AddDays(1), TimeOnly.MinValue);
            timeline = timeline.Where(row => row.Day < maximum);
        }
        var count = await timeline.CountAsync(ct);
        var result = await timeline.OrderByDescending(row => row.Day).ThenByDescending(row => row.Order.SequenceNumber)
            .Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        security.Log(Guid.Empty, "oficina.consulta_orcamentos");
        await db.SaveChangesAsync(ct);
        var rows = result.Select(row => new WorkshopQueryRow(row.Order.Number, row.Order.Title, row.Client,
            ClimateAgenda.LocalDay(row.Day), pending ? "Na etapa de orçamento" : "Orçamento registrado", QuoteValue(row.Values),
            null, $"/operacao/{key}/{row.Order.Id:D}")).ToArray();
        return new(pending ? "Ordens na etapa de orçamento" : "Orçamentos registrados", "ordens",
            pending ? "Prazo de atendimento" : "Data do registro", from, to, count, rows, $"/operacao/{key}",
            new() { ["registradas"] = pending ? "false" : "true", ["q"] = search });
    }

    private static decimal? QuoteValue(string? values) => values is not null
        && decimal.TryParse(Parse(values).GetValueOrDefault("valor"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
        ? amount : null;
}
