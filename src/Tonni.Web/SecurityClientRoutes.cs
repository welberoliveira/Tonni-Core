using System.Globalization;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web;

internal static class SecurityClientRoutes
{
    public static SecurityClientFilter Read(HttpRequest request, string? search, bool archived) =>
        new(search, request.Query["nome"].FirstOrDefault(), request.Query["cpf"].FirstOrDefault(),
            request.Query["cnpj"].FirstOrDefault(), archived);

    public static string Directory(HttpRequest request, SecurityClientFilter filter, int? page, Guid? id = null)
    {
        var query = Query(filter, page);
        query["id"] = id?.ToString("D");
        return QueryHelpers.AddQueryString(request.PathBase + "/clientes", query);
    }

    public static string Form(HttpRequest request, SecurityClientFilter filter, int? page, Guid? id)
    {
        var path = id is Guid client ? $"/clientes/{client:D}/editar" : "/clientes/novo";
        return QueryHelpers.AddQueryString(request.PathBase + path, Query(filter, page));
    }

    public static Dictionary<string, string?> Query(SecurityClientFilter filter, int? page) => new()
    {
        ["q"] = Present(filter.Search), ["nome"] = Present(filter.Name), ["cpf"] = Present(filter.Cpf),
        ["cnpj"] = Present(filter.Cnpj), ["arquivados"] = filter.Archived ? "true" : null,
        ["p"] = page is > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null
    };

    private static string? Present(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
