using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateManagementReportsApi
{
    public static void MapClimateManagementReportsApi(this WebApplication app)
    {
        var routes = app.MapGroup("/api/v1" + ClimateManagementReports.Path).RequireAuthorization();
        routes.MapGet("/{tipo}", (ClimateManagementReports service, string tipo, DateOnly? inicio, DateOnly? fim, int? dias, string? q,
            Guid? cliente, string? situacao, string? equipamento, string? refrigerante, int? capacidadeMinima, int? capacidadeMaxima,
            int? pagina, CancellationToken ct) => service.ReadAsync(tipo, new(inicio, fim, dias, q, cliente, situacao, equipamento,
                refrigerante, capacidadeMinima, capacidadeMaxima, pagina ?? 1), false, ct));
    }
}
