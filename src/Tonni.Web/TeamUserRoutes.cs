using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace Tonni.Web;

internal static class TeamUserRoutes
{
    private static readonly HashSet<string> ListFields = new(StringComparer.OrdinalIgnoreCase)
    { "aba", "unidade", "q", "perfil", "situacao", "p", "login", "nome", "empregador", "ordem", "linhas" };

    public static string? SafeReturn(HttpRequest request, IUrlHelper url, string? address, bool allowInvites = false)
    {
        if (!url.IsLocalUrl(address) || address is null || address.Contains('#')) return null;
        var parts = address.Split('?', 2);
        if (parts[0] != $"{request.PathBase}/equipe") return null;
        if (parts.Length == 1) return address;
        var query = QueryHelpers.ParseQuery(parts[1]);
        return query.Keys.All(ListFields.Contains) && (!query.TryGetValue("aba", out var tab) || tab == "vinculos" || allowInvites && tab == "convites")
            ? address : null;
    }
}
