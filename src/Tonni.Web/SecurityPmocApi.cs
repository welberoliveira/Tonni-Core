using Tonni.Application;

namespace Tonni.Web;

internal static class SecurityPmocApi
{
    public static void MapSecurityPmocApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization();
        api.MapGet(SecurityPmoc.SettingsPath, (SecurityPmoc pmoc, CancellationToken ct) => pmoc.SettingsAsync(ct));
        api.MapPut(SecurityPmoc.SettingsPath, async (SecurityPmoc pmoc, SecurityPmocConfiguration input, CancellationToken ct) =>
        {
            await pmoc.ConfigureAsync(input, ct);
            return Results.NoContent();
        });
        var plans = api.MapGroup("/preventivas/{id:guid}/pmoc");
        plans.MapGet("", (SecurityPmoc pmoc, Guid id, int? p, CancellationToken ct) => pmoc.ReadAsync(id, p ?? 1, ct));
        plans.MapPut("/dados", async (SecurityPmoc pmoc, Guid id, SecurityPmocInput input, CancellationToken ct) =>
        {
            await pmoc.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        plans.MapGet("/previa", (SecurityPmoc pmoc, Guid id, CancellationToken ct) => pmoc.PreviewAsync(id, ct));
        plans.MapPost("/emissoes", (SecurityPmoc pmoc, Guid id, SecurityPmocConfirmation input, CancellationToken ct) => pmoc.IssueAsync(id, input, ct));
        plans.MapGet("/emissoes/{emissao:guid}/arquivo", async (SecurityPmoc pmoc, Guid id, Guid emissao, HttpResponse response, CancellationToken ct) =>
        {
            var file = await pmoc.DownloadAsync(id, emissao, ct);
            response.Headers.CacheControl = "private, no-store";
            return Results.File(file.Content, "application/pdf", file.Name);
        });
    }
}
