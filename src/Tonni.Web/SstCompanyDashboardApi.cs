using Tonni.Application;

namespace Tonni.Web;

internal static class SstCompanyDashboardApi
{
    public static void MapSstCompanyDashboardApi(this WebApplication app)
    {
        app.MapGet("/api/v1/painel-empregador",
            (SstCompanyDashboard service, HttpResponse response, string? grupo, Guid? empregador, Guid? pai,
                string? periodo, DateOnly? de, DateOnly? ate, int? p, CancellationToken ct) =>
            {
                response.Headers.CacheControl = "no-store";
                return service.ReadAsync(new(grupo, empregador, pai, periodo, de, ate, p), ct);
            }).RequireAuthorization();
    }
}
