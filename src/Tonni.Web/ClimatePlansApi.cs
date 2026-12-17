using Tonni.Application;

namespace Tonni.Web;

internal static class ClimatePlansApi
{
    private sealed record Status(bool Active, int Version);
    private sealed record Cycle(Guid Operation, int Version);
    private sealed record SignatureRevocation(int Version);

    public static void MapClimatePlansApi(this WebApplication app)
    {
        var contracts = app.MapGroup("/api/v1/contratos").RequireAuthorization();
        contracts.MapGet("", (ClimatePlans service, string? q, bool? arquivados, int? page, CancellationToken ct) =>
            service.ContractsAsync(q, arquivados ?? false, page ?? 1, ct));
        contracts.MapGet("/{id:guid}", async (ClimatePlans service, Guid id, CancellationToken ct) =>
            new { contract = await service.ContractAsync(id, ct), equipment = await service.AssetsAsync(id, ct) });
        contracts.MapPost("", async (ClimatePlans service, ClimateContractInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveContractAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/contratos/{id:D}", new { id });
        });
        contracts.MapPut("/{id:guid}", async (ClimatePlans service, Guid id, ClimateContractInput input, CancellationToken ct) =>
        {
            await service.SaveContractAsync(id, input, ct);
            return Results.NoContent();
        });
        contracts.MapPost("/{id:guid}/situacao", async (ClimatePlans service, Guid id, Status status, CancellationToken ct) =>
        {
            await service.SetContractActiveAsync(id, status.Active, status.Version, ct);
            return Results.NoContent();
        });
        contracts.MapGet("/{id:guid}/renovacoes", (ClimatePlans service, Guid id, CancellationToken ct) => service.RenewalsAsync(id, ct));
        contracts.MapPost("/{id:guid}/renovacoes/previa", (ClimatePlans service, Guid id, ClimateRenewalInput input, CancellationToken ct) =>
            service.PreviewRenewalAsync(id, input, ct));
        contracts.MapPost("/{id:guid}/renovacoes", async (ClimatePlans service, Guid id, ClimateRenewalInput input, HttpRequest request, CancellationToken ct) =>
        {
            var renewal = await service.RenewContractAsync(id, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/contratos/{id:D}/renovacoes/{renewal:D}/pdf", new { id = renewal });
        });
        contracts.MapGet("/{id:guid}/renovacoes/{renewal:guid}/pdf", async (ClimatePlans service, Guid id, Guid renewal, CancellationToken ct) =>
        {
            var file = await service.RenewalPdfAsync(id, renewal, ct);
            return Results.File(file.Content, "application/pdf", file.FileName);
        });
        var signatures = contracts.MapGroup("/{contract:guid}/renovacoes/{renewal:guid}/assinatura");
        signatures.MapGet("", (ClimateRenewalSignatures service, Guid contract, Guid renewal, CancellationToken ct) =>
            service.HistoryAsync(contract, renewal, ct));
        signatures.MapPost("", async (ClimateRenewalSignatures service, ProductSession session, HttpRequest request, Guid contract, Guid renewal,
            ClimateSigningInput input, CancellationToken ct) =>
        {
            var secret = await service.CreateAsync(contract, renewal, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/contratos/{contract:D}/renovacoes/{renewal:D}/assinatura",
                new { link = Pages.ClimateRenewalSignatureFormModel.Address(session, request, secret) });
        });
        signatures.MapPost("/{invite:guid}/revogar", async (ClimateRenewalSignatures service, Guid contract, Guid renewal, Guid invite,
            SignatureRevocation input, CancellationToken ct) =>
        {
            await service.RevokeAsync(contract, renewal, invite, input.Version, ct);
            return Results.NoContent();
        });
        signatures.MapGet("/{invite:guid}/comprovante", async (ClimateRenewalSignatures service, Guid contract, Guid renewal, Guid invite, CancellationToken ct) =>
        {
            var file = await service.ReceiptAsync(contract, renewal, invite, ct);
            return Results.File(file.Content, "application/pdf", file.Name);
        });

        var routines = app.MapGroup("/api/v1/rotinas").RequireAuthorization();
        routines.MapGet("", (ClimatePlans service, string? q, bool? arquivados, Guid? contrato, Guid? equipamento, int? page, CancellationToken ct) =>
            service.RoutinesAsync(q, arquivados ?? false, contrato, equipamento, page ?? 1, ct));
        routines.MapGet("/{id:guid}", (ClimatePlans service, Guid id, CancellationToken ct) => service.RoutineAsync(id, ct));
        routines.MapGet("/{id:guid}/ciclos", (ClimatePlans service, Guid id, int? page, CancellationToken ct) => service.HistoryAsync(id, page ?? 1, ct));
        routines.MapPost("", async (ClimatePlans service, ClimateRoutineInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveRoutineAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/rotinas/{id:D}", new { id });
        });
        routines.MapPut("/{id:guid}", async (ClimatePlans service, Guid id, ClimateRoutineInput input, CancellationToken ct) =>
        {
            await service.SaveRoutineAsync(id, input, ct);
            return Results.NoContent();
        });
        routines.MapPost("/{id:guid}/situacao", async (ClimatePlans service, Guid id, Status status, CancellationToken ct) =>
        {
            await service.SetRoutineActiveAsync(id, status.Active, status.Version, ct);
            return Results.NoContent();
        });
        routines.MapPost("/{id:guid}/gerar", async (ClimatePlans service, Guid id, Cycle cycle, CancellationToken ct) =>
            new { order = await service.GenerateAsync(id, cycle.Operation, cycle.Version, ct) });
    }
}
