using Tonni.Application;

namespace Tonni.Web;

internal static class ReceivableReminderApi
{
    public static void MapReceivableReminderApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + ReceivableReminders.Path).RequireAuthorization();
        api.MapGet("", (ReceivableReminders service, CancellationToken ct) => service.SettingsAsync(ct));
        api.MapPut("", async (ReceivableReminders service, ReceivableReminderInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(input, ct);
            return Results.NoContent();
        });
        api.MapPost("/previa", (ReceivableReminders service, ReceivableReminderInput input, CancellationToken ct) =>
            service.PreviewAsync(input, ct));
        api.MapGet("/historico", (ReceivableReminders service, Guid? cobranca, string? situacao, int? p, CancellationToken ct) =>
            service.HistoryAsync(cobranca, situacao, p ?? 1, ct));
    }
}
