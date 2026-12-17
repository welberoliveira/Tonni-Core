using Tonni.Application;

namespace Tonni.Web;

internal static class WaterVesselsApi
{
    private sealed record CancelLoan(int Version, string? Reason);

    public static void MapWaterVesselsApi(this WebApplication app)
    {
        var stock = app.MapGroup("/api/v1/vasilhames").RequireAuthorization();
        stock.MapGet("", (WaterVessels vessels, Guid? cliente, Guid? ordem, Guid? comodato, Guid? vasilhame, string? tipo, int? p, CancellationToken ct) =>
            vessels.LedgerAsync(null, cliente, ordem, comodato, vasilhame, tipo, p ?? 1, ct));
        stock.MapGet("/{id:guid}", async (WaterVessels vessels, Guid id, CancellationToken ct) =>
            (await vessels.LedgerAsync(id, null, null, null, null, null, 1, ct)).Items.SingleOrDefault() ?? throw new MissingRecord());
        stock.MapGet("/saldos", (WaterVessels vessels, Guid? cliente, Guid? vasilhame, int? p, CancellationToken ct) =>
            vessels.BalancesAsync(cliente, vasilhame, p ?? 1, ct));
        stock.MapGet("/tipos", (WaterVessels vessels, CancellationToken ct) => vessels.TypesAsync(ct));
        stock.MapGet("/tipos/{id:guid}", (WaterVessels vessels, Guid id, CancellationToken ct) => vessels.TypeAsync(id, ct));
        stock.MapPost("/tipos", async (WaterVessels vessels, VesselTypeInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await vessels.SaveTypeAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/vasilhames/tipos/{id:D}", new { id });
        });
        stock.MapPut("/tipos/{id:guid}", async (WaterVessels vessels, Guid id, VesselTypeInput input, CancellationToken ct) =>
        {
            await vessels.SaveTypeAsync(id, input, ct);
            return Results.NoContent();
        });
        stock.MapPost("/previa", (WaterVessels vessels, VesselMovementInput input, CancellationToken ct) => vessels.PreviewAsync(input, ct));
        stock.MapPost("", async (WaterVessels vessels, VesselMovementInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await vessels.MoveAsync(input, ct);
            return Results.Created($"{request.PathBase}/api/v1/vasilhames/{id:D}", new { id });
        });

        var loan = app.MapGroup("/api/v1/comodato").RequireAuthorization();
        loan.MapGet("", (WaterLoans loans, Guid? cliente, Guid? vasilhame, string? situacao, string? q, int? p, CancellationToken ct) =>
            loans.ListAsync(cliente, vasilhame, situacao, q, p ?? 1, ct));
        loan.MapGet("/{id:guid}", (WaterLoans loans, Guid id, CancellationToken ct) => loans.GetAsync(id, ct));
        loan.MapPost("/previa", (WaterLoans loans, WaterLoanInput input, CancellationToken ct) => loans.PreviewAsync(input, ct));
        loan.MapPost("", async (WaterLoans loans, WaterLoanInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await loans.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/comodato/{id:D}", new { id });
        });
        loan.MapPut("/{id:guid}", async (WaterLoans loans, Guid id, WaterLoanInput input, CancellationToken ct) =>
        {
            await loans.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        loan.MapPost("/{id:guid}/entrega/previa", (WaterLoans loans, Guid id, WaterLoanIssue input, CancellationToken ct) => loans.PreviewIssueAsync(id, input, ct));
        loan.MapPost("/{id:guid}/entrega", async (WaterLoans loans, Guid id, WaterLoanIssue input, CancellationToken ct) =>
            new { movement = await loans.IssueAsync(id, input, ct) });
        loan.MapPost("/{id:guid}/devolucao/previa", (WaterLoans loans, Guid id, WaterLoanReturn input, CancellationToken ct) => loans.PreviewReturnAsync(id, input, ct));
        loan.MapPost("/{id:guid}/devolucao", async (WaterLoans loans, Guid id, WaterLoanReturn input, CancellationToken ct) =>
            new { movement = await loans.ReturnAsync(id, input, ct) });
        loan.MapPost("/{id:guid}/cancelar", async (WaterLoans loans, Guid id, CancelLoan input, CancellationToken ct) =>
        {
            await loans.CancelAsync(id, input.Version, input.Reason, ct);
            return Results.NoContent();
        });
        loan.MapGet("/{id:guid}/termo", async (WaterLoans loans, Guid id, CancellationToken ct) =>
        {
            var document = await loans.DocumentAsync(id, ct);
            return Results.File(document.Content, "application/pdf", document.Name);
        });
    }
}
