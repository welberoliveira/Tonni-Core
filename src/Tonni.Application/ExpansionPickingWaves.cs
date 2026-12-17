using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaveOrderLine(Guid Id, string Name, string Date, Guid LotId, string Product, string Lot, string Location,
    string Depositor, decimal Quantity, string State, string? Counted);
public sealed record WaveOrderPage(IReadOnlyList<WaveOrderLine> Rows, bool HasMore);
public sealed record WaveDiscrepancy(Guid Order, string Name, string Expected, string Counted, string Reason, DateTimeOffset At);
public sealed record WaveLotLine(Guid LotId, string Product, string Lot, string Location, string Depositor, decimal Quantity, int Orders);
public sealed record WaveView(IReadOnlyList<WaveOrderLine> Orders, IReadOnlyList<WaveDiscrepancy> Discrepancies)
{
    public IReadOnlyList<WaveLotLine> Picking => Orders
        .GroupBy(line => (line.LotId, line.Product, line.Lot, line.Location, line.Depositor))
        .OrderBy(group => group.Key.Location).ThenBy(group => group.Key.Product).ThenBy(group => group.Key.Lot)
        .Select(group => new WaveLotLine(group.Key.LotId, group.Key.Product, group.Key.Lot, group.Key.Location,
            group.Key.Depositor, group.Sum(line => line.Quantity), group.Count())).ToArray();
}

public static class ExpansionPickingWaves
{
    internal const string PendingOrder = "Aguardando separação";
    internal const string InWave = "Em onda";
    internal const string CheckedOrder = "Conferido na onda";

    public static Guid[] OrderIds(IReadOnlyDictionary<string, string> fields) =>
        fields.TryGetValue("pedidosOnda", out var value)
            ? (JsonSerializer.Deserialize<List<Dictionary<string, string>>>(value) ?? [])
                .Select(row => Guid.Parse(row["pedido"])).ToArray() : [];

    public static async Task<WaveOrderPage> CandidatesAsync(ExpansionDirectory directory, string? search, int page, CancellationToken ct)
    {
        directory.Resolve("ondas");
        const int size = 25;
        page = Math.Clamp(page, 1, 10000);
        var term = search?.Trim();
        if (term?.Length > 120) throw new InvalidData("A busca aceita até 120 caracteres.");
        var query = directory.Scope("pedidos").AsNoTracking().Where(row => !row.Archived && row.State == PendingOrder);
        if (!string.IsNullOrEmpty(term)) query = query.Where(row => row.Name.Contains(term));
        var rows = await query.OrderByDescending(row => row.Changed).ThenBy(row => row.Id)
            .Skip((page - 1) * size).Take(size + 1).ToListAsync(ct);
        return new(await DescribeAsync(directory, rows.Take(size).ToArray(), ct), rows.Count > size);
    }

    public static async Task<WaveView> ReadAsync(ExpansionDirectory directory, Guid id, CancellationToken ct)
    {
        directory.Resolve("ondas");
        var wave = await directory.Scope("ondas").AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var data = ExpansionDirectory.Read(wave);
        var lines = data.TryGetValue("historicoPedidos", out var saved)
            ? JsonSerializer.Deserialize<WaveOrderLine[]>(saved) ?? []
            : await DescribeAsync(directory, await OrdersAsync(directory, data, ct, tracked: false), ct);
        if (saved is not null && !directory.Access.Unit.Can(Permission.Clients))
            lines = lines.Select(line => line with { Depositor = "—" }).ToArray();
        var waveId = wave.Id.ToString();
        var issues = await directory.Scope("divergencias-onda").AsNoTracking()
            .Where(row => !row.Archived && row.Data.Contains(waveId)).OrderByDescending(row => row.Changed).Take(100).ToListAsync(ct);
        return new(lines, issues.Select(row => (Row: row, Data: ExpansionDirectory.Read(row)))
            .Where(item => item.Data.GetValueOrDefault("onda") == waveId).Select(item => new WaveDiscrepancy(
                Guid.Parse(item.Data["pedido"]), item.Row.Name, item.Data["esperado"], item.Data["confirmado"], item.Data["motivo"], item.Row.Changed)).ToArray());
    }

