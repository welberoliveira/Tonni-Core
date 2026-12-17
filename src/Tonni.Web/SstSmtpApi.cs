using Tonni.Application;

namespace Tonni.Web;

internal static class SstSmtpApi
{
    public static void MapSstSmtpApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + SstSmtpSettings.Path).RequireAuthorization().AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
        api.MapGet("", (SstSmtpSettings service, CancellationToken ct) => service.ReadAsync(ct));
        api.MapPut("", async (SstSmtpSettings service, SstSmtpInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(input, ct);
            return Results.NoContent();
        });
        api.MapPost("/testes", async (SstSmtpSettings service, SstSmtpTestInput input, CancellationToken ct) =>
            Results.Accepted(value: new { teste = await service.TestAsync(input, ct) }));
    }
}
