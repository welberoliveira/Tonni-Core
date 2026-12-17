using System.Text.Json;
using System.Text.Json.Serialization;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Worker;

internal static class SolarPlanCommand
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    private sealed record Command(string? Action, Guid Company, SolarPlanOfferChange? Offer, Guid? InvoiceId, SolarPlanPayment? Payment,
        SolarCouponIssue? Coupon, Guid? CouponId, int? Version);

    internal static async Task RunAsync(string slug, CancellationToken ct)
    {
        var product = Products.Find(slug) ?? throw new InvalidOperationException("Informe o segmento da assinatura.");
        var prefix = product.Slug switch
        {
            "climatizacao" => "TONNI_CLIMATE_PLAN_",
            "extintores" => "TONNI_EXTINGUISHER_PLAN_",
            "agua-e-gas" => "TONNI_WATER_PLAN_",
            _ => "TONNI_SOLAR_PLAN_"
        };
        var file = new FileInfo(Need(prefix + "INPUT"));
        if (file.Length > 65_536) throw new InvalidOperationException("O arquivo de instrução deve ter até 64 KB.");
        await using var input = file.OpenRead();
        var request = await JsonSerializer.DeserializeAsync<Command>(input, Json, ct)
            ?? throw new InvalidOperationException("Informe a operação de faturamento da assinatura.");
        await using var db = LocalBootstrap.Connect(Need(prefix + "DATABASE"), product);
        var service = new SolarPlanAdministration(db, TimeProvider.System);
        object result = request.Action switch
        {
            "listar-ofertas" => await service.OffersAsync(ct),
            "listar-cupons" => await service.CouponsAsync(ct),
            "criar-cupom" when request.Coupon is { } coupon => await service.IssueCouponAsync(coupon, Need(prefix + "OPERATOR"), ct),
            "desativar-cupom" when request.CouponId is Guid couponId => new
            {
                desativado = await service.DisableCouponAsync(couponId, Need(prefix + "OPERATOR"), ct)
            },
            "publicar-oferta" when request.Offer is { } offer => await service.ConfigureAsync(offer, ct),
            "listar-faturas" when request.Company != Guid.Empty => await service.InvoicesAsync(request.Company, ct),
            "listar-conferencia-pix" => await service.PixReviewsAsync(request.Company == Guid.Empty ? null : request.Company, ct),
            "cancelar-fatura-em-conferencia" when request.Company != Guid.Empty && request.InvoiceId is Guid review && request.Version is int version =>
                new { cancelada = await service.CancelPixReviewAsync(request.Company, review, version, Need(prefix + "OPERATOR"), ct) },
            "confirmar-pagamento" when request.Company != Guid.Empty && request.InvoiceId is Guid id && request.Payment is { } payment =>
                await service.ConfirmAsync(request.Company, id, payment, Need(prefix + "OPERATOR"), ct),
            _ => throw new InvalidOperationException("Confira a ação e os dados exigidos para faturamento da assinatura.")
        };
        Console.WriteLine(JsonSerializer.Serialize(result, Json));
    }

    private static string Need(string name) => Environment.GetEnvironmentVariable(name) is { } value && !string.IsNullOrWhiteSpace(value)
        ? value : throw new InvalidOperationException($"Configure {name}.");
}
