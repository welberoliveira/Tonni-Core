using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstPpeApi
{
    private sealed record LotStatus(int Version, bool Active);
    private sealed record PurchaseCancellation(int Version, string? Reason);
    private sealed record SignatureInvite(DateOnly ExpiresOn);
    private sealed record SignatureRevocation(int Version);
    private sealed record TabletSearch(string? Search);
    internal sealed class Filters
    {
        [FromQuery(Name = "pai")] public Guid? Establishment { get; init; }
        [FromQuery(Name = "trabalhador")] public Guid? Worker { get; init; }
        [FromQuery(Name = "q")] public string? Search { get; init; }
        [FromQuery(Name = "ca")] public string? Approval { get; init; }
        [FromQuery(Name = "equipamento")] public string? Equipment { get; init; }
        [FromQuery(Name = "matricula")] public string? Registration { get; init; }
        [FromQuery(Name = "situacao")] public string? Status { get; init; }
        [FromQuery(Name = "de")] public DateOnly? From { get; init; }
        [FromQuery(Name = "ate")] public DateOnly? To { get; init; }
        [FromQuery(Name = "ghe")] public Guid? Group { get; init; }
        [FromQuery(Name = "terceiro")] public Guid? ThirdParty { get; init; }
        [FromQuery(Name = "troca-prevista")] public bool? Due { get; init; }
        [FromQuery(Name = "page")] public int? Page { get; init; }
        public SstPpeFilter ToFilter() => new(Establishment, Worker, Search, Approval, Equipment, Registration, Status, From, To, Group, Due ?? false, ThirdParty);
    }

    public static void MapSstPpeApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/epis").RequireAuthorization();
        api.MapPost("/tablet/buscar", (SstPpe service, TabletSearch input, CancellationToken ct) => service.FindTabletWorkersAsync(input.Search, ct));
        api.MapGet("/tablet/{id:guid}", (SstPpe service, Guid id, int? page, CancellationToken ct) => service.TabletRecordAsync(id, page ?? 1, ct));
        api.MapGet("", (SstPpe service, [AsParameters] Filters filters, CancellationToken ct) =>
            service.ListAsync(filters.ToFilter(), filters.Page ?? 1, ct));
        api.MapGet("/painel", (SstPpe service, [AsParameters] Filters filters, CancellationToken ct) => service.SummaryAsync(filters.ToFilter(), ct));
        api.MapGet("/{id:guid}", (SstPpe service, Guid id, CancellationToken ct) => service.DeliveryAsync(id, ct));
        api.MapPost("", async (SstPpe service, SstPpeDeliveryInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveDeliveryAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/epis/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstPpe service, Guid id, SstPpeDeliveryInput input, CancellationToken ct) =>
        {
            await service.SaveDeliveryAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/baixa", async (SstPpe service, Guid id, SstPpeClose input, CancellationToken ct) =>
        {
            await service.CloseAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/ficha", async (SstPpe service, Guid id, CancellationToken ct) => Pdf(await service.ReceiptAsync(id, ct)));
        api.MapGet("/projetos", (SstPpe service, bool? relatorio, bool? inativos, bool? estabelecimentosInativos, CancellationToken ct) =>
            service.ProjectChoicesAsync(relatorio == true, (estabelecimentosInativos ?? inativos) == true, ct));
        api.MapGet("/fichas", async (SstPpeSheets service, Guid? pai, [FromQuery] Guid[] trabalhador, bool? todos, bool? inativos,
            bool? retroativas, bool? protocolos, DateOnly? de, DateOnly? ate, string? material, Guid? projeto, bool? outrosProjetos,
            bool? estabelecimentosInativos, bool? trabalhadoresInativos, CancellationToken ct) =>
            Pdf(await service.PdfAsync(new(pai, trabalhador, todos ?? false,
                new((estabelecimentosInativos ?? inativos) == true, (trabalhadoresInativos ?? inativos) == true),
                de, ate, material, projeto, outrosProjetos == true),
                retroativas ?? false, ct, protocolos ?? false)));
        api.MapGet("/fichas/previa", (SstPpeSheets service, Guid? pai, [FromQuery] Guid[] trabalhador, bool? todos, bool? inativos,
            bool? retroativas, bool? protocolos, DateOnly? de, DateOnly? ate, string? material, Guid? projeto, bool? outrosProjetos,
            bool? estabelecimentosInativos, bool? trabalhadoresInativos, CancellationToken ct) =>
            service.PreviewAsync(new(pai, trabalhador, todos ?? false,
                new((estabelecimentosInativos ?? inativos) == true, (trabalhadoresInativos ?? inativos) == true),
                de, ate, material, projeto, outrosProjetos == true),
                retroativas ?? false, ct, protocolos ?? false));
        var signatures = api.MapGroup("/assinaturas");
        signatures.MapGet("", (SstPpeSignatures service, Guid? trabalhador, int? page, CancellationToken ct) =>
            service.SignedAsync(trabalhador, page ?? 1, ct));
        signatures.MapGet("/{id:guid}/protocolo", async (SstPpeSignatures service, Guid id, CancellationToken ct) => Pdf(await service.ReceiptAsync(id, ct)));
        signatures.MapGet("/{tipo}/{id:guid}", (SstPpeSignatures service, string tipo, Guid id, CancellationToken ct) =>
            service.HistoryAsync(Pages.SstPpeSignatureFormModel.Kind(tipo), id, ct));
        signatures.MapGet("/termo/{id:guid}/documento", async (SstPpeSignatures service, Guid id, CancellationToken ct) =>
            Pdf(await service.PreviewWorkerTermAsync(id, ct)));
        signatures.MapPost("/{tipo}/{id:guid}", async (SstPpeSignatures service, ProductSession session, HttpRequest request, string tipo, Guid id,
            SignatureInvite input, CancellationToken ct) =>
        {
            var secret = await service.CreateAsync(Pages.SstPpeSignatureFormModel.Kind(tipo), id, input.ExpiresOn, ct);
            return Results.Created($"{request.PathBase}/api/v1/epis/assinaturas/{tipo}/{id:D}",
                new { link = Pages.SstPpeSignatureFormModel.Address(session, request, secret) });
        });
        signatures.MapPost("/{tipo}/{id:guid}/{convite:guid}/revogar", async (SstPpeSignatures service, string tipo, Guid id, Guid convite,
            SignatureRevocation input, CancellationToken ct) =>
        {
            await service.RevokeAsync(Pages.SstPpeSignatureFormModel.Kind(tipo), id, convite, input.Version, ct);
            return Results.NoContent();
        });
        var stock = api.MapGroup("/estoque");
        stock.MapGet("", (SstPpe service, string? q, bool? arquivados, int? page, string? material, CancellationToken ct) =>
            service.LotsAsync(q, arquivados ?? false, page ?? 1, ct, material));
        stock.MapGet("/{id:guid}", (SstPpe service, Guid id, CancellationToken ct) => service.LotAsync(id, ct));
        stock.MapPost("", async (SstPpe service, SstPpeLotInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveLotAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/epis/estoque/{id:D}", new { id });
        });
        stock.MapPut("/{id:guid}", async (SstPpe service, Guid id, SstPpeLotInput input, CancellationToken ct) =>
        {
            await service.SaveLotAsync(id, input, ct);
            return Results.NoContent();
        });
        stock.MapPost("/{id:guid}/movimentos", async (SstPpe service, Guid id, SstPpeEntry input, CancellationToken ct) =>
        {
            await service.MoveStockAsync(id, input, ct);
            return Results.NoContent();
        });
        stock.MapPost("/{id:guid}/situacao", async (SstPpe service, Guid id, LotStatus input, CancellationToken ct) =>
        {
            await service.SetLotActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
        var kits = api.MapGroup("/kits");
        kits.MapGet("", (SstPpe service, string? q, bool? arquivados, int? page, CancellationToken ct) =>
            service.KitsAsync(q, arquivados ?? false, page ?? 1, ct));
        kits.MapGet("/{id:guid}", (SstPpe service, Guid id, CancellationToken ct) => service.KitAsync(id, ct));
        kits.MapPost("", async (SstPpe service, SstPpeKitInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveKitAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/epis/kits/{id:D}", new { id });
        });
        kits.MapPut("/{id:guid}", async (SstPpe service, Guid id, SstPpeKitInput input, CancellationToken ct) =>
        {
            await service.SaveKitAsync(id, input, ct);
            return Results.NoContent();
        });
        kits.MapPost("/{id:guid}/situacao", async (SstPpe service, Guid id, LotStatus input, CancellationToken ct) =>
        {
            await service.SetKitActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
        kits.MapPost("/{id:guid}/entregar", async (SstPpe service, Guid id, SstPpeKitIssueInput input, HttpRequest request, CancellationToken ct) =>
        {
            var delivery = await service.IssueKitAsync(id, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/epis/kits/entregas/{delivery:D}", new { id = delivery });
        });
        kits.MapGet("/entregas", (SstPpe service, Guid? kit, int? page, CancellationToken ct) => service.KitIssuesAsync(kit, page ?? 1, ct));
        kits.MapGet("/entregas/{id:guid}", (SstPpe service, Guid id, CancellationToken ct) => service.KitIssueAsync(id, ct));
        kits.MapGet("/entregas/{id:guid}/ficha", async (SstPpe service, Guid id, CancellationToken ct) => Pdf(await service.KitReceiptAsync(id, ct)));
        var purchases = api.MapGroup("/compras");
        purchases.MapGet("", (SstPpe service, string? q, string? situacao, DateOnly? de, DateOnly? ate, int? page, CancellationToken ct) =>
            service.PurchasesAsync(q, situacao, de, ate, page ?? 1, ct));
        purchases.MapGet("/{id:guid}", (SstPpe service, Guid id, CancellationToken ct) => service.PurchaseAsync(id, ct));
        purchases.MapPost("", async (SstPpe service, SstPpePurchaseInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SavePurchaseAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/epis/compras/{id:D}", new { id });
        });
        purchases.MapPut("/{id:guid}", async (SstPpe service, Guid id, SstPpePurchaseInput input, CancellationToken ct) =>
        {
            await service.SavePurchaseAsync(id, input, ct);
            return Results.NoContent();
        });
        purchases.MapPost("/{id:guid}/cancelar", async (SstPpe service, Guid id, PurchaseCancellation input, CancellationToken ct) =>
        {
            await service.CancelPurchaseAsync(id, input.Version, input.Reason, ct);
            return Results.NoContent();
        });
        purchases.MapPost("/{id:guid}/recebimentos", async (SstPpe service, Guid id, SstPpePurchaseReceiptInput input, HttpRequest request, CancellationToken ct) =>
        {
            var receipt = await service.ReceivePurchaseAsync(id, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/epis/compras/{id:D}/recebimentos/{receipt:D}", new { id = receipt });
        });
        purchases.MapGet("/{id:guid}/recebimentos/{receipt:guid}", (SstPpe service, Guid id, Guid receipt, CancellationToken ct) =>
            service.PurchaseReceiptAsync(id, receipt, ct));
        purchases.MapGet("/{id:guid}/recebimentos/{receipt:guid}/comprovante", async (SstPpe service, Guid id, Guid receipt, CancellationToken ct) =>
            Pdf(await service.PurchaseReceiptPdfAsync(id, receipt, ct)));
    }

    private static IResult Pdf(SstPreventionFile file) => Results.File(file.Content, file.MediaType, file.Name);
}