    internal static async Task<ExpansionRecord[]> OrdersAsync(ExpansionDirectory directory, Dictionary<string, string> data,
        CancellationToken ct, bool tracked = true)
    {
        var ids = OrderIds(data);
        var query = directory.Scope("pedidos").Where(row => !row.Archived && ids.Contains(row.Id));
        var rows = await (tracked ? query : query.AsNoTracking()).ToDictionaryAsync(row => row.Id, ct);
        return ids.Where(rows.ContainsKey).Select(id => rows[id]).ToArray();
    }

    internal static async Task<IReadOnlyList<WaveOrderLine>> DescribeAsync(ExpansionDirectory directory,
        IReadOnlyList<ExpansionRecord> orders, CancellationToken ct)
    {
        var entries = orders.Select(order => (Order: order, Data: ExpansionDirectory.Read(order))).ToArray();
        var lotIds = entries.Select(entry => Guid.Parse(entry.Data["lote"])).Distinct().ToArray();
        var lots = await directory.Scope("lotes").AsNoTracking().Where(row => lotIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => new { row.Name, Data = ExpansionDirectory.Read(row) }, ct);
        var depositorIds = lots.Values.Select(lot => Guid.Parse(lot.Data["depositante"])).Distinct().ToArray();
        var depositors = directory.Access.Unit.Can(Permission.Clients)
            ? await directory.Scope("depositantes").AsNoTracking().Where(row => depositorIds.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => row.Name, ct) : [];
        return entries.Select(entry =>
        {
            var lotId = Guid.Parse(entry.Data["lote"]);
            var lot = lots.GetValueOrDefault(lotId);
            var depositor = lot?.Data.GetValueOrDefault("depositante") is { } key ? depositors.GetValueOrDefault(Guid.Parse(key)) : null;
            return new WaveOrderLine(entry.Order.Id, entry.Order.Name, entry.Data["data"], lotId, lot?.Name ?? "—",
                lot?.Data.GetValueOrDefault("lote") ?? "—", lot?.Data.GetValueOrDefault("local") ?? "—", depositor ?? "—",
                decimal.Parse(entry.Data["quantidade"], System.Globalization.CultureInfo.InvariantCulture), entry.Order.State,
                entry.Data.GetValueOrDefault("confirmadoOnda"));
        }).ToArray();
    }
}

internal sealed partial class ExpansionWorkflow
{
    private const string ReleasedWave = "Liberada";

    private async Task SaveWaveAsync(Dictionary<string, string> data, CancellationToken ct)
    {
        var chosen = ExpansionPickingWaves.OrderIds(data);
        Need(chosen.Length is >= 1 and <= 50 && chosen.Distinct().Count() == chosen.Length,
            "Selecione de um a cinquenta pedidos distintos para a onda.");
        var orders = await ExpansionPickingWaves.OrdersAsync(directory, data, ct);
        Need(orders.Length == chosen.Length && orders.All(order => order.State == ExpansionPickingWaves.PendingOrder),
            "A situação de um pedido mudou. Atualize a seleção da onda.");
        SetWaveTotals(data, orders);
    }

    private async Task ActWaveAsync(ExpansionRecord wave, Dictionary<string, string> data, string action,
        Dictionary<string, string> fields, CancellationToken ct)
    {
        var orders = await ExpansionPickingWaves.OrdersAsync(directory, data, ct);
        Need(orders.Length > 0 && orders.Length == ExpansionPickingWaves.OrderIds(data).Length, "A seleção da onda está incompleta.");
        var waveId = wave.Id.ToString();
        if (action == "liberar-onda")
        {
            Need(orders.All(order => order.State == ExpansionPickingWaves.PendingOrder && !Read(order).ContainsKey("onda")),
                "Um pedido já está em separação ou pertence a outra onda.");
            await ChangeWaveReservationsAsync(wave, orders, reserve: true, ct);
            SetWaveTotals(data, orders);
            foreach (var order in orders)
            {
                var values = Read(order);
                values["onda"] = waveId;
                WriteWaveOrder(order, values, ExpansionPickingWaves.InWave, "Onda liberada");
            }
            wave.State = ReleasedWave;
            return;
        }

        var completing = action == "concluir-onda";
        Need(orders.All(order => Value(Read(order), "onda") == waveId && (order.State == ExpansionPickingWaves.CheckedOrder
            || !completing && order.State is ExpansionPickingWaves.InWave or DispatchInspection.Pending or DispatchInspection.Correction)), completing
            ? "Confira todos os pedidos da onda antes de concluir." : "Um pedido deixou de pertencer à onda ativa.");
        data["historicoPedidos"] = JsonSerializer.Serialize(await ExpansionPickingWaves.DescribeAsync(directory, orders, ct));
        if (!completing)
        {
            await ChangeWaveReservationsAsync(wave, orders, reserve: false, ct);
            data["motivoCancelamento"] = fields["motivo"];
        }
        foreach (var order in orders)
        {
            var values = Read(order);
            if (!completing)
            {
                values.Remove("onda");
                values.Remove("confirmadoOnda");
                values.Remove("separador");
                values.Remove("separadorNome");
                values.Remove("separadoEm");
            }
            WriteWaveOrder(order, values, completing ? "Separado" : ExpansionPickingWaves.PendingOrder,
                completing ? "Onda concluída" : "Reserva da onda liberada");
        }
        wave.State = completing ? "Concluída" : "Cancelada";
    }

