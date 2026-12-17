using Tonni.Application;

namespace Tonni.Web;

internal static class SecurityContractApi
{
    public static void MapSecurityContractApi(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/contratos").RequireAuthorization();
        group.MapGet("", (SecurityContracts contracts, string? q, Guid? unidade, string? situacao, int? p, CancellationToken ct) =>
            contracts.ListAsync(q, unidade, situacao, p ?? 1, ct));
        group.MapGet("/unidades", (SecurityContracts contracts, CancellationToken ct) => contracts.SitesAsync(ct));
        group.MapGet("/orcamento/{id:guid}", (SecurityContracts contracts, Guid id, CancellationToken ct) => contracts.QuoteAsync(id, ct));
        group.MapGet("/{id:guid}", (SecurityContracts contracts, Guid id, CancellationToken ct) => contracts.GetAsync(id, ct));
        group.MapPost("", async (SecurityContracts contracts, SecurityContractInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await contracts.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/contratos/{id:D}", new { id });
        });
        group.MapPut("/{id:guid}", async (SecurityContracts contracts, Guid id, SecurityContractInput input, CancellationToken ct) =>
        {
            await contracts.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        group.MapPost("/{id:guid}/decisao", async (SecurityContracts contracts, Guid id, SecurityContractDecision input, CancellationToken ct) =>
        {
            await contracts.DecideAsync(id, input, ct);
            return Results.NoContent();
        });
        group.MapGet("/{id:guid}/pdf", async (SecurityContracts contracts, Guid id, CancellationToken ct) =>
        {
            var document = await contracts.PdfAsync(id, ct);
            return Results.File(document.Bytes, "application/pdf", document.Name);
        });
    }
}
