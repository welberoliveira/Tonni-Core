using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateCustomerBrowserSession
{
    private const string Cookie = "tonni-clima.espaco";
    internal static string Root(HttpRequest request, Guid client) =>
        $"{request.PathBase}{ClimateCustomerSpace.Path}/{client:D}";

    internal static string? Read(HttpRequest request) => request.Cookies[Cookie];

    internal static void Set(HttpContext context, Guid client, ClimateCustomerLogin login)
    {
        var options = Options(context.Request, client);
        options.Expires = login.Expires;
        context.Response.Cookies.Append(Cookie, login.Secret, options);
    }

    internal static void Clear(HttpContext context, Guid client) =>
        context.Response.Cookies.Delete(Cookie, Options(context.Request, client));

    internal static void Protect(HttpResponse response)
    {
        response.Headers.CacheControl = "no-store";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        response.Headers.XContentTypeOptions = "nosniff";
    }

    private static CookieOptions Options(HttpRequest request, Guid client) => new()
    {
        Path = Root(request, client), HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = request.IsHttps, IsEssential = true
    };
}
