using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalStageSource(Guid Quote, string Code, bool Confirmed, bool CanOpenQuote, IReadOnlyDictionary<string, string> Fields);

public sealed partial class WorkService
{
    private static readonly string[] RentalQuoteStages = ["acervo", "orcamentos", "reservas", "receber"];

    public async Task<RentalStageSource?> RentalStageAsync(Guid id, string stage, CancellationToken ct)
    {
        if (product.Slug != "locacao" || !RentalQuoteStages.Contains(stage) && stage != "contratos") return null;
        var order = await Visible().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var source = await RentalQuotes.ForOrder(db, order).AsNoTracking().SingleOrDefaultAsync(ct);
        if (source is null) return null;
        var finance = access.Unit.Can(Permission.Finance);
        var approved = source.State == RentalQuotes.Approved && !source.Archived;
        var values = approved && (finance || stage is "acervo" or "reservas") ? RentalQuotes.Fields(source, stage).ToDictionary()
            : new Dictionary<string, string>();
        if (approved && RentalQuotes.ReadSnapshot(source.Snapshot).Opening is { } opening)
        {
            if (stage == "receber" && finance) values["vencimento"] = opening.DueOn.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            if (stage == "contratos" && finance)
            {
                values["contrato"] = string.IsNullOrEmpty(opening.Contract) ? order.Number : opening.Contract;
                values["responsavel"] = opening.AcceptedBy;
            }
        }
        return new(source.Id, RecordCode.Format(source.Number, "OR"), approved, finance, values);
    }

    private async Task SupplyRentalQuoteAsync(WorkOrder order, string stage, Dictionary<string, string?> values, CancellationToken ct)
    {
        if (product.Slug != "locacao" || !RentalQuoteStages.Contains(stage)) return;
        var quote = await RentalQuotes.ForOrder(db, order).AsNoTracking().SingleOrDefaultAsync(ct);
        if (quote is null) return;
        RequireRentalApproval(order, quote);
        foreach (var (key, expected) in RentalQuotes.Fields(quote, stage))
        {
            var supplied = values.GetValueOrDefault(key);
            if (!string.IsNullOrWhiteSpace(supplied) && !MatchesRentalField(key, supplied, expected))
                throw new InvalidData("O valor, o equipamento e o período vêm do orçamento aprovado da locação.");
            values[key] = expected;
        }
        if (stage == "receber" && string.IsNullOrWhiteSpace(values.GetValueOrDefault("vencimento"))
            && RentalQuotes.ReadSnapshot(quote.Snapshot).Opening is { } opening)
            values["vencimento"] = opening.DueOn.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void RequireRentalApproval(WorkOrder order, RentalQuote quote)
    {
        if (quote.Archived || quote.State != RentalQuotes.Approved || quote.ClientUnitId != order.ClientUnitId)
            throw new InvalidData("Registre a aprovação do orçamento vinculado para continuar com a locação.");
    }

    private static bool MatchesRentalField(string field, string value, string expected) => field switch
    {
        "equipamento" => RentalQuotes.AssetCodes(value).SequenceEqual(RentalQuotes.AssetCodes(expected)),
        "aceito" => value is "true" or "on",
        "valor" or "acrescimo" => WaterPricing.Money(value, "Valor") == WaterPricing.Money(expected, "Valor aprovado"),
        _ => value == expected
    };

    private async Task ValidateRentalQuoteStepAsync(WorkOrder order, Stage[] layout, Stage stage, int target,
        Dictionary<string, string> fields, IReadOnlyList<WorkEvent> prior, CancellationToken ct)
    {
        var quote = await RentalQuotes.ForOrder(db, order).AsNoTracking().SingleOrDefaultAsync(ct);
        if (quote is null) return;
        foreach (var required in RentalQuoteStages.Take(3))
        {
            var index = Array.FindIndex(layout, step => step.Key == required);
            if (index >= 0 && order.Step < index && target > index)
                throw new InvalidData("Passe pelo acervo, pelo orçamento aprovado e pela reserva antes do contrato.");
        }
        if (!RentalQuoteStages.Contains(stage.Key)) return;
        RequireRentalApproval(order, quote);
        var binding = RentalQuotes.Fields(quote, stage.Key);
        if (binding.Any(item => !fields.TryGetValue(item.Key, out var value) || !MatchesRentalField(item.Key, value, item.Value)))
            throw new ConcurrentEdit("Os dados da etapa devem corresponder ao orçamento aprovado.");
        if (stage.Key is "orcamentos" or "reservas")
        {
            var acervo = prior.LastOrDefault(item => item.Stage == "acervo");
            var recorded = acervo is null ? null : Parse(acervo.Values).GetValueOrDefault("equipamento");
            if (!MatchesRentalField("equipamento", recorded ?? "", RentalQuotes.Fields(quote, "acervo")["equipamento"]))
                throw new ConcurrentEdit("O acervo registrado precisa corresponder aos equipamentos do orçamento aprovado.");
        }
    }
}
