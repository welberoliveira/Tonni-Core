using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateCashAccountsApi
{
    private sealed record ActiveInput(int Version, bool Active);

    internal static void MapClimateCashAccountsApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + ClimateCashAccounts.Path).RequireAuthorization();
        api.MapGet("", (ClimateCashAccounts accounts, CancellationToken ct) => accounts.ListAsync(ct));
        api.MapGet("/{id:guid}", (ClimateCashAccounts accounts, Guid id, DateOnly? inicio, DateOnly? fim, int? pagina, CancellationToken ct) =>
            accounts.StatementAsync(id, new(inicio, fim, pagina ?? 1), false, ct));
        api.MapPost("", async (ClimateCashAccounts accounts, ClimateCashAccountInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await accounts.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{ClimateCashAccounts.Path}/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ClimateCashAccounts accounts, Guid id, ClimateCashAccountInput input, CancellationToken ct) =>
        {
            await accounts.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (ClimateCashAccounts accounts, Guid id, ActiveInput input, CancellationToken ct) =>
        {
            await accounts.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
    }
}
