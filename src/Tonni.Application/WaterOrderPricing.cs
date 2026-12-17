using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterOrderContext(Guid ProductId, string ProductCode, string ProductName, bool HasPrices, string? VesselType,
    IReadOnlyList<WaterAddressChoice> Addresses, string? ContractCode = null);
public sealed record WaterAddressChoice(Guid Id, string Label);
public sealed record WaterOrderPreview(string Token, DateOnly StartsOn, string District, string Address, string Mode,
    int Quantity, WaterPriceTotals Amounts);
public sealed record WaterPublicOrderReference(Guid Id, string Code, string ProductCode, Guid Address, int Quantity, string Mode, string Payment);

public sealed partial class WorkService
{
    public async Task<WaterOrderPreview> PreviewWaterOrderAsync(Guid id, int version, IReadOnlyDictionary<string, string?>? input, CancellationToken ct)
    {
        var order = await WaterOrderAtCheckoutAsync(id, version, ct);
        var stock = await WaterStockAsync(order, ct);
        var quote = await ResolveWaterQuoteAsync(order, stock, input ?? throw new InvalidData("Informe os dados do pedido."),
            await WaterSupplyForOrderAsync(order, ct), ct);
        return quote.Preview;
    }

    public async Task<WaterOrderContext> WaterOrderContextAsync(Guid id, CancellationToken ct)
    {
        var order = await WaterOrderAtCheckoutAsync(id, null, ct);
        var stock = await WaterStockAsync(order, ct);
        var supply = await WaterSupplyForOrderAsync(order, ct);
        var request = await WaterPublicSourceAsync(order, ct);
        var hasPrices = supply is not null || request is not null || await WaterPrices(order, stock.Id).AnyAsync(ct);
        IReadOnlyList<WaterAddressChoice> addresses = request is not null
            ? [new(request.AddressId!.Value, $"{WaterPublicOrders.Address(request)} · {request.District}")]
            : !hasPrices ? [] : (await WaterAddresses(order).OrderBy(row => row.Name).ThenBy(row => row.Id).ToListAsync(ct))
                .Select(row => new WaterAddressChoice(row.Id, $"{row.Name} · {AddressLine(row)} · {row.District}")).ToArray();
        var vessel = (await WaterEventAsync(id, "produtos", ct)).GetValueOrDefault(WaterVessels.TypeLabel);
        return new(stock.Id, stock.Code, stock.Name, hasPrices, vessel, addresses, supply?.Reference.Code);
    }

