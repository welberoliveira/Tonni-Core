using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ReceiptCount(Guid OperatorId, string Operator, DateTimeOffset At, long[] Quantities,
    string Notes, string? RecountReason = null);

public static class BlindReceipt
{
    public const string Key = "conferencia-cega";

    internal static ExpansionResource ForRole(ExpansionResource resource, bool supervisor)
    {
        var actions = (resource.Actions ?? []).Where(a => (a.Key == "contar-entrada") != supervisor).ToArray();
        return supervisor ? resource with { Actions = actions } : resource with
        {
            Create = false, Actions = actions, Groups = [],
            Fields = resource.Fields.Where(field => field.Key is "nome" or "data" or "totalItens").ToArray()
        };
    }

    public static Dictionary<string,string>[] Lines(Dictionary<string,string> fields) =>
        fields.TryGetValue("itensEntrada", out var json)
            ? JsonSerializer.Deserialize<Dictionary<string,string>[]>(json) ?? [] : [];

    public static ReceiptCount[] Counts(Dictionary<string,string> fields) =>
        fields.TryGetValue("historicoContagens", out var json)
            ? JsonSerializer.Deserialize<ReceiptCount[]>(json) ?? [] : [];

    // Only send the identifiers needed on the dock. The API and the Razor page share this projection.
    internal static Dictionary<string,string> ForCounter(Dictionary<string,string> data) => new()
    {
        ["nome"] = data["nome"], ["data"] = data["data"], ["totalItens"] = data["totalItens"],
        ["itensEntrada"] = JsonSerializer.Serialize(Lines(data).Select(line =>
            line.Where(pair => pair.Key is "linha" or "nome" or "lote" or "palete")
                .ToDictionary(pair => pair.Key, pair => pair.Value)))
    };
}

internal sealed partial class ExpansionWorkflow
{
    internal static void PrepareBlindReceipt(Dictionary<string,string> data)
    {
        var lines = BlindReceipt.Lines(data);
        Need(lines.Length > 0, "Adicione pelo menos um produto à entrada.");
        var pallets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lots = new HashSet<(string, string, string)>();
        foreach (var line in lines)
        {
            var pallet = Value(line, "palete");
            Need(line["nome"].Length <= 240 && pallet.Length <= 240, "Use até 240 caracteres para o produto e o palete.");
            Need(lots.Add((line["nome"].ToUpperInvariant(), line["lote"].ToUpperInvariant(), pallet.ToUpperInvariant())),
                "Agrupe o produto e lote repetidos ou informe paletes diferentes.");
            if (pallet.Length > 0)
            {
                Need(pallets.Add(pallet), "Informe um identificador diferente para cada palete.");
                Need(line.ContainsKey("local"), "Informe a localização para o palete.");
            }
            Need(!line.TryGetValue("fabricacao", out var made) || string.CompareOrdinal(made, data["data"]) <= 0,
                "A fabricação deve ser anterior ou igual à entrada.");
            Need(!line.TryGetValue("validade", out var expiry) || string.CompareOrdinal(expiry, data["data"]) >= 0,
                "A validade do lote é anterior à entrada.");
            line["linha"] = Guid.NewGuid().ToString("N");
        }
        data["totalItens"] = Format(lines.Length);
        data["itensEntrada"] = JsonSerializer.Serialize(lines);
    }

