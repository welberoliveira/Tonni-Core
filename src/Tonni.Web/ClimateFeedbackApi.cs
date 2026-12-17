using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateFeedbackApi
{
    private sealed record PolicyInput(bool Enabled, bool WhatsApp, int Version);

    internal static void MapClimateFeedbackApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + ClimateFeedback.Path).RequireAuthorization();
        api.MapGet("", (ClimateFeedback service, bool? respondidas, int? p, CancellationToken ct) =>
            service.ReportAsync(respondidas ?? false, p ?? 1, ct));
        api.MapGet("/configuracao", (ClimateFeedback service, CancellationToken ct) => service.PolicyAsync(ct));
        api.MapPut("/configuracao", async (ClimateFeedback service, PolicyInput input, CancellationToken ct) =>
        {
            await service.SavePolicyAsync(input.Enabled, input.WhatsApp, input.Version, ct);
            return Results.NoContent();
        });
    }
}
