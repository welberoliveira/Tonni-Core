using Tonni.Application;

namespace Tonni.Web;

internal static class RentalReportScheduleApi
{
    public static void MapRentalReportScheduleApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + RentalReportSchedules.Path).RequireAuthorization();
        api.MapGet("", (RentalReportSchedules service, string? q, bool? pausados, int? p, CancellationToken ct) =>
            service.ListAsync(q, pausados == true, p ?? 1, ct));
        api.MapGet("/opcoes", (RentalReportSchedules service, CancellationToken ct) => service.OptionsAsync(ct));
        api.MapPost("/previa", (RentalReportSchedules service, RentalReportScheduleInput input, CancellationToken ct) => service.PreviewAsync(input, ct));
        api.MapGet("/{id:guid}", (RentalReportSchedules service, Guid id, int? p, CancellationToken ct) => service.ReadAsync(id, p ?? 1, ct));
        api.MapPost("", async (RentalReportSchedules service, RentalReportScheduleInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{RentalReportSchedules.Path}/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (RentalReportSchedules service, Guid id, RentalReportScheduleInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPut("/{id:guid}/situacao", async (RentalReportSchedules service, Guid id, StatusInput input, CancellationToken ct) =>
        {
            await service.ChangeStatusAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
    }

    private sealed record StatusInput(int Version, bool Active);
}
