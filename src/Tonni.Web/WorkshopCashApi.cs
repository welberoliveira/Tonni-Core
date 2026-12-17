using Tonni.Application;

namespace Tonni.Web;

internal static class WorkshopCashApi
{
    private sealed record Situation(int Version, bool Cancel, string? Reason);
    private sealed record CloseMonth(Guid Operation, DateOnly Month, string? Fingerprint);
    private sealed record ReopenMonth(string? Reason);
    private sealed record AccountStatus(int Version, bool Active);

    public static void MapWorkshopCashApi(this WebApplication app, bool rental = false)
    {
        var cash = app.MapGroup("/api/v1/caixa").RequireAuthorization();
        cash.MapGet("", (WorkshopCash service, DateOnly? inicio, DateOnly? fim, string? tipo, string? q, string? categoria, Guid? conta, CancellationToken ct) =>
            service.ReportAsync(inicio, fim, tipo, q, false, ct, categoria, conta));
        if (rental)
        {
            cash.MapGet("/resultado", (WorkshopCash service, DateOnly inicio, DateOnly fim, CancellationToken ct) =>
                service.RentalOverviewAsync(inicio, fim, ct));
            var accounts = cash.MapGroup("/contas");
            accounts.MapGet("", (RentalCashAccounts service, CancellationToken ct) => service.ListAsync(ct));
            accounts.MapGet("/{id:guid}", (RentalCashAccounts service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
            accounts.MapPost("", async (RentalCashAccounts service, RentalCashAccountInput input, HttpRequest request, CancellationToken ct) =>
            {
                var id = await service.SaveAsync(null, input, ct);
                return Results.Created($"{request.PathBase}/api/v1/caixa/contas/{id:D}", new { id });
            });
            accounts.MapPut("/{id:guid}", async (RentalCashAccounts service, Guid id, RentalCashAccountInput input, CancellationToken ct) =>
            {
                await service.SaveAsync(id, input, ct);
                return Results.NoContent();
            });
            accounts.MapPost("/{id:guid}/situacao", async (RentalCashAccounts service, Guid id, AccountStatus input, CancellationToken ct) =>
            {
                await service.SetActiveAsync(id, input.Version, input.Active, ct);
                return Results.NoContent();
            });
        }
        cash.MapGet("/{id:guid}", (WorkshopCash service, Guid id, CancellationToken ct) => service.EntryAsync(id, ct));
        cash.MapPost("/previa", (WorkshopCash service, Guid? id, WorkshopCashInput input, CancellationToken ct) => service.PreviewEntryAsync(id, input, ct));
        cash.MapPost("", async (WorkshopCash service, WorkshopCashInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/caixa/{id:D}", new { id });
        });
        cash.MapPut("/{id:guid}", async (WorkshopCash service, Guid id, WorkshopCashInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        cash.MapPost("/{id:guid}/situacao", async (WorkshopCash service, Guid id, Situation input, CancellationToken ct) =>
        {
            await service.CancelAsync(id, input.Version, input.Cancel, input.Reason, ct);
            return Results.NoContent();
        });

        var closings = app.MapGroup("/api/v1/fechamentos").RequireAuthorization();
        closings.MapGet("", (WorkshopCash service, int? ano, CancellationToken ct) => service.ClosingsAsync(ano ?? WorkshopCash.ThisMonth.Year, ct));
        closings.MapGet("/{id:guid}", (WorkshopCash service, Guid id, CancellationToken ct) => service.ClosingAsync(id, false, ct));
        closings.MapPost("/previa", (WorkshopCash service, CloseMonth input, CancellationToken ct) => service.PreviewAsync(input.Month, ct));
        closings.MapPost("", async (WorkshopCash service, CloseMonth input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.CloseAsync(input.Month, input.Operation, input.Fingerprint, ct);
            return Results.Created($"{request.PathBase}/api/v1/fechamentos/{id:D}", new { id });
        });
        closings.MapPost("/{id:guid}/reabrir", async (WorkshopCash service, Guid id, ReopenMonth input, CancellationToken ct) =>
        {
            await service.ReopenAsync(id, input.Reason, ct);
            return Results.NoContent();
        });
    }
}
