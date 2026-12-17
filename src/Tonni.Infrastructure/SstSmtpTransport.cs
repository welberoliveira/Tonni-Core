using System.Net;
using System.Net.Sockets;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;

namespace Tonni.Infrastructure;

public sealed record SstSmtpConnection(string Host, int Port, string Security, string Username, string? Password, string SenderName, string SenderEmail);

public sealed class SstSmtpFailure(string message) : Exception(message);

public sealed class SstSmtpPolicy(IEnumerable<string> trustedRelays)
{
    public const string StartTls = "starttls";
    public const string ImplicitTls = "tls";
    public const string Plain = "plain";
    private readonly HashSet<string> trusted = new(trustedRelays, StringComparer.OrdinalIgnoreCase);
    private static readonly IPNetwork[] NonPublicV4 = new[]
    {
        "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.0.0.0/24",
        "192.0.2.0/24", "192.88.99.0/24", "192.168.0.0/16", "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/3"
    }.Select(IPNetwork.Parse).ToArray();
    private static readonly IPNetwork GlobalV6 = IPNetwork.Parse("2000::/3");
    private static readonly IPNetwork[] NonPublicV6 = new[] { "2001::/23", "2001:db8::/32", "2002::/16", "3fff::/20" }
        .Select(IPNetwork.Parse).ToArray();

    public static SstSmtpPolicy FromConfiguration(IConfiguration configuration) =>
        new(configuration.GetSection("Tonni:SstSmtp:TrustedRelays").Get<string[]>() ?? []);

    public void Validate(string host, int port, string security, bool credentials)
    {
        if (Uri.CheckHostName(host) == UriHostNameType.Unknown || port is < 1 or > 65535)
            throw new SstSmtpFailure("Informe um nome de servidor SMTP e uma porta válida.");
        if (security is not (StartTls or ImplicitTls or Plain)) throw new SstSmtpFailure("Selecione a segurança do servidor SMTP.");
        var approved = IsTrusted(host, port);
        if (!approved && port is not (25 or 465 or 587 or 2525))
            throw new SstSmtpFailure("Use uma porta SMTP padrão ou um servidor autorizado na implantação.");
        if (security == Plain && (!approved || credentials))
            throw new SstSmtpFailure("Use TLS para autenticar. O modo sem criptografia exige um relay autorizado e acesso sem usuário.");
        if (!approved && IPAddress.TryParse(host, out var address) && !IsPublic(address))
            throw new SstSmtpFailure("Use um endereço SMTP público ou um relay autorizado na implantação.");
    }

    internal bool MayConnect(string host, int port, IPAddress address) =>
        IsTrusted(host, port) || IsPublic(address);

    private bool IsTrusted(string host, int port) => trusted.Contains($"{host}:{port}");

    private static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        return address.AddressFamily == AddressFamily.InterNetwork
            ? !NonPublicV4.Any(network => network.Contains(address))
            : address.ScopeId == 0 && GlobalV6.Contains(address) && !NonPublicV6.Any(network => network.Contains(address));
    }
}

public interface ISstSmtpTransport
{
    Task SendAsync(SstSmtpConnection connection, string destination, string subject, string body, Guid id, CancellationToken ct);
}

public sealed class SstSmtpTransport(SstSmtpPolicy policy) : ISstSmtpTransport
{
    public async Task SendAsync(SstSmtpConnection connection, string destination, string subject, string body, Guid id, CancellationToken ct)
    {
        var credentials = connection.Username.Length > 0;
        policy.Validate(connection.Host, connection.Port, connection.Security, credentials);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(14));
        var token = timeout.Token;
        using var smtp = new SmtpClient();
        try
        {
            using var socket = await ConnectSocketAsync(connection, token);
            var security = connection.Security switch
            {
                SstSmtpPolicy.StartTls => SecureSocketOptions.StartTls,
                SstSmtpPolicy.ImplicitTls => SecureSocketOptions.SslOnConnect,
                _ => SecureSocketOptions.None
            };
            await smtp.ConnectAsync(socket, connection.Host, connection.Port, security, token);
            if (credentials) await smtp.AuthenticateAsync(connection.Username, connection.Password!, token);

            using var mail = new MimeMessage
            {
                MessageId = $"{id:N}@tonni",
                Subject = subject,
                Body = new TextPart("plain") { Text = body }
            };
            mail.From.Add(new MailboxAddress(connection.SenderName, connection.SenderEmail));
            mail.To.Add(MailboxAddress.Parse(destination));
            var result = await smtp.SendAsync(FormatOptions.Default, new SmtpSendRequest(mail), token);
            if (result.AcceptedRecipients.Count == 0) throw new SstSmtpFailure("O servidor SMTP recusou o destinatário.");
        }
        catch (MailKit.Security.AuthenticationException) { throw new SstSmtpFailure("O servidor SMTP recusou a autenticação."); }
        catch (SslHandshakeException) { throw new SstSmtpFailure("A negociação TLS ou a validação do certificado falhou."); }
        catch (NotSupportedException) { throw new SstSmtpFailure("O servidor SMTP não oferece o modo de segurança selecionado."); }
        catch (SmtpCommandException) { throw new SstSmtpFailure("O servidor SMTP recusou o comando. Confira o remetente e o destinatário."); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new SstSmtpFailure("O servidor SMTP excedeu o tempo de resposta."); }
        catch (Exception error) when (error is SocketException or IOException or SmtpProtocolException)
        {
            throw new SstSmtpFailure("A conexão com o servidor SMTP foi interrompida.");
        }
    }

    private async Task<Socket> ConnectSocketAsync(SstSmtpConnection connection, CancellationToken ct)
    {
        var addresses = await Dns.GetHostAddressesAsync(connection.Host, ct);
        foreach (var address in addresses.Where(address => policy.MayConnect(connection.Host, connection.Port, address))
                     .OrderBy(address => address.AddressFamily != AddressFamily.InterNetwork))
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(address, connection.Port, ct);
                return socket;
            }
            catch (SocketException) { socket.Dispose(); }
            catch { socket.Dispose(); throw; }
        }
        throw new SstSmtpFailure("O servidor SMTP está inacessível ou fora dos destinos permitidos.");
    }
}
