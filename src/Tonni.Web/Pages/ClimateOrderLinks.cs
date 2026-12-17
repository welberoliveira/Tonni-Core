using System.Globalization;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

internal static class ClimateOrderLinks
{
    public static ClimateOrderDirectoryFilter Filter(HttpRequest request, bool archived = false,
        int defaultSize = ClimateOrderDirectory.DefaultPageSize) => new(
        Read(request, "q"), Read(request, "situacao") ?? (archived ? ClimateOrderDirectory.Archived : null),
        ReadGuid(request, "cliente"), ReadGuid(request, "tecnico"), ReadInt(request, "p", 1), ReadInt(request, "tamanho", defaultSize), Read(request, "prazo"));

    public static string Address(HttpRequest request, string suffix = "", int? page = null, string? status = null,
        bool clearClient = false, string? handler = null, bool useDefaultSize = false)
    {
        var archived = bool.TryParse(Read(request, "arquivados"), out var legacy) && legacy;
        var filter = Filter(request, archived);
        var number = page ?? filter.Page;
        var query = new Dictionary<string, string?>
        {
            ["q"] = filter.Search, ["situacao"] = status ?? filter.Status, ["tecnico"] = filter.Technician?.ToString("D"),
            ["cliente"] = clearClient ? null : filter.Client?.ToString("D"),
            ["prazo"] = filter.Timing,
            ["p"] = number > 1 ? number.ToString(CultureInfo.InvariantCulture) : null,
            ["tamanho"] = useDefaultSize || Read(request, "tamanho") is null ? null : filter.Size.ToString(CultureInfo.InvariantCulture),
            ["handler"] = handler
        };
        return QueryHelpers.AddQueryString(request.PathBase + ClimateOrderDirectory.Path + suffix, query);
    }

    public static string Draft(HttpRequest request, Guid id) => request.PathBase + $"/ordens/novo?rascunho={id:D}";

    private static string? Read(HttpRequest request, string key) =>
        request.Query[key].FirstOrDefault()?.Trim() is { Length: > 0 } value ? value : null;

    private static Guid? ReadGuid(HttpRequest request, string key) => Read(request, key) is { } value
        ? Guid.TryParse(value, out var result) ? result : throw new InvalidData("Confira o cliente e o técnico selecionados.")
        : null;

    private static int ReadInt(HttpRequest request, string key, int fallback) => Read(request, key) is { } value
        ? int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var result) ? result : throw new InvalidData("Confira a paginação.")
        : fallback;
}
