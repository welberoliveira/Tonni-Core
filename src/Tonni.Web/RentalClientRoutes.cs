using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web;

internal static class RentalClientRoutes
{
    public const string ReturnParameter = "voltarClientesLocacao";
    private static readonly HashSet<string> FilterKeys = new(StringComparer.OrdinalIgnoreCase) { "q", "situacao", "indicador", "p" };

    public static string Directory(HttpRequest request, RentalClientFilter filter, Guid? id = null) =>
        QueryHelpers.AddQueryString($"{request.PathBase}/clientes", new Dictionary<string, string?>
        {
            ["q"] = string.IsNullOrWhiteSpace(filter.Search) ? null : filter.Search,
            ["situacao"] = filter.State == "ativos" ? null : filter.State,
            ["indicador"] = filter.Indicator,
            ["p"] = filter.Page > 1 ? filter.Page.Value.ToString(CultureInfo.InvariantCulture) : null,
            ["id"] = id?.ToString("D")
        });

    public static string? SafeDirectory(HttpRequest request, IUrlHelper url, string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 1800 || !url.IsLocalUrl(value) || value.Contains('#')) return null;
        var parts = value.Split('?', 2);
        if (parts[0] != $"{request.PathBase}/clientes") return null;
        return parts.Length == 1 || QueryHelpers.ParseQuery(parts[1]).Keys.All(FilterKeys.Contains) ? value : null;
    }
}
