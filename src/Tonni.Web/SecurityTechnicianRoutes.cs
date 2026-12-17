using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace Tonni.Web;

internal static class SecurityTechnicianRoutes
{
    public const string Path = "/equipe/tecnicos";
    private static readonly HashSet<string> ListFields = new(StringComparer.OrdinalIgnoreCase) { "q", "unidade", "situacao", "p" };

    public static string? SafeReturn(HttpRequest request, IUrlHelper url, string? address)
    {
        if (address is null || address.Contains('#') || !url.IsLocalUrl(address)) return null;
        var parts = address.Split('?', 2);
        if (parts[0] != request.PathBase + Path) return null;
        return parts.Length == 1 || QueryHelpers.ParseQuery(parts[1]).Keys.All(ListFields.Contains) ? address : null;
    }
}
