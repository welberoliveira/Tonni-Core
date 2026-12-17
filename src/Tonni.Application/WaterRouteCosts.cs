using System.Globalization;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterRouteCostInput(decimal Distance, int Stops, decimal Diesel, decimal Consumption, decimal? Revenue,
    int? Units, decimal? UnitPrice, decimal? UnitCost, decimal? OtherCosts, decimal? AlternativeDiesel);
public sealed record WaterRouteCostSource(Guid Id, string Number, int Version, int Units, decimal Revenue, bool Delivered);
public sealed record WaterRouteCostScenario(decimal Diesel, decimal FuelCost, decimal TotalCost, decimal Profit, decimal? Margin,
    decimal CostPerStop);
public sealed record WaterRouteCostResult(decimal Revenue, decimal Litres, decimal? GoodsCost, decimal OtherCosts,
    WaterRouteCostScenario Base, WaterRouteCostScenario Alternative, decimal ProfitDifference, WaterRouteCostSource? Source, string Confirmation);

public sealed class WaterRouteCosts(Product product, Access access, WorkService work, TonniDb db, AccessService audit)
{
    public const string Title = "Custo e margem da rota";
    public const string SummaryFileName = "custo-e-margem-da-rota.pdf";
    public static WaterRouteCostInput Example => new(28m, 18, 6.20m, 6m, 2160m, 36, null, 46m, 0m, 7.20m);
    private const decimal MaximumTotal = 999_999_999_999m;

    public static bool CanAccess(Product product, AllowedUnit unit) => product.Slug == "agua-e-gas"
        && unit.Can(Permission.Operations) && unit.Can(Permission.Finance);

    public void Require()
    {
        if (product.Slug != "agua-e-gas") throw new MissingRecord();
        access.Require(Permission.Operations);
        access.Require(Permission.Finance);
    }

