using System.Globalization;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

internal static class SecurityOrderLinks
{
    public static SecurityOrderDirectoryFilter Filter(HttpRequest request, bool archived = false) =>
        new(Read(request, "q"), Read(request, "situacao") ?? (archived ? SecurityOrderDirectoryFilter.Archived : null),
            Read(request, "tipo"), Read(request, "periodo"), Read(request, "ordenar"));

    public static string Address(HttpRequest request, string suffix = "", int? page = null, string? status = null, string? period = null,
        string? handler = null, bool archived = false)
    {
        var filter = Filter(request, archived);
        var currentPage = int.TryParse(Read(request, "p"), NumberStyles.None, CultureInfo.InvariantCulture, out var existing)
            ? Math.Clamp(existing, 1, 10000) : 1;
        var number = page ?? currentPage;
        var query = new Dictionary<string, string?>
        {
            ["q"] = filter.Search, ["situacao"] = NonEmpty(status ?? filter.Status), ["tipo"] = filter.Kind,
            ["periodo"] = NonEmpty(period ?? filter.Period), ["ordenar"] = filter.Sort,
            ["p"] = number > 1 ? number.ToString(CultureInfo.InvariantCulture) : null, ["handler"] = handler
        };
        return QueryHelpers.AddQueryString(request.PathBase + "/ordens" + suffix, query);
    }

    private static string? Read(HttpRequest request, string key) => NonEmpty(request.Query[key].FirstOrDefault());
    private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
