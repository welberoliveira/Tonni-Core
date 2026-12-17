using Tonni.Application;

namespace Tonni.Web;

internal static class CompanyIntegrationsApi
{
    private sealed record IntegrationActivation(bool Active, int Version);

    public static void MapCompanyIntegrationsApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/integracoes").RequireAuthorization();
        api.MapGet("", (CompanyIntegrations service, Guid? filial, CancellationToken ct) => service.ListAsync(filial, ct));
        api.MapGet("/{id:guid}", (CompanyIntegrations service, Guid id, Guid? filial, int? page, CancellationToken ct) =>
            service.DetailAsync(id, filial, ct, page ?? 1));
        api.MapGet("/{id:guid}/verificacoes/{check:guid}", (CompanyIntegrations service, Guid id, Guid check, Guid? filial,
            CancellationToken ct) => service.HistoryAsync(id, check, filial, ct));
        api.MapPost("/previa", (CompanyIntegrations service, Guid? filial, IntegrationInput input, CancellationToken ct) =>
            service.PreviewAsync(null, filial, input, ct));
        api.MapPost("/{id:guid}/previa", (CompanyIntegrations service, Guid id, Guid? filial, IntegrationInput input, CancellationToken ct) =>
            service.PreviewAsync(id, filial, input, ct));
        api.MapPost("", async (CompanyIntegrations service, Guid? filial, IntegrationInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, filial, input, ct);
            return Results.Created(Link(request, id, filial), new { id });
        });
        api.MapPut("/{id:guid}", async (CompanyIntegrations service, Guid id, Guid? filial, IntegrationInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, filial, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (CompanyIntegrations service, Guid id, Guid? filial, IntegrationActivation input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, filial, input.Active, input.Version, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/verificacoes", async (CompanyIntegrations service, Guid id, Guid? filial, IntegrationVerificationInput input,
            HttpRequest request, CancellationToken ct) =>
        {
            var check = await service.QueueAsync(id, filial, input, ct);
            return Results.Accepted(Link(request, id, filial, $"/verificacoes/{check:D}"), new { id = check });
        });
    }

    private static string Link(HttpRequest request, Guid id, Guid? branch, string suffix = "") =>
        $"{request.PathBase}/api/v1/integracoes/{id:D}{suffix}" + (branch.HasValue ? $"?filial={branch:D}" : "");
}
