using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Tonni.Application;

namespace Tonni.Web;

public sealed class MeetingChatTicket(IDataProtectionProvider keys)
{
    private const string Name = "tonni-videoconferencia.chat";
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(2);
    private readonly ITimeLimitedDataProtector protector = keys.CreateProtector("Tonni.MeetingChat.Guest.v1").ToTimeLimitedDataProtector();

    private static CookieOptions Options(HttpRequest request, Guid guest) => new()
    {
        Path = request.PathBase + "/chat-convidado/" + guest, HttpOnly = true, SameSite = SameSiteMode.Strict,
        Secure = request.IsHttps, MaxAge = Lifetime, IsEssential = true
    };

    public void Issue(HttpContext http, MeetingGuestPass pass) => http.Response.Cookies.Append(Name,
        protector.Protect(JsonSerializer.Serialize(pass), Lifetime), Options(http.Request, pass.Invite));

    public MeetingGuestPass? Read(HttpRequest request)
    {
        if (!request.Cookies.TryGetValue(Name, out var value) || !Guid.TryParse(request.RouteValues["guest"]?.ToString(), out var id))
            return null;
        try
        {
            var pass = JsonSerializer.Deserialize<MeetingGuestPass>(protector.Unprotect(value));
            return pass?.Invite == id ? pass : null;
        }
        catch (Exception error) when (error is CryptographicException or JsonException or FormatException) { return null; }
    }

    public void Clear(HttpContext http, Guid guest) => http.Response.Cookies.Delete(Name, Options(http.Request, guest));
}
