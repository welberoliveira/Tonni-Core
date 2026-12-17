using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Tonni.Application;

namespace Tonni.Web;

public sealed class ExpansionChargingEndpoint(IConfiguration config, IHostEnvironment environment)
{
    private readonly ConcurrentDictionary<string, byte> online = new(StringComparer.Ordinal);

    public async Task ConnectAsync(HttpContext http, string station, ExpansionCharging charging)
    {
        var settings = config.GetSection("Tonni:Ocpp:Stations:" + station);
        var secret = settings["Secret"];
        if (station.Length is < 1 or > 64 || !station.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_')
            || secret is not { Length: >= 16 }
            || !Guid.TryParse(settings["Company"], out var company) || !Guid.TryParse(settings["Branch"], out var branch)
            || !Guid.TryParse(settings["Connector"], out var connector) || !int.TryParse(settings["Port"], out var port) || port < 1
            || !http.Request.IsHttps && !(environment.IsDevelopment() && System.Net.IPAddress.IsLoopback(http.Connection.RemoteIpAddress ?? System.Net.IPAddress.None))
            || !Matches(http.Request.Headers.Authorization.ToString(), station, secret))
        {
            http.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }
        if (!http.WebSockets.IsWebSocketRequest || !http.WebSockets.WebSocketRequestedProtocols.Contains("ocpp1.6"))
        {
            http.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }
        if (!online.TryAdd(station, 0)) { http.Response.StatusCode = StatusCodes.Status409Conflict; return; }
        try
        {
            using var socket = await http.WebSockets.AcceptWebSocketAsync("ocpp1.6");
            while (socket.State == WebSocketState.Open)
            {
                var bytes = new byte[64 * 1024];
                var count = 0;
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted);
                timeout.CancelAfter(TimeSpan.FromMinutes(3));
                while (true)
                {
                    var part = await socket.ReceiveAsync(bytes.AsMemory(count), timeout.Token);
                    if (part.MessageType == WebSocketMessageType.Close)
                    {
                        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token);
                        return;
                    }
                    count += part.Count;
                    if (part.MessageType != WebSocketMessageType.Text || count >= bytes.Length)
                    {
                        await socket.CloseOutputAsync(WebSocketCloseStatus.InvalidPayloadData, "Mensagem inválida", timeout.Token);
                        return;
                    }
                    if (part.EndOfMessage) break;
                }
                byte[] response;
                var raw = Encoding.UTF8.GetString(bytes, 0, count);
                try
                {
                    var result = await charging.ReceiveAsync(new(company, branch, connector, port), raw, timeout.Token);
                    response = JsonSerializer.SerializeToUtf8Bytes(new object[] { 3, result.Request, result.Result });
                }
                catch (Exception error) when (error is InvalidData or MissingRecord or AccessDenied or JsonException or InvalidOperationException)
                {
                    using var frame = JsonDocument.Parse(raw);
                    if (frame.RootElement.ValueKind != JsonValueKind.Array || frame.RootElement.GetArrayLength() < 2
                        || frame.RootElement[1].ValueKind != JsonValueKind.String) return;
                    response = JsonSerializer.SerializeToUtf8Bytes(new object[] { 4, frame.RootElement[1].GetString() ?? "", "GenericError", "Operação recusada", new { } });
                }
                await socket.SendAsync(response.AsMemory(), WebSocketMessageType.Text, true, timeout.Token);
            }
        }
        catch (Exception error) when (error is OperationCanceledException or WebSocketException or JsonException) { }
        finally { online.TryRemove(station, out _); }
    }

    private static bool Matches(string header, string station, string secret)
    {
        if (!header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase) || header.Length > 900) return false;
        try
        {
            var received = Convert.FromBase64String(header[6..]);
            return CryptographicOperations.FixedTimeEquals(received, Encoding.UTF8.GetBytes(station + ":" + secret));
        }
        catch (FormatException) { return false; }
    }
}
