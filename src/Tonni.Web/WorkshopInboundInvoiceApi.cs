using Tonni.Application;

namespace Tonni.Web;

internal static class WorkshopInboundInvoiceApi
{
    public static void MapWorkshopInboundInvoiceApi(this WebApplication app)
    {
        var routes = app.MapGroup("/api/v1" + WorkshopInboundInvoices.Path).RequireAuthorization();
        routes.MapGet("", (WorkshopInboundInvoices service, string? q, string? situacao, string? ambiente, string? origem,
            DateOnly? inicio, DateOnly? fim, int? p, CancellationToken ct) =>
            service.BrowseAsync(q, situacao, ambiente, origem, inicio, fim, p ?? 1, ct));
        routes.MapGet("/{id:guid}", (WorkshopInboundInvoices service, Guid id, CancellationToken ct) => service.GetAsync(id, ct));
        routes.MapGet("/{id:guid}/compras", async (WorkshopInboundInvoices service, Guid id, string? q, CancellationToken ct) =>
            await service.PurchaseChoicesAsync((await service.GetAsync(id, ct)).Note, q, ct));
        routes.MapGet("/{id:guid}/xml", async (WorkshopInboundInvoices service, Guid id, CancellationToken ct) =>
            Results.File(await service.DownloadAsync(id, ct), "application/xml", "nfe-recebida.xml"));
        routes.MapPost("", async (WorkshopInboundInvoices service, HttpRequest request, CancellationToken ct) =>
        {
            service.Require();
            if (!request.HasFormContentType) throw new InvalidData("Envie o XML processado da NF-e em um formulário.");
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1) throw new InvalidData("Envie um XML por importação.");
            var id = await service.ImportAsync(await FiscalApi.ReadNfeAsync(form.Files.GetFile("arquivo"), ct), ct);
            return Results.Created($"{request.PathBase}{WorkshopInboundInvoices.Path}/{id:D}", new { id });
        });
        routes.MapPut("/{id:guid}", async (WorkshopInboundInvoices service, Guid id, WorkshopInboundReview input, CancellationToken ct) =>
        {
            await service.ReviewAsync(id, input, ct);
            return Results.NoContent();
        });
        routes.MapPost("/{id:guid}/situacao", async (WorkshopInboundInvoices service, Guid id, ArchiveInput input, CancellationToken ct) =>
        {
            await service.SetArchivedAsync(id, input.Version, input.Archived, ct);
            return Results.NoContent();
        });
    }

    internal sealed record ArchiveInput(int Version, bool Archived);
}
