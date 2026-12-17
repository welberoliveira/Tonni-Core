using Tonni.Application;

namespace Tonni.Web;

internal static class CompanySubscriptionApi
{
    private sealed record CancellationInput(int Version);

    internal static void MapCompanySubscriptionApi(this WebApplication app, bool schedulesCancellation)
    {
        var group = app.MapGroup("/api/v1" + SolarPlanPortal.Path).RequireAuthorization();
        group.MapGet("", (SolarPlanPortal subscription, int? p, CancellationToken ct) =>
            subscription.ReadAsync(p ?? 1, ct));
        group.MapPost("/previa", (SolarPlanPortal subscription, SolarPlanRequest input, CancellationToken ct) =>
            subscription.PreviewAsync(input, ct));
        group.MapPost("/faturas", async (SolarPlanPortal subscription, SolarPlanRequest input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await subscription.RequestAsync(input, ct);
            return Results.Created($"{request.PathBase}/api/v1{SolarPlanPortal.Path}/faturas/{id:D}", new { id });
        });
        group.MapGet("/faturas/{id:guid}", (SolarPlanPortal subscription, Guid id, CancellationToken ct) =>
            subscription.InvoiceAsync(id, ct));
        group.MapPost("/faturas/{id:guid}/cancelar", (SolarPlanPortal subscription, Guid id, CancellationInput input, CancellationToken ct) =>
            subscription.CancelInvoiceAsync(id, input.Version, ct));
        group.MapPost("/faturas/{id:guid}/cancelar-assinatura", (SolarPlanPortal subscription, Guid id, CancellationInput input, CancellationToken ct) =>
            subscription.CancelSubscriptionAsync(id, input.Version, ct));
        if (schedulesCancellation)
            group.MapPost("/faturas/{id:guid}/retirar-cancelamento", (SolarPlanPortal subscription, Guid id, CancellationInput input, CancellationToken ct) =>
                subscription.WithdrawCancellationAsync(id, input.Version, ct));
    }
}

