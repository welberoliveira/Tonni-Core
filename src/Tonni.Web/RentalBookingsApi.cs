using Tonni.Application;

namespace Tonni.Web;

internal static class RentalBookingsApi
{
    private sealed record VersionInput(int Version);
    private sealed record CancellationInput(int Version, string? Reason);

    internal static void MapRentalBookingsApi(this WebApplication app)
    {
        app.MapGet("/api/v1" + RentalOperationsDirectory.Path, (RentalOperationsDirectory service, string? q, string? situacao,
            DateOnly? inicio, DateOnly? fim, int? p, CancellationToken ct) => service.ListAsync(new(q, situacao, inicio, fim, p ?? 1), ct))
            .RequireAuthorization();
        var bookings = app.MapGroup("/api/v1/reservas").RequireAuthorization();
        bookings.MapGet("", (RentalBookings service, string? q, string? situacao, int? p, CancellationToken ct) => service.ListAsync(q, situacao, p ?? 1, ct));
        bookings.MapGet("/{id:guid}", (RentalBookings service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        bookings.MapPost("/previa", (RentalBookings service, RentalBookingInput input, CancellationToken ct) => service.PreviewDraftAsync(input, null, ct));
        bookings.MapGet("/{id:guid}/disponibilidade", (RentalBookings service, Guid id, CancellationToken ct) => service.PreviewAsync(id, ct));
        bookings.MapPost("", async (RentalBookings service, RentalBookingInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/reservas/{id:D}", new { id });
        });
        bookings.MapPut("/{id:guid}", async (RentalBookings service, Guid id, RentalBookingInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        bookings.MapPost("/{id:guid}/bloqueio", async (RentalBookings service, Guid id, VersionInput input, CancellationToken ct) =>
        {
            await service.HoldAsync(id, input.Version, ct);
            return Results.NoContent();
        });
        bookings.MapPost("/{id:guid}/confirmacao", (RentalBookings service, Guid id, VersionInput input, CancellationToken ct) =>
            service.ConfirmAsync(id, input.Version, ct));
        bookings.MapGet("/{id:guid}/cancelamento", (RentalBookings service, Guid id, CancellationToken ct) => service.PreviewCancelAsync(id, ct));
        bookings.MapPost("/{id:guid}/cancelamento", async (RentalBookings service, Guid id, CancellationInput input, CancellationToken ct) =>
        {
            await service.CancelAsync(id, input.Version, input.Reason, ct);
            return Results.NoContent();
        });
    }
}
