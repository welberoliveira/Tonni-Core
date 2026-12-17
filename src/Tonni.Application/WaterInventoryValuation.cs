using Tonni.Modules;

namespace Tonni.Application;

internal sealed class WaterInventoryValuation
{
    private sealed record Balance(int Quantity, decimal? Value);

    private readonly Dictionary<Guid, Balance> stock = [];
    private readonly Dictionary<(Guid Order, Guid Material), decimal?> reserved = [];
    private readonly Dictionary<Guid, decimal?> counterCosts = [];
    private readonly Dictionary<Guid, decimal?> deliveryCosts = [];

    public decimal? CounterCost(Guid movement) => Rounded(counterCosts.GetValueOrDefault(movement));
    public decimal? DeliveryCost(Guid entry) => Rounded(deliveryCosts.GetValueOrDefault(entry));

    public decimal? Apply(WaterStockMovement move, decimal? acquisitionCost, Guid? saleMovement)
    {
        var previous = stock.TryGetValue(move.ProductId, out var balance) && balance.Quantity == move.Before
            ? balance.Value : move.Before == 0 ? 0m : null;
        var unit = move.Before > 0 ? previous / move.Before : null;
        var reservation = (move.OrderId.GetValueOrDefault(), move.ProductId);
        var withdrawn = move.Delta < 0 ? unit * -move.Delta : null;

        if (move.Kind == WaterInventory.Separation && move.OrderId.HasValue)
            reserved[reservation] = unit;
        if (move.Kind == WaterInventory.Delivery && move.EventId is { } delivery)
            deliveryCosts[delivery] = reserved.GetValueOrDefault(reservation) * move.Quantity;
        if (move.Delta == 0) return null;
        if (move.Kind == WaterInventory.CounterSale)
            counterCosts[move.Id] = withdrawn;

        decimal? after = previous;
        if (move.Delta < 0) after -= withdrawn;
        if (move.Delta > 0)
        {
            var inbound = move.Kind switch
            {
                WaterInventory.Return => reserved.GetValueOrDefault(reservation) * move.Delta,
                WaterInventory.CounterReturn => saleMovement.HasValue ? counterCosts.GetValueOrDefault(saleMovement.Value) : null,
                _ => acquisitionCost
            };
            after += inbound;
        }
        stock[move.ProductId] = new(move.After, move.After == 0 ? 0m : after);
        return Rounded(withdrawn);
    }

    private static decimal? Rounded(decimal? cost) => cost.HasValue
        ? decimal.Round(cost.Value, 2, MidpointRounding.AwayFromZero) : null;
}
