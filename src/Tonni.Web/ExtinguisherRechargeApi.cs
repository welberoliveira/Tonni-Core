using Tonni.Application;

namespace Tonni.Web;

internal static class ExtinguisherRechargeApi
{
    private sealed record PlanChange(bool Active, int Version);
    private sealed record Cycle(Guid Operation, int Version);

    public static void MapExtinguisherRechargeApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/recargas-programadas").RequireAuthorization();
        api.MapGet("", (ExtinguisherRechargePlans plans, string? q, string? situacao, int? page, int? size, CancellationToken ct) =>
            plans.ListAsync(q, situacao, ExtinguisherAgendaModelDate.Today, page ?? 1, size ?? 25, ct));
        api.MapGet("/{id:guid}", (ExtinguisherRechargePlans plans, Guid id, CancellationToken ct) => plans.GetAsync(id, ct));
        api.MapGet("/{id:guid}/historico", (ExtinguisherRechargePlans plans, Guid id, int? page, int? size, CancellationToken ct) =>
            plans.HistoryAsync(id, page ?? 1, size ?? 25, ct));
        api.MapPost("", async (ExtinguisherRechargePlans plans, RechargePlanInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await plans.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/recargas-programadas/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ExtinguisherRechargePlans plans, Guid id, RechargePlanInput input, CancellationToken ct) =>
        {
            await plans.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (ExtinguisherRechargePlans plans, Guid id, PlanChange input, CancellationToken ct) =>
        {
            await plans.SetActiveAsync(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/agenda", async (ExtinguisherRechargePlans plans, Guid id, Cycle input, CancellationToken ct) =>
            Results.Ok(new { appointmentId = await plans.GenerateAsync(id, input.Operation, input.Version, ct) }));
        var documents = api.MapGroup("/{id:guid}" + ExtinguisherRechargeDocuments.Suffix);
        documents.MapGet("", (ExtinguisherRechargeDocuments service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        documents.MapGet("/pdf", async (ExtinguisherRechargeDocuments service, Guid id, bool? incluirValor, CancellationToken ct) =>
        {
            var pdf = await service.PdfAsync(id, incluirValor ?? false, ct);
            return Results.File(pdf.Content, "application/pdf", pdf.Name);
        });
        documents.MapPost("/email", async (ExtinguisherRechargeDocuments service, Guid id, RechargeContactInput input,
            HttpRequest request, CancellationToken ct) =>
        {
            var dispatch = await service.QueueEmailAsync(id, input, ct);
            return Results.Accepted($"{request.PathBase}/api/v1/recargas-programadas/{id:D}/documento", new { id = dispatch });
        });
        documents.MapPost("/whatsapp", (ExtinguisherRechargeDocuments service, Guid id, RechargeContactInput input, CancellationToken ct) =>
            service.WhatsAppAsync(id, input, ct));
    }
}
