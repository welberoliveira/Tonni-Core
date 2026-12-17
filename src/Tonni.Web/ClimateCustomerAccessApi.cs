using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateCustomerAccessApi
{
    private sealed record AccessAction(int Version, bool Renew, bool Send = false);

    internal static void MapClimateCustomerAccessApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/clientes/{cliente:guid}/espaco").RequireAuthorization();
        api.MapGet("", (ClimateCustomerSpace space, HttpResponse response, Guid cliente, string? aba, Guid? local,
            string? situacao, int? p, Guid? equipamento, CancellationToken ct) =>
        {
            ClimateCustomerBrowserSession.Protect(response);
            return space.PreviewAsync(cliente, aba, local, situacao, p ?? 1, ct, equipamento);
        });
        api.MapGet("/acessos", (ClimateCustomerSpace space, Guid cliente, int? p, CancellationToken ct) =>
            space.MembersAsync(cliente, p ?? 1, ct));
        api.MapGet("/acessos/{id:guid}", (ClimateCustomerSpace space, Guid cliente, Guid id, CancellationToken ct) =>
            space.MemberAsync(cliente, id, ct));
        api.MapPost("/acessos", async (ClimateCustomerSpace space, ProductSession session, HttpRequest request, Guid cliente,
            ClimateCustomerInvitation input, CancellationToken ct) =>
        {
            var id = await space.SaveAsync(cliente, null, input, session.PublicOrigin, ct);
            return Results.Created($"{request.PathBase}/api/v1/clientes/{cliente:D}/espaco/acessos/{id:D}", new { id });
        });
        api.MapPut("/acessos/{id:guid}", async (ClimateCustomerSpace space, ProductSession session, Guid cliente, Guid id,
            ClimateCustomerInvitation input, CancellationToken ct) =>
        {
            await space.SaveAsync(cliente, id, input, session.PublicOrigin, ct);
            return Results.NoContent();
        });
        api.MapPost("/acessos/{id:guid}/situacao", async (ClimateCustomerSpace space, ProductSession session, Guid cliente, Guid id,
            AccessAction input, CancellationToken ct) =>
        {
            await space.SetAsync(cliente, id, input.Version, input.Renew, input.Send, session.PublicOrigin, ct);
            return Results.NoContent();
        });
    }
}
