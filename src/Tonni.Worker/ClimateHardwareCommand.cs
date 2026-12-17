using System.Text.Json;
using System.Text.Json.Serialization;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Worker;

internal static class ClimateHardwareCommand
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private sealed record Request(string? Action, Guid? Company, Guid? Branch, Guid? Order, int Version,
        string? Situation, int? Page, Guid? OfferId, ClimateHardwareOfferInput? Offer, ClimateHardwareSettlement? Payment, ClimateHardwareShipment? Shipment);

    internal static async Task RunAsync(CancellationToken ct)
    {
        var file = new FileInfo(Need("TONNI_CLIMATE_HARDWARE_INPUT"));
        if (file.Length > 65_536) throw new InvalidOperationException("O arquivo deve ter até 64 KB.");
        await using var input = file.OpenRead();
        var request = await JsonSerializer.DeserializeAsync<Request>(input, Json, ct)
            ?? throw new InvalidData("Informe os dados da operação.");
        var operatorName = Need("TONNI_CLIMATE_HARDWARE_OPERATOR");
        await using var db = LocalBootstrap.Connect(Need("TONNI_CLIMATE_HARDWARE_DATABASE"), Products.Find("climatizacao")!);
        var shop = new ClimateHardwareFulfillment(db);
        var scope = request.Company.GetValueOrDefault() != Guid.Empty && request.Branch.GetValueOrDefault() != Guid.Empty
            && request.Order.GetValueOrDefault() != Guid.Empty;
        var (company, branch, id) = (request.Company.GetValueOrDefault(), request.Branch.GetValueOrDefault(), request.Order.GetValueOrDefault());

        object result = request.Action switch
        {
            "listar-ofertas" => await shop.OffersAsync(ct),
            "historico-oferta" when request.OfferId is Guid key => await shop.HistoryAsync(key, ct),
            "publicar-oferta" when request.Offer is { } offer => await shop.PublishAsync(offer, operatorName, ct),
            "listar-pedidos" => await shop.QueueAsync(request.Company, request.Situation, request.Page ?? 1, ct),
            "consultar-pedido" when scope => await shop.GetAsync(company, branch, id, ct),
            "confirmar-pagamento" when scope && request.Payment is { } payment =>
                new { version = await shop.ConfirmAsync(company, branch, id, request.Version, payment, operatorName, ct) },
            "registrar-envio" when scope && request.Shipment is { } shipment =>
                new { version = await shop.ShipAsync(company, branch, id, request.Version, shipment, operatorName, ct) },
            "registrar-entrega" when scope =>
                new { version = await shop.DeliverAsync(company, branch, id, request.Version, operatorName, ct) },
            "cancelar-pedido" when scope => await CancelAsync(shop, company, branch, id, request.Version, operatorName, ct),
            _ => throw new InvalidData("Confira a ação e informe empresa, filial e pedido para operações de atendimento.")
        };
        Console.WriteLine(JsonSerializer.Serialize(result, Json));
    }

    private static async Task<object> CancelAsync(ClimateHardwareFulfillment shop, Guid company, Guid branch, Guid id, int version,
        string actor, CancellationToken ct)
    {
        await shop.CancelAsync(company, branch, id, version, actor, ct);
        return new { cancelled = true };
    }

    private static string Need(string name) => Environment.GetEnvironmentVariable(name) is { } value && !string.IsNullOrWhiteSpace(value)
        ? value : throw new InvalidOperationException($"Configure {name}.");
}
