using Tonni.Application;

namespace Tonni.Web;

internal static class WorkshopCommercialApi
{
    public static void MapWorkshopCommercialApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + WorkshopCommercialSettings.Path).RequireAuthorization();
        api.MapGet("", (WorkshopCommercialSettings settings, CancellationToken ct) => settings.GetAsync(ct));
        api.MapPut("", async (WorkshopCommercialSettings settings, WorkshopCommercialDefaults input, CancellationToken ct) =>
        {
            await settings.SaveAsync(input, ct);
            return Results.NoContent();
        });
    }
}