    private async Task ActBlindReceiptAsync(ExpansionRecord row, Dictionary<string,string> data, string action,
        Dictionary<string,string> fields, List<Dictionary<string,string>>? input, CancellationToken ct)
    {
        var lines = BlindReceipt.Lines(data);
        var history = BlindReceipt.Counts(data);
        var user = directory.Access.User;
        if (action == "contar-entrada")
        {
            if (directory.Access.Unit.Administrator || row.AuthorId == user.Id ||
                await directory.Db.ExpansionEvents.AnyAsync(ev => ev.RecordId == row.Id && ev.AuthorId == user.Id
                    && ev.Action != "contar-entrada", ct)) throw new AccessDenied();
            if (input is null || input.Count != lines.Length)
                throw new InvalidData("Registre uma contagem para cada item. Use zero para produtos ausentes.");
            var quantities = new long[lines.Length];
            var different = false;
            for (var i = 0; i < lines.Length; i++)
            {
                Need(Value(input[i], "linha") == lines[i]["linha"], "A lista de produtos mudou. Abra a conferência novamente.");
                Need(long.TryParse(Value(input[i], "contado"), NumberStyles.None, CultureInfo.InvariantCulture, out var quantity)
                    && quantity is >= 0 and <= 999_999_999_999L, "Informe uma quantidade inteira a partir de zero para cada item.");
                quantities[i] = quantity;
                different |= quantity != Number(lines[i], "quantidade");
            }
            var count = new ReceiptCount(user.Id, user.Name, DateTimeOffset.UtcNow, quantities, Value(fields, "obs"));
            data["historicoContagens"] = JsonSerializer.Serialize(history.Append(count));
            row.State = different ? "Divergência" : "Conferida";
            return;
        }

        if (!directory.Access.Unit.Administrator || history.Any(count => count.OperatorId == user.Id))
            throw new AccessDenied();
        switch (action)
        {
            case "liberar-contagem":
                row.State = "Aguardando contagem";
                break;
            case "recontar-entrada":
                history[^1] = history[^1] with { RecountReason = fields["motivo"] };
                data["historicoContagens"] = JsonSerializer.Serialize(history);
                row.State = "Recontagem";
                break;
            case "recusar-entrada":
                await directory.CompleteInvoiceAsync(row,data,lines,false,ct);
                row.State = "Recusada";
                data["motivo"] = fields["motivo"];
                break;
            case "aprovar-entrada":
                Need(row.State != "Divergência" || fields.ContainsKey("motivo"),
                    "Justifique a aceitação das quantidades divergentes ou solicite uma recontagem.");
                await PostCountedStockAsync(row, data, lines, history[^1], ct);
                if (fields.TryGetValue("motivo", out var reason)) data["motivo"] = reason;
                row.State = "Recebida";
                break;
            default:
                throw new InvalidData("Ação de conferência indisponível.");
        }
    }

    private async Task PostCountedStockAsync(ExpansionRecord receipt, Dictionary<string,string> data,
        Dictionary<string,string>[] lines, ReceiptCount count, CancellationToken ct)
    {
        Need(count.Quantities.Any(value => value > 0), "A contagem está zerada. Solicite recontagem ou recuse a entrada.");
        await RefAsync("depositantes", data, "depositante", ct);
        var pallets = lines.Where((line, i) => count.Quantities[i] > 0 && line.ContainsKey("palete"))
            .Select(line => line["palete"]).ToArray();
        if (pallets.Length > 0)
            Need(!await directory.Scope("paletes").AnyAsync(p => !p.Archived && pallets.Contains(p.Name), ct),
                "Um dos paletes já está cadastrado. Verifique a identificação antes de aprovar.");

        await directory.CompleteInvoiceAsync(receipt,data,lines,true,ct);
        for (var i = 0; i < lines.Length; i++)
        {
            if (count.Quantities[i] == 0) continue;
            var line = lines[i];
            var lot = directory.NewRecord("lotes", line["nome"], "");
            var values = new Dictionary<string,string>
            {
                ["nome"] = line["nome"], ["lote"] = line["lote"], ["quantidade"] = Format(count.Quantities[i]),
                ["depositante"] = data["depositante"], ["data"] = data["data"], ["conferenciaCega"] = receipt.Id.ToString()
            };
            foreach (var key in new[] { "custo", "fabricacao", "validade", "local", "produto", "sku", "itemNota" })
                if (line.TryGetValue(key, out var value)) values[key] = value;
            if (data.TryGetValue("documento", out var document)) values["documento"] = document;
            if (!values.ContainsKey("local")) values["depois"] = "true";
            await SaveReceiptAsync(lot, values, false, ct);
            directory.Write(lot, values);
            directory.RecordLinkedEvent(lot, "Entrada por conferência cega");
            line["loteRecebido"] = lot.Id.ToString();
            if (line.TryGetValue("palete", out var pallet))
            {
                var created = Add("paletes", pallet, "Em uso", new()
                {
                    ["nome"] = pallet, ["lote"] = lot.Id.ToString(), ["local"] = values["local"], ["status"] = "Em uso"
                });
                directory.RecordLinkedEvent(created, "Entrada por conferência cega");
                line["paleteRecebido"] = created.Id.ToString();
            }
        }
        data["itensEntrada"] = JsonSerializer.Serialize(lines);
    }
}
