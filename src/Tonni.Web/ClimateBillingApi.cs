using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateBillingApi
{
    private sealed record CancelBill(int Version, bool Cancel, string? Reason);
    private sealed record AssignCostCenter(int Version, Guid? CostCenterId);
    private sealed record ReversePayment(Guid Operation, int Version, string? Reason);
    private sealed record MonthRequest(DateOnly Due);
    private sealed record GenerateRecurrence(int Version, DateOnly Due);
    private sealed record ActivateRecurrence(int Version, bool Active);

    private sealed record DirectoryQuery(string? Q, string? Tipo, string? Status, string? Situacao, Guid? Contrato,
        Guid? Ordem, Guid? Recorrencia, Guid? Cliente, string? Origem, DateOnly? Inicio, DateOnly? Fim, string? Periodo,
        int? Page, int? P, int? Tamanho, Guid? Categoria, Guid? Fornecedor, Guid? Centro)
    {
        public ClimateBillFilter Filter() => new(Q, Tipo, Situacao ?? Status, Contrato, Ordem, Recorrencia, Cliente, Origem, Inicio, Fim,
            Periodo, P ?? Page ?? 1, Tamanho ?? 25, Categoria, Fornecedor, Centro);
    }

    public static void MapClimateBillingApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/recebimentos").RequireAuthorization();
        api.MapGet("", (ClimateBilling billing, [AsParameters] DirectoryQuery query, CancellationToken ct) =>
            billing.ReadListAsync(query.Filter(), false, ct));
        api.MapGet("/carteira", (ClimateBilling billing, [AsParameters] DirectoryQuery query, CancellationToken ct) =>
            billing.DirectoryAsync(query.Filter(), ct));
        api.MapGet("/{id:guid}", (ClimateBilling billing, Guid id, CancellationToken ct) => billing.GetAsync(id, ct));
        api.MapGet("/fechamento", (ClimateBilling billing, Guid? cliente, DateOnly? inicio, DateOnly? fim, CancellationToken ct) =>
            billing.ClosingOptionsAsync(cliente, inicio, fim, ct));
        api.MapPost("/fechamento", async (ClimateBilling billing, ClimateClosingInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await billing.CloseOrdersAsync(input, ct);
            return Results.Created($"{request.PathBase}/api/v1/recebimentos/{id:D}", new { id });
        });
        api.MapPost("", async (ClimateBilling billing, ClimateBillInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await billing.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/recebimentos/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ClimateBilling billing, Guid id, ClimateBillInput input, CancellationToken ct) =>
        {
            await billing.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/centro-custo", async (ClimateBilling billing, Guid id, AssignCostCenter input, CancellationToken ct) =>
        {
            if (input.CostCenterId is not Guid center) throw new InvalidData("Informe o centro de custo.");
            await billing.SetCostCenterAsync(id, input.Version, center, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (ClimateBilling billing, Guid id, CancelBill input, CancellationToken ct) =>
        {
            await billing.CancelAsync(id, input.Version, input.Cancel, input.Reason, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/baixas", async (ClimateBilling billing, Guid id, ClimatePaymentInput input, CancellationToken ct) =>
            new { id = await billing.PayAsync(id, input, ct) });
        api.MapPost("/{id:guid}/baixas/{payment:guid}/estornar", async (ClimateBilling billing, Guid id, Guid payment, ReversePayment input, CancellationToken ct) =>
            new { id = await billing.ReverseAsync(id, payment, input.Operation, input.Version, input.Reason, ct) });
        api.MapPost("/ordem/{id:guid}", async (ClimateBilling billing, Guid id, CancellationToken ct) =>
            new { id = await billing.RegisterOrderAsync(id, ct) });
        app.MapGet("/api/v1/contratos/{id:guid}/mensalidade", (ClimateBilling billing, Guid id, CancellationToken ct) => billing.StatusAsync(id, ct)).RequireAuthorization();
        app.MapPost("/api/v1/contratos/{id:guid}/mensalidade", async (ClimateBilling billing, Guid id, MonthRequest input, CancellationToken ct) =>
            new { id = await billing.GenerateMonthlyAsync(id, input.Due, ct) }).RequireAuthorization();
        var recurrences = api.MapGroup("/recorrencias");
        recurrences.MapGet("", (ClimateBilling billing, string? q, string? tipo, bool? arquivados, int? page, CancellationToken ct) =>
            billing.RecurrencesAsync(q, tipo, arquivados ?? false, page ?? 1, ct));
        recurrences.MapGet("/{id:guid}", (ClimateBilling billing, Guid id, CancellationToken ct) => billing.RecurrenceAsync(id, ct));
        recurrences.MapPost("", async (ClimateBilling billing, ClimateRecurrenceInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await billing.SaveRecurrenceAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/recebimentos/recorrencias/{id:D}", new { id });
        });
        recurrences.MapPut("/{id:guid}", async (ClimateBilling billing, Guid id, ClimateRecurrenceInput input, CancellationToken ct) =>
        {
            await billing.SaveRecurrenceAsync(id, input, ct);
            return Results.NoContent();
        });
        recurrences.MapPost("/{id:guid}/situacao", async (ClimateBilling billing, Guid id, ActivateRecurrence input, CancellationToken ct) =>
        {
            await billing.SetRecurrenceActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
        recurrences.MapPost("/{id:guid}/gerar", async (ClimateBilling billing, Guid id, GenerateRecurrence input, CancellationToken ct) =>
            new { id = await billing.GenerateRecurrenceAsync(id, input.Version, input.Due, ct) });
    }
}
