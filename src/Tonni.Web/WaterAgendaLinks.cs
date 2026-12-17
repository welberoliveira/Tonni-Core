using System.Globalization;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web;

internal static class WaterAgendaLinks
{
    public static WaterAgendaFilter Filter(HttpRequest request, bool archived, int page) =>
        new(request.Query["q"], request.Query["situacao"], Day(request.Query["inicio"]), Day(request.Query["fim"]), archived, page,
            PendingDelivery(request.Query["entregaPendente"]));

    public static string Address(HttpRequest request, string suffix = "", int? page = null, string? handler = null)
    {
        var query = new Dictionary<string, string?>();
        foreach (var key in new[] { "q", "situacao", "inicio", "fim", "arquivados", "entregaPendente", "p" })
        {
            var value = request.Query[key];
            if (value.Count == 1 && value[0] is { Length: > 0 and <= 180 } text) query[key] = text;
        }
        if (page.HasValue) query["p"] = page.Value.ToString(CultureInfo.InvariantCulture);
        if (handler is not null) query["handler"] = handler;
        return QueryHelpers.AddQueryString($"{request.PathBase}/ordens{suffix}", query);
    }

    private static bool PendingDelivery(string? value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        return bool.TryParse(value, out var pending) ? pending : throw new InvalidData("Confira a situação da entrega.");
    }

    private static DateOnly? Day(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        return DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day : throw new InvalidData("Informe datas válidas no período do agendamento.");
    }
}
