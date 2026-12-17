using Tonni.Application;

namespace Tonni.Web;

internal static class ReceivablePixApi
{
    public static void MapReceivablePixApi(this WebApplication app)
    {
        var settings = app.MapGroup("/api/v1/pix/configuracao").RequireAuthorization();
        settings.MapGet("", (ReceivablePix service, CancellationToken ct) => service.SettingsAsync(ct));
        settings.MapPut("", async (ReceivablePix service, ReceivablePixSettingsInput input, CancellationToken ct) =>
        {
            await service.SaveSettingsAsync(input, ct);
            return Results.NoContent();
        });
        var title = app.MapGroup("/api/v1/contas-a-receber/{id:guid}/pix").RequireAuthorization();
        title.MapGet("", (ReceivablePix service, Guid id, int? parcela, Guid? cobranca, HttpContext http, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            return service.ViewAsync(id, parcela, cobranca, ct);
        });
        title.MapPost("", async (ReceivablePix service, Guid id, ReceivablePixRequest input, HttpRequest request, CancellationToken ct) =>
        {
            var charge = await service.IssueAsync(id, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/contas-a-receber/{id:D}/pix?cobranca={charge:D}", new { id = charge });
        });
    }
}
