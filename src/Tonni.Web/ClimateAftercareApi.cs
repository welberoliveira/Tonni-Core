using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateAftercareApi
{
    private sealed record Issue(int Version);
    private sealed record Archive(int Version, bool Archived, string? Reason);
    private sealed record VisitSubmission(RecordedVisitInput? Visit, RecordedVisitFile[]? Files, string? SignatureDrawing = null)
    {
        public RecordedVisitInput RequiredVisit => Visit ?? throw new InvalidData("Informe os dados da visita.");
    }

    public static void MapClimateAftercareApi(this WebApplication app)
    {
        var visits = app.MapGroup("/api/v1/visitas").RequireAuthorization();
        visits.MapGet("", async (ClimateAftercare service, string? q, Guid? equipamento, DateOnly? inicio, DateOnly? fim, int? page, CancellationToken ct) =>
            (await service.ListAsync(q, equipamento, inicio, fim, page ?? 1, ct)).Take(ClimateAftercare.PageSize));
        visits.MapGet("/{id:guid}", (ClimateAftercare service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct));
        var maintenance = visits.MapGroup("/manutencoes");
        maintenance.MapGet("", (ClimateAftercare service, string? q, Guid? cliente, Guid? local, Guid? equipamento, string? origem, string? situacao,
            DateOnly? inicio, DateOnly? fim, bool? antigas, int? page, int? tamanho, CancellationToken ct) =>
            service.MaintenanceAsync(new(q, cliente, local, equipamento, origem, situacao, inicio, fim, antigas == true,
                page ?? 1, tamanho ?? ClimateAftercare.PageSize), ct));
        maintenance.MapGet("/{id:guid}", (ClimateAftercare service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct, maintenance: true));
        visits.MapPost("/preventivas", async (ClimateVisitRegistration service, ClimatePreventiveVisitInput input,
            HttpRequest request, CancellationToken ct) =>
        {
            var result = await service.RegisterPreventivesAsync(input, ct);
            return Results.Created($"{request.PathBase}/api/v1/visitas/preventivas/{result.Id:D}", result);
        });
        visits.MapGet("/preventivas/{id:guid}", (ClimateVisitRegistration service, Guid id, CancellationToken ct) =>
            service.PreventiveResultAsync(id, ct));
        visits.MapPost("", async (ClimateVisitRegistration service, VisitSubmission input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input.RequiredVisit, input.Files ?? [], ct, input.SignatureDrawing);
            return Results.Created($"{request.PathBase}/api/v1/visitas/{id:D}", new { id });
        });
        visits.MapGet("/{id:guid}/registro", (ClimateVisitRegistration service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct));
        visits.MapPut("/{id:guid}/registro", async (ClimateVisitRegistration service, Guid id, VisitSubmission input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input.RequiredVisit, input.Files ?? [], ct, input.SignatureDrawing);
            return Results.NoContent();
        });
        visits.MapGet("/{id:guid}/arquivos/{file:guid}", async (ClimateVisitRegistration service, Guid id, Guid file, bool? inline, CancellationToken ct) =>
        {
            var asset = await service.FileAsync(id, file, ct);
            return Results.File(asset.Content, asset.MediaType, inline == true && asset.Signature ? null : asset.Name);
        });
        var warranties = app.MapGroup("/api/v1/garantias").RequireAuthorization();
        warranties.MapGet("", async (ClimateAftercare service, string? q, string? situacao, int? page, CancellationToken ct) =>
            (await service.WarrantiesAsync(q, situacao, page ?? 1, ct)).Take(ClimateAftercare.PageSize));
        warranties.MapGet("/{id:guid}", (ClimateAftercare service, Guid id, CancellationToken ct) => service.WarrantyAsync(id, ct));
        var rules = warranties.MapGroup("/regras");
        rules.MapGet("", (ClimateAftercare service, CancellationToken ct) => service.PoliciesAsync(ct));
        rules.MapGet("/{id:guid}", (ClimateAftercare service, Guid id, CancellationToken ct) => service.PolicyAsync(id, ct));
        rules.MapPost("", async (ClimateAftercare service, ClimateWarrantyPolicyInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SavePolicyAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/garantias/regras/{id:D}", new { id });
        });
        rules.MapPut("/{id:guid}", async (ClimateAftercare service, Guid id, ClimateWarrantyPolicyInput input, CancellationToken ct) =>
        {
            await service.SavePolicyAsync(id, input, ct);
            return Results.NoContent();
        });
        warranties.MapPost("", async (ClimateAftercare service, ClimateWarrantyInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/garantias/{id:D}", new { id });
        });
        warranties.MapPut("/{id:guid}", async (ClimateAftercare service, Guid id, ClimateWarrantyInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        warranties.MapPost("/{id:guid}/emitir", async (ClimateAftercare service, Guid id, Issue issue, CancellationToken ct) =>
        {
            await service.IssueAsync(id, issue.Version, ct);
            return Results.NoContent();
        });
        warranties.MapPost("/{id:guid}/situacao", async (ClimateAftercare service, Guid id, Archive state, CancellationToken ct) =>
        {
            await service.ArchiveAsync(id, state.Version, state.Archived, state.Reason, ct);
            return Results.NoContent();
        });
        warranties.MapGet("/{id:guid}/pdf", async (ClimateAftercare service, Guid id, CancellationToken ct) =>
        {
            var file = await service.PdfAsync(id, ct);
            return Results.File(file.Content, "application/pdf", file.Name);
        });
    }
}