    private async Task ConferWaveOrderAsync(ExpansionRecord order, Dictionary<string, string> data,
        Dictionary<string, string> fields, CancellationToken ct)
    {
        var wave = await RefAsync("ondas", data, "onda", ct);
        Need(wave.State == ReleasedWave && ExpansionPickingWaves.OrderIds(Read(wave)).Contains(order.Id),
            "O pedido não faz parte de uma onda aberta para conferência.");
        var expected = Number(data, "quantidade");
        var counted = Number(fields, "confirmadoOnda");
        var reason = Value(fields, "motivo");
        if (counted != expected)
        {
            Need(reason.Length > 0, "Informe o motivo da divergência.");
            Add("divergencias-onda", order.Name, "Registrada", new()
            {
                ["onda"] = wave.Id.ToString(), ["pedido"] = order.Id.ToString(), ["esperado"] = Format(expected),
                ["confirmado"] = Format(counted), ["motivo"] = reason
            });
        }
        data["confirmadoOnda"] = Format(counted);
        order.State = counted == expected ? ExpansionPickingWaves.CheckedOrder : ExpansionPickingWaves.InWave;
    }

    private async Task ChangeWaveReservationsAsync(ExpansionRecord wave, IReadOnlyList<ExpansionRecord> orders, bool reserve, CancellationToken ct)
    {
        var byLot = orders.Select(Read).GroupBy(values => Key(values, "lote"));
        var waveDay = Value(Read(wave), "data");
        var updates = new List<(ExpansionRecord Lot, decimal Quantity)>();
        foreach (var group in byLot)
        {
            var lot = await directory.GetAsync("lotes", group.Key, ct);
            var values = Read(lot);
            var quantity = group.Sum(order => Number(order, "quantidade"));
            if (reserve)
            {
                // Datas validadas em yyyy-MM-dd. O lote precisa atender inclusive o último pedido.
                var latest = group.Select(order => Value(order, "data")).Append(waveDay).Max(StringComparer.Ordinal);
                await directory.CheckPickingDateAsync(values, latest, ct);
            }
            Need(quantity > 0 && (reserve ? lot.State == "Alocado" && Number(values,"saldo") >= quantity : Number(values,"reservado") >= quantity),
                reserve ? "Saldo livre insuficiente no lote de " + lot.Name + "." : "A reserva do lote de " + lot.Name + " diverge da onda.");
            updates.Add((lot, quantity));
        }
        foreach (var (lot, quantity) in updates)
            await AdjustLogisticsAsync(lot, 0, reserve ? quantity : -quantity,
                reserve ? "Reserva da onda" : "Cancelamento da onda", wave.Id);
    }

    private static void SetWaveTotals(Dictionary<string, string> data, IReadOnlyList<ExpansionRecord> orders)
    {
        data["totalPedidos"] = Format(orders.Count);
        data["totalUnidades"] = Format(orders.Sum(order => Number(Read(order), "quantidade")));
    }

    private void WriteWaveOrder(ExpansionRecord order, Dictionary<string, string> values, string state, string eventName)
    {
        order.State = state;
        directory.Write(order, values, true);
        directory.RecordLinkedEvent(order, eventName);
    }
}
