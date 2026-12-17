using System.Net.Mail;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Tonni.Application;

public static class SenderDomain
{
    public const string Key = "email-proprio";
    public const string Job = "expansao.remetente";
    public const string Pending = "Aguardando DNS";
    public const string Active = "Verificado";
    public const string Disabled = "Desativado";
    public static bool Supports(string slug) => slug is "advocacia" or "oticas";
    public static string Source(string slug) => slug == "oticas" ? "orcamentos" : "honorarios";
    public static string Host(string email) => "_tonni." + email.Split('@')[1];
    public static string Address(string? input)
    {
        var text = input?.Trim() ?? "";
        if (text.Length is < 5 or > 254 || !MailAddress.TryCreate(text, out var address) ||
            address.Address != text || address.User.Length > 64 ||
            !Regex.IsMatch(address.User, @"^[a-zA-Z0-9_+%-]+(?:\.[a-zA-Z0-9_+%-]+)*$") ||
            !address.Host.Contains('.') || address.Host.EndsWith('.') ||
            Uri.CheckHostName(address.Host) != UriHostNameType.Dns ||
            !address.Host.Split('.').All(label => Regex.IsMatch(label, @"^[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?$")))
            throw new InvalidData("Informe um e-mail válido, sem nome de exibição e com domínio completo.");
        return address.User + "@" + address.Host.ToLowerInvariant();
    }

    public static void AddSender(this IServiceCollection services)
    {
        services.AddHttpClient<ISenderDns, SenderDns>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(6);
            client.MaxResponseContentBufferSize = 65536;
            client.DefaultRequestHeaders.Accept.ParseAdd("application/dns-json");
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
    }
}

public interface ISenderDns
{
    bool Configured { get; }
    bool CanSend { get; }
    Task<bool> MatchesAsync(string name, string expected, CancellationToken ct);
}

// O resolvedor é definido exclusivamente na implantação. A tela só fornece o domínio a consultar.
public sealed class SenderDns(HttpClient client, IConfiguration settings, IHostEnvironment environment) : ISenderDns
{
    private Uri? Resolver => Uri.TryCreate(settings["Tonni:Sender:Resolver"], UriKind.Absolute, out var uri)
        && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
        && (uri.Scheme == Uri.UriSchemeHttps || environment.IsDevelopment() && uri.IsLoopback && uri.Scheme == Uri.UriSchemeHttp)
        ? uri : null;
    public bool Configured => Resolver != null;
    public bool CanSend => Configured && settings.GetValue<bool>("Tonni:Sender:Enabled") &&
        (environment.IsDevelopment() ? !string.IsNullOrWhiteSpace(settings["Tonni:Smtp:PickupDirectory"]) :
            !string.IsNullOrWhiteSpace(settings["Tonni:Smtp:Host"]) && settings.GetValue<bool>("Tonni:Smtp:Ssl"));

    public async Task<bool> MatchesAsync(string name, string expected, CancellationToken ct)
    {
        if (Resolver is not { } resolver) throw new InvalidData("O resolvedor DNS ainda não foi configurado no servidor.");
        try
        {
            var url = new UriBuilder(resolver) { Query = "name=" + Uri.EscapeDataString(name) + "&type=TXT" }.Uri;
            var bytes = await client.GetByteArrayAsync(url, ct);
            using var json = JsonDocument.Parse(bytes);
            var root = json.RootElement;
            var status = root.GetProperty("Status").GetInt32();
            if (status == 3) return false;
            if (status != 0 || root.TryGetProperty("TC", out var cut) && cut.GetBoolean())
                throw new InvalidData("A consulta DNS ficou indisponível. Tente novamente.");
            if (!root.TryGetProperty("Answer", out var answers)) return false;
            foreach (var answer in answers.EnumerateArray())
            {
                if (answer.GetProperty("type").GetInt32() != 16 ||
                    !string.Equals(answer.GetProperty("name").GetString()?.TrimEnd('.'), name, StringComparison.OrdinalIgnoreCase))
                    continue;
                var data = answer.GetProperty("data").GetString();
                if (data == expected || data == "\"" + expected + "\"") return true;
            }
            return false;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is JsonException or HttpRequestException or InvalidOperationException or KeyNotFoundException
                or FormatException or OperationCanceledException)
        {
            throw new InvalidData("A consulta DNS não pôde ser concluída. Confira o serviço e tente novamente.");
        }
    }
}