    public async Task<WaterRouteCostSource> SourceAsync(Guid id, CancellationToken ct)
    {
        Require();
        var view = await work.GetAsync(id, false, ct);
        Dictionary<string, string> Stage(string key) => view.History.Where(row => row.Stage == key && !row.Held)
            .OrderByDescending(row => row.ResultVersion).FirstOrDefault() is { } entry ? WorkService.Parse(entry.Values) : [];
        var delivered = Stage("entregas");
        if (delivered.TryGetValue("entregue", out var units) && int.TryParse(units, NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count > 0)
            return await RecordSourceAsync(new(id, view.Order.Number, view.Order.Version, count, view.Order.Amount, true), ct);
        var requested = Stage("pedidos");
        var selected = Stage("produtos");
        if (!requested.TryGetValue("quantidade", out var quantity) || !int.TryParse(quantity, NumberStyles.None, CultureInfo.InvariantCulture, out count) || count <= 0)
            throw new InvalidData("Registre a quantidade na etapa de pedido para usar seus valores.");
        var total = StageAmount(requested, "total_pedido");
        var unit = StageAmount(selected, "preco");
        var fee = StageAmount(requested, "taxa");
        var revenue = total ?? (unit.HasValue && fee.HasValue ? WaterPricing.Totals(unit.Value, fee.Value, count).Total : (decimal?)null);
        if (!revenue.HasValue) throw new InvalidData("O pedido precisa ter preço e taxa registrados.");
        return await RecordSourceAsync(new(id, view.Order.Number, view.Order.Version, count, revenue.Value, false), ct);
    }

    private async Task<WaterRouteCostSource> RecordSourceAsync(WaterRouteCostSource source, CancellationToken ct)
    {
        audit.Log(source.Id, "agua.simulador_pedido");
        await db.SaveChangesAsync(ct);
        return source;
    }

    public async Task<WaterRouteCostResult> PreviewAsync(WaterRouteCostInput input, Guid? order, int? version, CancellationToken ct)
    {
        Require();
        var source = order is Guid id ? await SourceAsync(id, ct) : null;
        if (version != source?.Version) throw new ConcurrentEdit("O pedido foi atualizado. Reabra a simulação para consultar o novo valor.");
        return Calculate(input, source);
    }

    public async Task<byte[]> ExportAsync(WaterRouteCostInput input, Guid? order, int? version, string? confirmation, CancellationToken ct)
    {
        var result = await PreviewAsync(input, order, version, ct);
        if (confirmation != result.Confirmation) throw new InvalidData("Use a prévia atual para baixar o resumo.");
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        string Money(decimal value) => value.ToString("C", pt);
        string Number(decimal value) => value.ToString("0.###", pt);
        string PricePerLitre(decimal value) => "R$ " + value.ToString("0.00#", pt);
        string[] Scenario(string label, WaterRouteCostScenario scenario) =>
        [
            label, $"Diesel por litro: {PricePerLitre(scenario.Diesel)}", $"Combustível: {Money(scenario.FuelCost)}",
            $"Custo operacional informado: {Money(scenario.TotalCost)}", $"Custo por parada: {Money(scenario.CostPerStop)}",
            $"Resultado estimado: {Money(scenario.Profit)}", $"Margem sobre receita: {(scenario.Margin is { } margin ? Number(margin) + "%" : "Sem receita")}", ""
        ];
        string[] origin = result.Source is { } linked
            ? [$"Pedido {linked.Number} · {(linked.Delivered ? "Entrega confirmada" : "Pedido confirmado")}",
               $"Quantidade e total registrados: {linked.Units} un. · {Money(linked.Revenue)}"] : [];
        string[] products = input.Units is int units
            ? [$"Quantidade de produtos: {units} · Preço unitário: {(input.UnitPrice is decimal price ? Money(price) : "A informar")}",
               $"Custo por unidade: {(input.UnitCost is decimal cost ? Money(cost) : "A informar")}"] : [];
        audit.Log(order ?? Guid.Empty, "agua.simulador_exportar");
        await db.SaveChangesAsync(ct);
        return PdfReport.Create(Title,
        [
            access.Unit.Company + " · " + access.Unit.Branch, .. origin,
            $"Distância: {Number(input.Distance)} km · {input.Stops} paradas", $"Consumo: {Number(input.Consumption)} km/L · {Number(result.Litres)} L", .. products,
            $"Receita da simulação: {Money(result.Revenue)}", $"Custo de produtos: {(result.GoodsCost is { } goods ? Money(goods) : "A informar")}",
            $"Outros custos: {Money(result.OtherCosts)}", "", .. Scenario("Cenário base", result.Base), .. Scenario("Cenário alternativo", result.Alternative),
            $"Diferença no resultado: {Money(result.ProfitDifference)}"
        ]);
    }

    public static WaterRouteCostResult Calculate(WaterRouteCostInput data, WaterRouteCostSource? source = null)
    {
        Check(data.Distance, 0, 100_000, 3, "Quilometragem");
        Check(data.Consumption, 0.001m, 1_000, 3, "Consumo do veículo");
        Check(data.Diesel, 0, 10_000, 3, "Preço do diesel");
        if (data.Stops is < 1 or > 10_000) throw new InvalidData("Informe de 1 a 10.000 paradas.");
        if (data.Units is < 1 or > 10_000_000 || !data.Units.HasValue && (data.UnitPrice.HasValue || data.UnitCost.HasValue))
            throw new InvalidData("Informe uma quantidade de produtos válida para usar preços ou custos unitários.");
        var alternative = data.AlternativeDiesel ?? data.Diesel + 1;
        Check(alternative, 0, 10_001, 3, "Preço alternativo do diesel");
        if (data.Revenue is decimal manual) Check(manual, 0, MaximumTotal, 2, "Receita prevista");
        if (data.UnitPrice is decimal price) Check(price, 0, MaximumTotal, 2, "Preço de venda por unidade");
        if (data.UnitCost is decimal cost) Check(cost, 0, MaximumTotal, 2, "Custo de compra por unidade");
        var revenue = data.Revenue ?? data.Units * data.UnitPrice ?? throw new InvalidData("Informe a receita prevista ou a quantidade e o preço de venda por unidade.");
        var goods = data.Units * data.UnitCost;
        var other = data.OtherCosts ?? 0;
        Check(revenue, 0, MaximumTotal, 2, "Receita calculada");
        Check(goods ?? 0, 0, MaximumTotal, 2, "Custo dos produtos");
        Check(other, 0, MaximumTotal, 2, "Outros custos");
        var litres = data.Distance / data.Consumption;
        var baseline = Scenario(data.Diesel, litres, revenue, goods.GetValueOrDefault() + other, data.Stops);
        var changed = Scenario(alternative, litres, revenue, goods.GetValueOrDefault() + other, data.Stops);
        var confirmation = WaterVessels.Hash(new { data, source });
        return new(revenue, decimal.Round(litres, 3, MidpointRounding.AwayFromZero), goods, other, baseline, changed,
            changed.Profit - baseline.Profit, source, confirmation);
    }

    private static WaterRouteCostScenario Scenario(decimal diesel, decimal litres, decimal revenue, decimal fixedCost, int stops)
    {
        var fuel = Round(litres * diesel);
        var total = fuel + fixedCost;
        if (total > MaximumTotal) throw new InvalidData("O custo da rota excede o limite aceito.");
        var profit = revenue - total;
        return new(diesel, fuel, total, profit, revenue == 0 ? null : Round(profit / revenue * 100), Round(total / stops));
    }

    private static void Check(decimal value, decimal min, decimal max, int decimals, string label)
    {
        if (value < min || value > max || decimal.Round(value, decimals) != value)
            throw new InvalidData($"Confira o valor de {label.ToLowerInvariant()} e informe até {decimals} casas decimais.");
    }

    private static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    private static decimal? StageAmount(IReadOnlyDictionary<string, string> values, string key) =>
        decimal.TryParse(values.GetValueOrDefault(key), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) ? number : null;
}
