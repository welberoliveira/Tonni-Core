using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstEmployerRoutes
{
    private static readonly HashSet<string> FilterKeys = new(StringComparer.OrdinalIgnoreCase)
    { "q", "nome", "email", "inscricao", "situacao", "ordem", "p", "linhas" };

    public static string Directory(HttpRequest request, SstEmployerFilter filter, Guid? id = null) =>
        QueryHelpers.AddQueryString($"{request.PathBase}/clientes", new Dictionary<string, string?>
        {
            ["q"] = Present(filter.Search), ["nome"] = Present(filter.Name), ["email"] = Present(filter.Email),
            ["inscricao"] = Present(filter.Registration), ["situacao"] = filter.State == "ativos" ? null : filter.State,
            ["ordem"] = filter.Order == "nome" ? null : filter.Order, ["p"] = Number(filter.Page, 1), ["linhas"] = Number(filter.Size, 25),
            ["id"] = id?.ToString("D")
        });

    public static string? SafeDirectory(HttpRequest request, IUrlHelper url, string? value)
    {
        if (string.IsNullOrEmpty(value) || !url.IsLocalUrl(value) || value.Contains('#')) return null;
        var parts = value.Split('?', 2);
        if (parts[0] != $"{request.PathBase}/clientes") return null;
        return parts.Length == 1 || QueryHelpers.ParseQuery(parts[1]).Keys.All(FilterKeys.Contains) ? value : null;
    }

    private static string? Present(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
    private static string? Number(int? value, int standard) => value.HasValue && value != standard ? value.Value.ToString(CultureInfo.InvariantCulture) : null;
}
