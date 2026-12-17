using Tonni.Application;

namespace Tonni.Web;

internal static class PestIssuerApi
{
    public static void MapPestIssuerApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + PestIssuer.Path).RequireAuthorization();
        api.MapGet("", (PestIssuer issuer, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return issuer.GetAsync(ct);
        });
        api.MapPut("", async (PestIssuer issuer, PestIssuerChange input, CancellationToken ct) =>
        {
            await issuer.SaveAsync(input, ct);
            return Results.NoContent();
        });
    }
}
