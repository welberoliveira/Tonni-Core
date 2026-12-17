using System.Globalization;
using System.Text.Json;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record DispatchCheck(string Picker, DateTimeOffset PickedAt, string Inspector, DateTimeOffset CheckedAt,
    string Lot, string ReadLot, string Expected, string Counted, string Notes, bool Matched, string? Correction);

public static class DispatchInspection
{
    internal const string Pending = "Aguardando conferência";
    internal const string Correction = "Revisar separação";

    internal static bool CanCheck(AllowedUnit unit) =>
        !unit.Administrator && unit.Can(Permission.DispatchCheck) && !unit.Can(Permission.Operations) && !unit.Can(Permission.Reports);

    public static DispatchCheck[] History(Dictionary<string,string> data) =>
        data.TryGetValue("verificacoesSaida", out var json) ? JsonSerializer.Deserialize<DispatchCheck[]>(json) ?? [] : [];
}

internal sealed partial class ExpansionWorkflow
{
    private void SendToInspection(ExpansionRecord order, Dictionary<string,string> data, string? correction)
    {
        Need(Value(data, "conferenciaSaida") == "true", "A conferência cega precisa estar marcada no pedido.");
        if (order.State == DispatchInspection.Correction)
        {
            Need(!string.IsNullOrWhiteSpace(correction), "Descreva a correção antes de reenviar o pedido.");
            var history = DispatchInspection.History(data);
            history[^1] = history[^1] with { Correction = correction };
            data["verificacoesSaida"] = JsonSerializer.Serialize(history);
        }
        data["separador"] = directory.Access.User.Id.ToString();
        data["separadorNome"] = directory.Access.User.Name;
        data["separadoEm"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        order.State = DispatchInspection.Pending;
    }

    private async Task InspectDispatchAsync(ExpansionRecord order, Dictionary<string,string> data,
        Dictionary<string,string> fields, CancellationToken ct)
    {
        if (!DispatchInspection.CanCheck(directory.Access.Unit) || directory.Access.User.Id == order.AuthorId ||
            directory.Access.User.Id == Key(data, "separador")) throw new AccessDenied();
        Need(Value(data, "conferenciaSaida") == "true" && order.State == DispatchInspection.Pending,
            "O pedido não está aguardando conferência.");
        var lot = await RefAsync("lotes", data, "lote", ct);
        var label = Read(lot)["lote"];
        var match = string.Equals(label, fields["loteLido"], StringComparison.OrdinalIgnoreCase)
            && Number(data, "quantidade") == Number(fields, "contado");
        var check = new DispatchCheck(data["separadorNome"],
            DateTimeOffset.ParseExact(data["separadoEm"], "O", CultureInfo.InvariantCulture),
            directory.Access.User.Name, DateTimeOffset.UtcNow, label, fields["loteLido"], data["quantidade"],
            fields["contado"], Value(fields, "obs"), match, null);
        if (data.ContainsKey("onda"))
        {
            var wave = await RefAsync("ondas", data, "onda", ct);
            Need(wave.State == ReleasedWave && ExpansionPickingWaves.OrderIds(Read(wave)).Contains(order.Id),
                "O pedido deixou de pertencer à onda ativa.");
            data["confirmadoOnda"] = fields["contado"];
            if (!match)
                Add("divergencias-onda", order.Name, "Registrada", new()
                {
                    ["onda"] = wave.Id.ToString(), ["pedido"] = order.Id.ToString(), ["esperado"] = data["quantidade"],
                    ["confirmado"] = fields["contado"], ["motivo"] = $"Conferência cega · Lote lido {check.ReadLot} · Lote esperado {label}"
                });
        }
        data["verificacoesSaida"] = JsonSerializer.Serialize(DispatchInspection.History(data).Append(check));
        order.State = !match ? DispatchInspection.Correction
            : data.ContainsKey("onda") ? ExpansionPickingWaves.CheckedOrder : "Separado";
    }
}
