using System.Globalization;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateClientRoutes
{
    public static string Directory(HttpRequest request, ClimateClientFilter filter, Guid? id = null)
    {
        var parameters = Query(filter);
        parameters["id"] = id?.ToString("D");
        return QueryHelpers.AddQueryString(request.PathBase + "/clientes", parameters);
    }

    public static string Form(HttpRequest request, ClimateClientFilter filter, Guid? id)
    {
        var path = id is Guid client ? $"/clientes/{client:D}/editar" : "/clientes/novo";
        return QueryHelpers.AddQueryString(request.PathBase + path, Query(filter));
    }

    private static Dictionary<string, string?> Query(ClimateClientFilter filter) => new()
    {
        ["q"] = string.IsNullOrWhiteSpace(filter.Search) ? null : filter.Search,
        ["portal"] = filter.OwnAccess ? "true" : null,
        ["situacao"] = filter.Status is "todos" or "inativos" ? filter.Status : null,
        ["p"] = filter.Page is > 1 ? filter.Page.Value.ToString(CultureInfo.InvariantCulture) : null,
        ["tamanho"] = filter.Size.HasValue && filter.Size != 25 && CompanyService.ClimateClientPageSizes.Contains(filter.Size.Value)
            ? filter.Size.Value.ToString(CultureInfo.InvariantCulture) : null
    };
}