    public async Task<Guid> WaterAddressClientAsync(Guid id, bool submit, CancellationToken ct)
    {
        if (product.Slug != "agua-e-gas") throw new MissingRecord();
        access.Require(Permission.Clients);
        if (submit && !await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct))
            throw new MissingRecord();
        var order = await WaterOrderAtCheckoutAsync(id, null, ct);
        if (await WaterPublicSourceAsync(order, ct) is not null) throw new AccessDenied();
        var stock = await WaterStockAsync(order, ct);
        if (await WaterSupplyForOrderAsync(order, ct) is null && !await WaterPrices(order, stock.Id).AnyAsync(ct))
            throw new InvalidData("Este pedido não usa endereços vinculados à precificação.");
        return order.ClientUnitId;
    }

    private async Task<WorkOrder> WaterOrderAtCheckoutAsync(Guid id, int? version, CancellationToken ct)
    {
        if (product.Slug != "agua-e-gas") throw new MissingRecord();
        access.Require(Permission.Finance);
        var view = await GetAsync(id, false, ct);
        if (version.HasValue && view.Order.Version != version.Value) throw new ConcurrentEdit();
        if (view.Next?.Key != "pedidos" || !view.CanAdvance) throw new AccessDenied();
        return view.Order;
    }

    public async Task<string?> WaterRouteAddressAsync(Guid id, CancellationToken ct)
    {
        if (product.Slug != "agua-e-gas") throw new MissingRecord();
        if (!await Visible().AnyAsync(row => row.Id == id, ct)) throw new MissingRecord();
        return (await WaterEventAsync(id, "pedidos", ct)).GetValueOrDefault("destino_pedido");
    }

    private async Task<StockItem> WaterStockAsync(WorkOrder order, CancellationToken ct)
    {
        var previous = await WaterEventAsync(order.Id, "produtos", ct);
        if (previous.TryGetValue("produto", out var code) && await StockAsync(order, code, ct) is { } stock) return stock;
        throw new InvalidData("Registre o produto desta ordem antes de confirmar o pedido.");
    }

    private async Task<Dictionary<string, string>> WaterEventAsync(Guid order, string stage, CancellationToken ct)
    {
        var json = await Events(order, includeInternalFinancialInputs: true).AsNoTracking()
            .Where(row => row.Stage == stage && !row.Held).OrderByDescending(row => row.ResultVersion)
            .Select(row => row.Values).FirstOrDefaultAsync(ct);
        return json is null ? [] : Parse(json);
    }

    private IQueryable<WaterPrice> WaterPrices(WorkOrder order, Guid stock) => db.WaterPrices.AsNoTracking()
        .Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.ProductId == stock);

    private IQueryable<ClientAddress> WaterAddresses(WorkOrder order) => db.ClientAddresses.AsNoTracking()
        .Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.ClientUnitId == order.ClientUnitId && row.Active);

    private Task<WaterPublicRequest?> WaterPublicSourceAsync(WorkOrder order, CancellationToken ct) => product.Slug != "agua-e-gas"
        ? Task.FromResult<WaterPublicRequest?>(null)
        : db.WaterPublicRequests.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId
            && row.ClientUnitId == order.ClientUnitId && row.OrderId == order.Id, ct);

    private sealed record ResolvedWaterQuote(WaterOrderPreview Preview, Guid PriceId, int PriceVersion, string RequestStamp, bool FromContract,
        Guid? PublicRequest = null);

    private async Task<ResolvedWaterQuote> ResolveWaterQuoteAsync(WorkOrder order, StockItem stock,
        IReadOnlyDictionary<string, string?> input, SupplyTerms? supply, CancellationToken ct)
    {
        if (!stock.Active) throw new InvalidData("Restaure o produto antes de confirmar o pedido.");
        if (!Guid.TryParse(input.GetValueOrDefault("endereco_pedido"), out var destination))
            throw new InvalidData("Selecione um endereço ativo deste cliente na filial.");
        var quantity = WaterQuantity(input.GetValueOrDefault("quantidade"));
        var mode = CompanyService.Text(input.GetValueOrDefault("modalidade"), "Modalidade", 30);
        if (!WaterOrderFields.Modes.Contains(mode)) throw new InvalidData("Selecione uma modalidade de venda.");
        var channel = CompanyService.Text(input.GetValueOrDefault("canal"), "Canal", 30);
        if (!WaterOrderFields.Channels.Contains(channel)) throw new InvalidData("Selecione um canal de venda.");
        var payment = CompanyService.Text(input.GetValueOrDefault("pagamento_previsto"), "Pagamento previsto", 30);
        if (!WaterOrderFields.Payments.Contains(payment)) throw new InvalidData("Selecione a forma de pagamento prevista.");
        var stamp = WaterInputsStamp(input);
        if (await WaterPublicSourceAsync(order, ct) is { } requested)
        {
            if (requested.AddressId != destination || requested.ProductId != stock.Id || requested.Quantity != quantity || requested.Mode != mode
                || requested.Payment != payment || channel != WaterPublicOrders.Channel)
                throw new InvalidData("Mantenha os dados confirmados no pedido pelo link.");
            var amountsCaptured = WaterPricing.Totals(requested.UnitPrice, requested.Fee, quantity);
            var requestToken = AccessService.Hash(JsonSerializer.Serialize(new { order.Id, order.Version, Request = requested.Id, Snapshot = requested.Version, Stamp = stamp }));
            return new(new(requestToken, requested.PriceStartsOn, requested.District, WaterPublicOrders.Address(requested), mode, quantity, amountsCaptured),
                requested.PriceId, requested.PriceVersion, stamp, false, requested.Id);
        }
        var address = await WaterAddresses(order).SingleOrDefaultAsync(row => row.Id == destination, ct)
            ?? throw new InvalidData("Selecione um endereço ativo deste cliente na filial.");
        var district = WaterPricing.DistrictKey(address.District);
        Guid source;
        int version;
        DateOnly startsOn;
        WaterPriceTotals amounts;
        if (supply is { } agreed)
        {
            if (stock.Id != agreed.Contract.ProductId || quantity != agreed.Contract.Quantity)
                throw new InvalidData("Use o produto e a quantidade por entrega definidos no contrato.");
            (source, version, startsOn) = (agreed.Contract.Id, agreed.Link.ContractVersion, agreed.Contract.StartsOn);
            amounts = WaterPricing.Totals(agreed.Contract.UnitPrice, agreed.Contract.DeliveryFee, quantity);
        }
        else
        {
            var rate = await WaterPricing.CurrentRateAsync(WaterPrices(order, stock.Id), district, ct)
                ?? throw new InvalidData("Não há tabela vigente para este produto e bairro.");
            (source, version, startsOn) = (rate.Id, rate.Version, rate.StartsOn);
            amounts = WaterPricing.Calculate(rate, mode, quantity);
        }
        var token = AccessService.Hash(JsonSerializer.Serialize(new { order.Id, order.Version, Price = source, StartsOn = startsOn,
            Revision = version, Address = address.Id, AddressRevision = address.Version, Stamp = stamp }));
        return new(new(token, startsOn, address.District, AddressLine(address), mode, quantity, amounts), source, version, stamp, supply is not null);
    }

    private async Task<Dictionary<string, string>> PrepareWaterOrderAsync(WorkOrder order, Stage stage,
        Dictionary<string, string?> supplied, string? confirmation, CancellationToken ct)
    {
        var stock = await WaterStockAsync(order, ct);
        if (!stock.Active) throw new InvalidData("Restaure o produto antes de confirmar o pedido.");
        if (stage.Fields.Any(field => field.Calculated && supplied.ContainsKey(field.Key)))
            throw new InvalidData("Os valores calculados vêm da condição de preço aplicada ao pedido.");
        WaterQuantity(supplied.GetValueOrDefault("quantidade"));
        var supply = await WaterSupplyForOrderAsync(order, ct);
        if (confirmation is null && !new[] { "endereco_pedido", "canal", "pagamento_previsto" }
            .Any(key => !string.IsNullOrWhiteSpace(supplied.GetValueOrDefault(key)))
            && supply is null && !await WaterPrices(order, stock.Id).AnyAsync(ct) && await WaterPublicSourceAsync(order, ct) is null)
        {
            if (string.IsNullOrWhiteSpace(supplied.GetValueOrDefault("taxa")))
                throw new InvalidData("Informe a taxa de entrega, inclusive zero quando não houver cobrança.");
            if ((await WaterEventAsync(order.Id, "produtos", ct)).ContainsKey(WaterVessels.TypeKey)
                && string.IsNullOrWhiteSpace(supplied.GetValueOrDefault("modalidade")))
                throw new InvalidData("Selecione a modalidade de venda para registrar a troca ou o saldo de vasilhames.");
            return ValidateFields(stage, supplied);
        }
        if (!string.IsNullOrWhiteSpace(supplied.GetValueOrDefault("taxa")))
            throw new InvalidData("A taxa de entrega vem da condição de preço aplicada ao pedido.");
        var quote = await ResolveWaterQuoteAsync(order, stock, supplied, supply, ct);
        var preview = quote.Preview;
        if (string.IsNullOrEmpty(confirmation)) throw new InvalidData("Calcule a prévia do pedido antes de registrar.");
        if (preview.Token != confirmation) throw new ConcurrentEdit("Os dados ou a tabela mudaram. Calcule uma nova prévia.");
        supplied["taxa"] = Invariant(preview.Amounts.Fee);
        supplied["bairro_pedido"] = preview.District;
        supplied["destino_pedido"] = preview.Address;
        supplied["preco_unitario"] = Invariant(preview.Amounts.UnitPrice);
        supplied["subtotal_pedido"] = Invariant(preview.Amounts.Subtotal);
        supplied["total_pedido"] = Invariant(preview.Amounts.Total);
        supplied["vigencia_preco"] = preview.StartsOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        supplied["revisao_preco"] = quote.PriceVersion.ToString(CultureInfo.InvariantCulture);
        var values = ValidateFields(stage, supplied);
        values.Remove("endereco_pedido");
        values[quote.FromContract ? "__contrato_fornecimento" : "__tabela_preco"] = quote.PriceId.ToString("D");
        if (quote.PublicRequest is Guid publicRequest) values["__pedido_publico"] = publicRequest.ToString("D");
        values["__confirmacao"] = confirmation;
        values["__solicitacao"] = quote.RequestStamp;
        return values;
    }

    private static int WaterQuantity(string? value) =>
        int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var quantity) && quantity > 0
            ? quantity : throw new InvalidData("Informe pelo menos uma unidade no pedido.");

    private static string AddressLine(ClientAddress address) => $"{address.Street}, {address.Number} · {address.City}/{address.State}";
    private static string Invariant(decimal value) => value.ToString(CultureInfo.InvariantCulture);
    private static string WaterInputsStamp(IReadOnlyDictionary<string, string?> input) => AccessService.Hash(JsonSerializer.Serialize(
        input.Where(item => !string.IsNullOrWhiteSpace(item.Value)).OrderBy(item => item.Key, StringComparer.Ordinal)
            .Select(item => new { item.Key, Value = item.Value!.Trim() })));

    private static void CheckWaterReplay(Dictionary<string, string> saved, WorkAction action)
    {
        if (saved.TryGetValue("__confirmacao", out var token)
            && (token != action.PricingQuote || saved["__solicitacao"] != WaterInputsStamp(action.Values ?? [])))
            throw new ConcurrentEdit("Identificador de operação já usado para outro pedido.");
    }

    public static IEnumerable<KeyValuePair<string, string>> DisplayValues(string json) =>
        Parse(json).Where(pair => !pair.Key.StartsWith("__", StringComparison.Ordinal));
}
